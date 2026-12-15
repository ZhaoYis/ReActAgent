# 依赖注入与工厂构造审计

> 目标：找出"未通过 DI 注册 / 在装配处用 `new` 或静态 `*Factory` 构造实例 / 依赖具体类型而非接口 / 实现类直接接收散装配置参数"的位置，给出改造目标与分阶段落地方案。
>
> 范围：`src/` 全部项目，附测试受影响点。行号基于当前工作区（提交 `a227620`）。
>
> **状态**：P1–P6 已全部落地。落地结果见第 9 章；本文第 1–8 章保留审计原文作为改造依据。

---

## 0. 结论摘要

- 组合根几乎全部采用 `services.TryAddSingleton<IFoo>(provider => new Foo(...))` 形式：接口有注册，但实例是在 lambda 里 **手动 new** 出来的，构造函数注入链被绕过。
- 存在 6 个静态/实例 `*Factory`，其中 5 个用于构造服务实例：`ReasoningStrategyFactory`、`ToolExecutorFactory`、`GuardrailFactory`、`McpToolRegistryFactory`、`OpenAiModelClientFactory`、`HttpApiAgentFactory`。
- 多个服务实现直接接收散装配置（`AgentOptions`、`ToolExecutionOptions`、`SessionOptions` 字段、`ToolOptions`、`SoulOptions`、`SkillOptions` 等），而不是 `IOptions<T>`。
- 两个"协作者聚合 record"（`AgentCollaborators`、`ToolExecutionCollaborators`）把可选依赖揉成参数包，掩盖了真实依赖。
- `SubAgentRegistry` 注入 `IServiceProvider` 并在内部保存 `Func<IServiceProvider, IAgent>`，是典型的服务定位器。
- 测试大量直接 `new` 上述实现，构造函数一旦改为 `IOptions<T>`，测试面会大面积受影响。

---

## 1. 主组合根：`src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs`

`AddReActAgent` 中几乎所有注册都是"工厂 lambda + 手动 new"：

| 行 | 注册 | 当前写法 | 问题 |
|---|---|---|---|
| 66-68 | `ISoulProvider` | `new SoulProvider(options.Value, logger)` | 实现接收散装 `SoulOptions`；手动构造 |
| 77-93 | `CostEstimator`（具体类型） | `new CostEstimator(prices)` | 依赖具体类型，没有 `ICostEstimator` 端口 |
| 99-100 | `IToolGrantStore` | `new SessionMetadataGrantStore(ISessionStore)` | 手动构造，可改 `AddSingleton<IToolGrantStore, SessionMetadataGrantStore>()` |
| 104-144 | `ISessionStore` | `new FileSystemSessionStore(...)` / `new InMemorySessionStore(...)` / `new SummarizingSessionStore(...)` | 实现接收散装字段；装饰器在 lambda 内手工拼装 |
| 146-150 | `IPromptBuilder` | `new ReActPromptBuilder(options.Value.Mode)` | 实现接收散装 `ReActMode` |
| 152-162 | `IRetryPolicy` | `new ExponentialBackoffRetryPolicy(...)` | 实现接收散装 `int/TimeSpan` |
| 164-173 | `ITerminationStrategy` | `new CompositeTerminationStrategy([new ...])` | 组合策略与子策略均在 lambda 内手动构造 |
| 175-181 | `ToolExecutor`（具体类型） | `ToolExecutorFactory.Create(provider, ...)` | 依赖具体类；静态工厂 + 服务定位器 |
| 183-190 | `IReasoningStrategy` | `ReasoningStrategyFactory.Create(...)` | 静态工厂；实现接收散装 `AgentOptions` |
| 194-224 | `IAgent` | `new ReActAgent(...)` + `new AgentCollaborators(...)` | 手动构造整棵依赖树；协作者聚合 |
| 242-251 | `ISubAgentRegistry` | `new SubAgentRegistry(provider, registrations)` | 注入 `IServiceProvider`；`Func<IServiceProvider, IAgent>` |

同文件 175-181、183-190、207-224 还通过 `provider.GetRequiredService<...>()` 手动取依赖，等价于服务定位器。

---

## 2. 静态/实例工厂清单

| 工厂 | 位置 | 使用点 | 说明 |
|---|---|---|---|
| `ReasoningStrategyFactory` | `Core/Reasoning/ReasoningStrategyFactory.cs` | `Core/Extensions/ServiceCollectionExtensions.cs:189`、`Hosting.Shared/Extensions/SubAgentExtensions.cs:121`、测试 | 依据模式创建策略并套装饰器 |
| `ToolExecutorFactory` | `Core/Execution/ToolExecutorFactory.cs` | `Core/.../ServiceCollectionExtensions.cs:180`、`SubAgentExtensions.cs:102`、测试 | 取钩子/确认器/授权/审批选项后 new |
| `GuardrailFactory` | `Core/Execution/GuardrailFactory.cs` | `Core/.../ServiceCollectionExtensions.cs:204-205`、`SubAgentExtensions.cs:117-118`、`HttpApi/...HttpApiServiceCollectionExtensions.cs:52-53`、测试 | 依配置决定是否创建护栏 |
| `McpToolRegistryFactory` | `Mcp/McpToolRegistryFactory.cs` | `Hosting.Shared/Extensions/McpExtensions.cs:40`、测试 | 连接 MCP 并构造注册表 |
| `OpenAiModelClientFactory` | `OpenAI/OpenAiModelClientFactory.cs` | `Hosting.Shared/Extensions/OpenAiExtensions.cs:45` | 按主/备配置 new 模型客户端 |
| `HttpApiAgentFactory` | `HttpApi/Agents/HttpApiAgentFactory.cs` | `ChatController` | 每请求 new 一个 Agent |
| `ToolSchemaFactory` | `Tools/ToolSchemaFactory.cs` | `ToolBase` | **不属于**实例工厂（生成 JSON Schema），DbContext 之外不处理 |

---

## 3. 其它组合根中的手动构造

### 3.1 `src/ReActAgent.Hosting.Shared/Extensions/`

- `SubAgentExtensions.cs:76-132` `CreateSubAgent`：静态方法内手动 new `CompositeToolRegistry`、`CompositeTerminationStrategy`、`ToolExecutorFactory.Create`、`AgentCollaborators`、`ReActAgent`、`ReActPromptBuilder`、`ExponentialBackoffRetryPolicy`、`FilteringTraceSink`。这段与 `AddReActAgent` 的装配逻辑重复，且全部绕过 DI。
- `PromptExtensions.cs:27-35`：在 lambda 内 `new ReActPromptBuilder(...)`、`new SkillAwarePromptBuilder(...)`。
- `TraceExtensions.cs:33-63`：`new JsonlTraceSink(...)`、`new CompositeTraceSink(...)`。
- `ToolExtensions.cs:41-75`：`new CompositeToolRegistry(...)`；`CreateSharedToolRegistries(IServiceProvider)` 是服务定位器辅助方法。
- `OpenAiExtensions.cs:43-56`：`OpenAiModelClientFactory.CreateModels(...)` + `new FallbackChatModel(...)`。
- `McpExtensions.cs:40-41`：`McpToolRegistryFactory.CreateAsync(...)`。
- `HostServiceOptions` 承载**已构造实例**：`ConsoleTraceSink`、`ConfirmationProvider`（`HostServiceOptions.cs:35,44`），由宿主在容器外 new 好再塞入。

### 3.2 `src/ReActAgent.Tools/Extensions/`

- `ServiceCollectionExtensions.cs:36-78`：在注册 lambda 内 `new CalculatorTool()`、`new DateTimeTool()`、`new ReadFileTool(options)`、`new WriteFileTool(options)`、`new ListDirectoryTool(options)`、`new HttpTool(options)`、`new WebSearchTool(options)`、`new AskUserTool()`、`new GetJobStatusTool(jobs)`、`new ShellTool(options, jobs)`。工具没有作为服务注册，全部手工装配。
- `ServiceCollectionExtensions.cs:106-131`：`new FileSystemSkillProvider(options, logger)`、`new SkillToolRegistry([new LoadSkillTool(skills, options)])`。
- `SubAgentServiceCollectionExtensions.cs:28-36`：`new SubAgentToolRegistry()`、`new SubAgentTool(...)`、`new HandoffTool(...)`。

### 3.3 `src/ReActAgent.OpenAI/Extensions/ServiceCollectionExtensions.cs`

- 39-44：`new OpenAiModelProvider(factory, loggerFactory)`。
- 46-52：`new OpenAiChatModel(factory.CreateClient(...), options.Value, logger)`。
- 86-95：`new OpenAiEmbeddingModel(...)`。

### 3.4 `src/ReActAgent.OpenTelemetry/OtlpServiceCollectionExtensions.cs`

- 35-45：`new OtlpTraceSink(factory.CreateClient(...), options.Value, logger)`。

### 3.5 宿主入口

- `Cli/Program.cs:187`：`new ConsoleConfirmationProvider()`，再经 `HostServiceOptions.ConfirmationProvider` 交给 `Hosting.Shared` 用 `Replace` 注册（`HostExtensions.cs:98-101`）。确认器没有作为 DI 服务注册。
- `Cli/Program.cs:34`：`new ConsoleRenderer()` 直接作为 `ConsoleTraceSink` 传入。
- `HttpApi/Extensions/HttpApiServiceCollectionExtensions.cs:43-71`：`new HttpApiAgentFactory(...)` + `new AgentCollaborators(...)` + `GuardrailFactory`。

---

## 4. 依赖具体类型 / 散装配置的实现

### 4.1 依赖具体类型而非端口

- `AgentBase.cs:55,109,385`：字段/属性类型为具体 `CostEstimator?`；`ReActAgent.cs:229,261,662` 调用 `CostEstimator?.Estimate(...)`。→ 应改为 `ICostEstimator`。
- `ReActAgent.cs:20,41`：字段与构造参数为具体 `ToolExecutor`。→ 应改为 `IToolExecutor`。
- `HttpApiAgentFactory.cs:20,46`、`HttpApiServiceCollectionExtensions.cs:59`：同样依赖具体 `ToolExecutor`。

### 4.2 协作者聚合 record

- `AgentCollaborators.cs:14-19`：`IAgentHooks? / CostEstimator? / ISoulProvider? / IReadOnlyList<IInputGuardrail>? / IReadOnlyList<IOutputGuardrail>?`。
- `ToolExecutionCollaborators.cs:12-16`：`IAgentHooks? / AgentHooksOptions? / IConfirmationProvider? / IToolGrantStore?`。
- 两者都应拆成构造参数直接注入；护栏用 `IEnumerable<IInputGuardrail>` / `IEnumerable<IOutputGuardrail>`。

### 4.3 实现直接接收散装配置

| 实现 | 位置 | 当前参数 | 建议 |
|---|---|---|---|
| `SoulProvider` | `Core/Soul/SoulProvider.cs:20` | `SoulOptions` | `IOptions<SoulOptions>` |
| `InMemorySessionStore` | `Core/Sessions/InMemorySessionStore.cs:30-46` | `int, int, TimeSpan` | `IOptions<SessionOptions>` |
| `FileSystemSessionStore` | `Core/Sessions/FileSystemSessionStore.cs:27-65` | `string, long, TimeSpan, int, TimeSpan?` | `IOptions<SessionOptions>` |
| `SummarizingSessionStore` | `Core/Sessions/SummarizingSessionStore.cs:37-56` | `inner, summarizer, int, int, bool, ITraceSink?, ILogger?` | 阈值等改由 `IOptions<SessionOptions>`，其余保留注入 |
| `ReActPromptBuilder` | `Core/Prompting/ReActPromptBuilder.cs:20` | `ReActMode` | `IOptions<AgentOptions>`（或专用模式选项） |
| `NativeToolCallStrategy` | `Core/Reasoning/NativeToolCallStrategy.cs:26` | `IChatModel, AgentOptions, ILogger?` | `IOptions<AgentOptions>` |
| `TextualReasoningStrategy` | `Core/Reasoning/TextualReasoningStrategy.cs:26` | 同上 | 同上 |
| `ReflectionStrategy` / `PlanAndExecuteStrategy` | `Core/Reasoning/` | 传入 `AgentOptions` / 具体内部策略 | 同上 |
| `ExponentialBackoffRetryPolicy` | `Core/Resilience/ExponentialBackoffRetryPolicy.cs:28-33` | `int, TimeSpan, TimeSpan?, ILogger?, ITraceSink?` | `IOptions<AgentOptions>, ILogger, ITraceSink` |
| `MaxIterationsTerminationStrategy` / `ConsecutiveErrorTerminationStrategy` | `Core/Termination/` | 原始 `int` | `IOptions<AgentOptions>` |
| `ToolExecutor` | `Core/Execution/ToolExecutor.cs:28-33` | `IToolRegistry, ToolExecutionOptions, ILogger?, ToolExecutionCollaborators?, ToolApprovalOptions?` | 全部改为接口 + `IOptions<T>` |
| 文件/HTTP/Shell 工具 | `Tools/BuiltIn/*.cs` | `ToolOptions` | `IOptions<ToolOptions>` |
| `FileSystemSkillProvider` | `Tools/Skills/FileSystemSkillProvider.cs:37` | `SkillOptions` | `IOptions<SkillOptions>` |
| `LoadSkillTool` | `Tools/Skills/LoadSkillTool.cs:50` | `SkillOptions` | `IOptions<SkillOptions>` |
| `JsonlTraceSink` | `Core/Observability/JsonlTraceSink.cs:44` | `string, TracingOptions?` | `IOptions<TracingOptions>`（路径可保留参数或专用选项） |
| `McpClient` | `Mcp/McpClient.cs:31` | `McpServerOptions` | 由 `IMcpClientFactory` 的契约决定，可保留 |
| `OpenAiChatModel` | `OpenAI/OpenAiChatModel.cs:47` | `HttpClient, OpenAiOptions` | `HttpClient` 由 `IHttpClientFactory` 提供；`OpenAiOptions` 可保留（每模型不同配置） |

### 4.4 服务定位器

- `Core/Execution/SubAgentRegistry.cs:12-13,23`：`IServiceProvider` + `Func<IServiceProvider, IAgent>`。
- `Core/Execution/SubAgentRegistration.cs:15`：`Func<IServiceProvider, IAgent> Factory`。
- `Tools/Extensions/SubAgentServiceCollectionExtensions.cs:31`、`Hosting.Shared/Extensions/ToolExtensions.cs:60-75` 等：在注册 lambda 中取服务。

---

## 5. 测试受影响面

直接构造实现/工厂的测试文件（节选）：

- `tests/ReActAgent.Tests/Core/ToolExecutorTests.cs`、`ToolExecutorFactoryTests.cs`、`ToolConfirmationTests.cs`、`ToolGrantTests.cs`、`AgentHooksTests.cs`
- `tests/ReActAgent.Tests/Core/SessionTests.cs`、`FileSystemSessionStoreTests.cs`、`FileSystemSessionStoreCrossProcessTests.cs`、`SessionLockTests.cs`、`SessionLockBudgetTests.cs`、`SessionStoreScaleTests.cs`、`SummarizingSessionStoreTests.cs`
- `tests/ReActAgent.Tests/Core/SoulProviderTests.cs`、`SoulInjectionTests.cs`
- `tests/ReActAgent.Tests/Core/CostEstimatorTests.cs`、`AgentCostTests.cs`、`SummaryTraceTests.cs`
- `tests/ReActAgent.Tests/Fakes/TestAgentFactory.cs`
- `tests/ReActAgent.Tests.Integration/LiveModelTests.cs`
- `tests/ReActAgent.Eval/Program.cs`

如果构造函数改为 `IOptions<T>`，这些测试需要统一改为 `Options.Create(new XxxOptions { ... })`；如果新增 `IToolExecutor`/`ICostEstimator`，测试中的具体类型也要替换或保留具体类型供断言。

---

## 6. 目标设计（建议）

### 6.1 新增端口

- `Abstractions/ICostEstimator.cs`：`decimal? Estimate(TokenUsage? usage, string? modelName)`。
- `Abstractions/IToolExecutor.cs`：现有两个 `ExecuteAsync` 重载 + `ExecuteApprovedAsync`（需从 `internal` 提升为公开成员）。
- `IReasoningStrategy`、`ITerminationStrategy` 可保留在 `Core`（当前就是如此），但由 DI 注册。

### 6.2 注册方式

把 `provider => new Foo(...)` 改为标准注册：

```csharp
services.TryAddSingleton<ICostEstimator, CostEstimator>();
services.TryAddSingleton<ISoulProvider, SoulProvider>();
services.TryAddSingleton<IToolGrantStore, SessionMetadataGrantStore>();
services.TryAddSingleton<IAgent, ReActAgent>();
services.TryAddSingleton<IToolExecutor, ToolExecutor>();
services.TryAddSingleton<IPromptBuilder, ReActPromptBuilder>();
services.TryAddSingleton<IRetryPolicy, ExponentialBackoffRetryPolicy>();
services.TryAddSingleton<IReasoningStrategy, DefaultReasoningStrategy>();   // 选择 + 装饰器
services.TryAddSingleton<ITerminationStrategy, DefaultTerminationStrategy>(); // 组合内建策略
services.TryAddSingleton<ISubAgentRegistry, SubAgentRegistry>();
```

需要"按配置选实现"的地方，用**实现自身的选项判断**或**组合/选择器实现**，而不是静态工厂：

- 会话存储：`ConfigurableSessionStore : ISessionStore`（内部按 `IOptions<SessionOptions>` 选内存/文件系统，并按需包摘要装饰器），或保留一个注册 lambda。
- 推理策略：`DefaultReasoningStrategy : IReasoningStrategy`（按 `IOptions<AgentOptions>.Mode` 与 `IModelProvider.SupportsNativeToolCalls` 选择，并套规划/反思装饰器）。
- 终止策略：`DefaultTerminationStrategy : ITerminationStrategy`（内部持有三个子策略）。
- 护栏：让 `KeywordInputGuardrail` / `LengthLimitOutputGuardrail` 接收 `IOptions<AgentOptions>` 并在配置为空时判定放行，然后直接 `AddSingleton<IInputGuardrail, KeywordInputGuardrail>()`，删除 `GuardrailFactory`。

### 6.3 Agent 构造函数

```csharp
public ReActAgent(
    IReasoningStrategy strategy,
    IToolRegistry tools,
    ITerminationStrategy termination,
    IToolExecutor executor,
    IPromptBuilder promptBuilder,
    IRetryPolicy retryPolicy,
    IOptions<AgentOptions> options,
    ITraceSink trace,
    ISessionStore sessions,
    ILogger<ReActAgent> logger,
    IAgentHooks hooks,
    ICostEstimator costEstimator,
    ISoulProvider souls,
    IEnumerable<IInputGuardrail> inputGuardrails,
    IEnumerable<IOutputGuardrail> outputGuardrails)
```

`AgentBase` 同理，删除 `AgentCollaborators`。

### 6.4 HTTP 层

`HttpApiAgentFactory` 的存在是因为需要按请求注入独立的 `ITraceSink`。两种方案：

1. **保留按请求创建**，但把工厂接口化（`IAgentFactory` 作为端口注入控制器），或
2. **改 scoped DI**：`IAgent` 注册为 scoped，`ITraceSink` 注册为 scoped（由请求作用域持有 SSE 通道），删除 `HttpApiAgentFactory`，`ChatController` 注入 `IAgent`。

方案 2 更彻底，但需要重做 SSE 轨迹管道的生命周期；方案 1 改动小但仍保留一个工厂。

### 6.5 子代理

`ISubAgentRegistry` 的 `Func<IServiceProvider, IAgent>` 需要替换为：

- 一个 `ISubAgentFactory` 端口（仍是工厂，但可注入、可替换），或
- 基于 keyed services / 显式注册的子代理集合。

配置驱动的子代理无法完全避免"运行时按配置创建"，但可以把工厂收进一个可注入的协作者，而不是让注册表持有 `IServiceProvider`。

---

## 7. 分阶段落地建议

| 阶段 | 内容 | 风险 | 影响面 |
|---|---|---|---|
| P1 | 新增 `ICostEstimator`、`IToolExecutor`；`AgentBase`/`ReActAgent` 去掉 `AgentCollaborators`，注入 `IEnumerable<IInputGuardrail>`/`IEnumerable<IOutputGuardrail>` | 中 | Core、HttpApi、Hosting.Shared、Tests |
| P2 | `InMemorySessionStore`/`FileSystemSessionStore`/`SummarizingSessionStore` 改 `IOptions<SessionOptions>` | 中 | Core、Tests |
| P3 | `SoulProvider`、`ReActPromptBuilder`、`ExponentialBackoffRetryPolicy`、推理/终止策略改 `IOptions<T>` | 中 | Core、Tests |
| P4 | 删除 `ReasoningStrategyFactory`/`ToolExecutorFactory`/`GuardrailFactory`，改选择器/组合实现 | 高 | Core、Hosting.Shared、HttpApi、Tests |
| P5 | `IToolRegistry` 改为逐工具 DI 注册，删除 `AddBuiltInTools` 中的手动 new | 中 | Tools、Tests |
| P6 | HTTP 层与子代理的工厂治理 | 高 | HttpApi、Hosting.Shared、Tests |

每阶段独立可编译、可测试；建议按 P1→P2→P3 先落地低风险项，再评估 P4/P6 的架构取舍。

---

## 8. 明确不属于本次范围

- `ToolSchemaFactory`：生成 JSON Schema，不构造服务实例。
- `McpToolRegistry` / `IMcpClientFactory` / `IMcpTransportFactory`：协议适配层需要按配置创建客户端/传输，属于边界适配，可作为工厂接口保留。
- `IHttpClientFactory` / `ILoggerFactory`：框架自带工厂，不在此列。

---

## 9. 落地结果（P1–P6 已完成）

### 9.1 新增端口

| 端口 | 位置 | 说明 |
|---|---|---|
| `ICostEstimator` | `Abstractions/ICostEstimator.cs` | 费用估算端口；`CostEstimator` 改为实现它，Agent 只依赖接口 |
| `IToolExecutor` | `Core/Execution/IToolExecutor.cs` | 工具执行端口；`ToolExecutor` 改为实现它，Agent 与子代理只依赖接口 |
| `IAgentFactory` | `HttpApi/Agents/IAgentFactory.cs` | HTTP 层按请求创建 Agent 的端口；控制器只依赖接口 |

### 9.2 各阶段改动

| 阶段 | 落地内容 |
|---|---|
| P1 | 新增 `ICostEstimator` / `IToolExecutor`；删除 `AgentCollaborators` 与 `ToolExecutionCollaborators`；`AgentBase` 与 `ReActAgent` 的构造函数改为直接注入端口，护栏改为 `IEnumerable<IInputGuardrail>` / `IEnumerable<IOutputGuardrail>` |
| P2 | `InMemorySessionStore` / `FileSystemSessionStore` / `SummarizingSessionStore` 统一改为 `IOptions<SessionOptions>`；存储方式的选择留在组合根的注册 lambda 内 |
| P3 | `SoulProvider`、`ReActPromptBuilder`、`SkillAwarePromptBuilder`、`ExponentialBackoffRetryPolicy`、推理与终止策略、两个护栏、全部内置工具与技能组件、`JsonlTraceSink` 统一改为 `IOptions<T>` |
| P4 | 删除 `ReasoningStrategyFactory` / `ToolExecutorFactory` / `GuardrailFactory`；新增 `DefaultReasoningStrategy` 与 `DefaultTerminationStrategy` 承担"选择 + 装饰"，护栏改为无条件注册、由实现自身在约束为空时放行 |
| P5 | `AddBuiltInTools` 改为逐工具 DI 注册（`TryAddSingleton<CalculatorTool>()` 等），注册表只按配置筛选，不再手工 `new` |
| P6 | `SubAgentRegistry` 不再持有 `IServiceProvider`，`SubAgentRegistration.Factory` 改为 `Func<IAgent>`；`HttpApiAgentFactory` 实现 `IAgentFactory` 并由 DI 注册，控制器依赖接口 |

### 9.3 仍然保留的工厂（边界适配）

`OpenAiModelClientFactory`、`SdkMcpClientFactory` / `SdkMcpTransportFactory` / `McpToolRegistryFactory`、`ToolSchemaFactory` 均保留：前者需要按配置创建协议客户端与传输，属于协议边界；后者不构造服务实例。`HttpApiAgentFactory` 保留但已被 `IAgentFactory` 端口隔离，控制器与测试均不直接依赖具体类型。

### 9.4 有意保留的散装配置

| 实现 | 参数 | 保留理由 |
|---|---|---|
| `OpenAiChatModel` | `HttpClient, OpenAiOptions` | 协议配置按模型实例不同，`IOptions<T>` 的单例语义不适用；`HttpClient` 由 `IHttpClientFactory` 提供 |
| `McpClient` | `McpServerOptions` | 由 `IMcpClientFactory` 的契约决定，每个 MCP 服务器一份配置 |

### 9.5 宿主差异点

本节记录的是中间状态：当时 `HostServiceOptions` 仍携带宿主在容器外造好的
`ConsoleTraceSink` 与 `ConfirmationProvider` 实例。第 13 章已把它们改为
"宿主自行注册进容器"，`HostServiceOptions` 现在只承载配置覆盖。

---

## 10. 第二轮：组合根内的手工构造（第 11 轮整改）

第 9 章的改造集中在"被依赖方"，组合根本身仍有大量在注册 lambda 里 `new` 出实例的地方。
本轮把**注册 lambda 只允许"选择"、不允许"构造"**作为准则，逐个改造。

### 10.1 新增端口

| 端口 | 位置 | 作用 |
|---|---|---|
| `ISubToolRegistry` | `Abstractions/ISubToolRegistry.cs` | 可汇入组合注册表的工具来源；与对外的 `IToolRegistry` 分成两个服务类型，避免组合层把自己当成来源 |
| `ISharedToolRegistry` | `Abstractions/ISharedToolRegistry.cs` | 标记"可被子代理继承"的来源；委派与转交工具不实现它 |
| `ITraceSinkContributor` | `Abstractions/ITraceSinkContributor.cs` | 可汇入组合轨迹输出目标的单个来源 |
| `IToolAvailability` | `Abstractions/IToolAvailability.cs` | 工具自述当前配置下是否可用；注册表据此筛选 |
| `ISessionStoreFactory` | `Abstractions/ISessionStoreFactory.cs` | 按存储方式挑选会话存储的工厂 |

### 10.2 组合根改造结果

| 组合根 | 改造前 | 改造后 |
|---|---|---|
| `Core/…/ServiceCollectionExtensions` | lambda 内 `new` 三种会话存储与摘要器 | 实现由容器构造；lambda 只做"按配置选哪一个" |
| `Core/…/ServiceCollectionExtensions` | `IPromptBuilder` → `ReActPromptBuilder` | 基础构建器单独注册；带技能装饰的构建器由容器构造 |
| `Tools/…/ServiceCollectionExtensions` | lambda 内 `new ToolRegistry()` 并逐个 `Register` | 工具以 `ITool` 注册，`ToolRegistry` 由容器构造；可用性由工具自述 |
| `Tools/…/ServiceCollectionExtensions` | `new SkillToolRegistry([...])` | 由容器构造，未启用技能时注册表为空 |
| `Tools/…/SubAgentServiceCollectionExtensions` | `new SubAgentToolRegistry()` + `Register` | 构造注入委派与转交工具 |
| `Hosting.Shared/…/ToolExtensions` | `new CompositeToolRegistry(...)` + 服务定位器辅助方法 | 组合注册表由容器构造；删除 `CreateSharedToolRegistries` |
| `Hosting.Shared/…/PromptExtensions` | 按技能开关在两个构建器间切换 | 统一使用带技能装饰的构建器；技能未启用时输出逐字节相同 |
| `Hosting.Shared/…/TraceExtensions` | `new JsonlTraceSink(...)` + `new CompositeTraceSink(...)` | 两者都由容器构造；控制台与文件输出以贡献者端口汇入 |
| `Hosting.Shared/…/OpenAiExtensions` | `OpenAiModelClientFactory` + `new FallbackChatModel(...)` | 保留（协议边界，见 10.4） |
| `OpenAI/…/ServiceCollectionExtensions` | `new OpenAiModelProvider(...)`、`new OpenAiEmbeddingModel(...)` | 两者都由容器构造 |
| `OpenTelemetry/…/OtlpServiceCollectionExtensions` | `new OtlpTraceSink(...)` | 由容器构造 |

### 10.3 顺带修正的副作用

- `JsonlTraceSink` 改为**首次写入时才打开文件**：构造阶段不再产生文件系统副作用，未配置路径时也不留空文件。
- `FileSystemSessionStore` 改为**首次写入时才创建存放目录**：未启用文件存储的宿主不会留下空目录。
- `GetJobStatusTool` 的任务登记表改为可选：没有登记表时工具自述不可用，不进模型可见清单。
- `AskUserTool` 首次接受工具配置：追问开关由工具自身声明，不再由装配处判断。

### 10.4 保留的构造点（及其理由）

| 位置 | 构造 | 理由 |
|---|---|---|
| `OpenAI/…/ServiceCollectionExtensions` | `new OpenAiChatModel(...)` | 协议配置按模型实例不同（备用模型有各自的地址、凭据与模型名），单例选项表达不了 |
| `Hosting.Shared/…/OpenAiExtensions` | `new FallbackChatModel(...)` | 模型清单由配置决定，且组合层本身就是 `IChatModel`，同类型注入会形成循环依赖 |
| `Core/…/ServiceCollectionExtensions` | `new SubAgentRegistry(...)` | 注册表是值持有者，内容由宿主提供的委托给出 |
| `Hosting.Shared/…/SubAgentExtensions` | `new CompositeToolRegistry` / `new FilteringTraceSink` / `new ToolExecutor` / `new ReActAgent` | 子代理覆盖了系统提示词与代理名，无法从容器解析；其余协作者仍取自容器 |

---

## 11. 推理策略改用工厂挑选（第 12 轮整改）

`DefaultReasoningStrategy` 把"按模式挑策略"与"套装饰器"揉在一个实现里：
它自己 `new` 出原生与文本两种策略，既不能被容器管理，也无法在不改动实现的前提下扩展新模式。

改造后的形态：

| 项 | 改造前 | 改造后 |
|---|---|---|
| 模式归属 | 由 `DefaultReasoningStrategy` 内部判断 | 由策略自述：`IReasoningStrategy.Mode` |
| 策略实例 | 实现内部 `new` | 容器注册为 `IReasoningStrategy`，工厂注入 `IEnumerable<IReasoningStrategy>` |
| 选择逻辑 | `DefaultReasoningStrategy.ResolveMode` | `ReasoningStrategyFactory.Create(ReActMode)` |
| 自动模式 | 同上 | 工厂按 `IModelProvider.SupportsNativeToolCalls` 择优，无提供方时退回文本模式 |
| 装饰器 | 实现内部套规划与自检 | 工厂在挑出基础策略后套上 |

涉及的文件：

- 新增 `Core/Reasoning/IReasoningStrategyFactory.cs`（端口）与 `Core/Reasoning/ReasoningStrategyFactory.cs`（实现）。
- 删除 `Core/Reasoning/DefaultReasoningStrategy.cs`。
- `IReasoningStrategy` 新增 `ReActMode Mode { get; }`；原生与文本策略各自声明常量模式，规划与自检装饰器透传内部策略的模式。
- `ReActAgent` 的构造函数由注入 `IReasoningStrategy` 改为注入 `IReasoningStrategyFactory`，在构造时按运行参数中的模式取一次策略。
- `HttpApiAgentFactory` 与 `SubAgentExtensions` 同步改为依赖工厂。

新增一种推理方式现在只需三步：实现 `IReasoningStrategy` 并声明 `Mode`、在容器里登记为 `IReasoningStrategy`、在 `AgentOptions.Mode` 里选它。工厂与 Agent 都不需要改动。

---

## 12. 会话存储改用工厂挑选（第 13 轮整改）

`SessionStoreSelector` 与上一轮的 `DefaultReasoningStrategy` 是同一类问题：
它把"按存储方式挑实现"和"决定用哪个"揉在一起，还直接依赖两个具体存储类型，
新增一种存储方式必须同时改选择器与装配代码。

改造后的形态与推理策略一致：

| 项 | 改造前 | 改造后 |
|---|---|---|
| 方式归属 | 由 `SessionStoreSelector` 内部判断 | 由实现自述：`ISessionStore.Mode` |
| 候选实例 | 选择器直接依赖两个具体类型 | 组合根把候选交给工厂，工厂按 `Mode` 挑选 |
| 选择逻辑 | `SessionStoreSelector.Select()` | `SessionStoreFactory.Create(SessionStorageMode)` |
| 装饰器 | 依赖选择器 | 装饰器由工厂按配置套上，被装饰对象由工厂给出 |

涉及的文件：

- 新增 `Abstractions/SessionStorageMode.cs`（存储方式枚举移到契约层）与
  `Abstractions/ISessionStoreFactory.cs`（工厂端口）。
- 删除 `Core/Sessions/ISessionStoreSelector.cs` 与 `Core/Sessions/SessionStoreSelector.cs`；
  也不另设 `ISessionStoreBackend`——存储方式直接由 `ISessionStore.Mode` 声明。
- `ISessionStore` 新增 `SessionStorageMode Mode { get; }`；内存与文件实现各自声明，
  摘要装饰器透传被装饰对象的模式。
- `SessionStoreFactory` 的候选实现由组合根显式给出：若改用容器里的
  `IEnumerable<ISessionStore>`，枚举会连带"生效的存储"本身，而它又依赖工厂——
  形成循环依赖。
- `AddReActAgent` 的会话存储注册改为：登记两个候选实现、登记工厂、按配置挑出生效的存储。

新增一种存储方式需要两步：实现 `ISessionStore` 并声明 `Mode`、在装配处登记为候选。

---

## 13. 组合根收口：宿主实例与服务组装（第 14 轮整改）

前三轮把"被依赖方"改成了 DI 实现，本轮处理最后两类绕过。

### 13.1 智能体直接注入，不引入构建器

系统当前只有一种 ReAct 实现，为它单设一个构建器抽象反而多一层间接。
`IAgent` 直接注册为 `ReActAgent`；需要按请求创建 Agent 的两处（HTTP 层、子代理）
各自持有容器注入的协作者并直接组装 `ReActAgent`。

> 曾短暂引入过 `IAgentBuilder` + `AgentBuildRequest`：它把"覆盖运行参数、工具集合、
> 轨迹输出"三件事收进一个请求对象，但代价是每个调用方都要经过它才能拿到 Agent。
> 现阶段一个实现撑不起这个抽象，已删除。

### 13.2 工具调用判定独立成端口

`ToolCallGuard` 原先由 `ToolExecutor` 在构造函数里 `new` 出来，
判定策略（钩子否决、人工确认、会话级授权）因此无法单独替换或测试。
现抽出 `IToolCallGuard` 端口，实现注册为单例，执行器改为注入该端口：

| 项 | 改造前 | 改造后 |
|---|---|---|
| 判定器 | `ToolExecutor` 内部 `new ToolCallGuard(...)` | `IToolCallGuard` 端口，由容器注入 |
| 执行器依赖 | 钩子、确认器、授权、审批参数七项 | 工具注册表、执行参数、判定器三项 |
| 判定器依赖 | 全由执行器转发 | 自己直接注入 |

### 13.3 宿主提供的实例改为宿主自行注册

| 项 | 改造前 | 改造后 |
|---|---|---|
| 控制台轨迹 | `HostServiceOptions.ConsoleTraceSink` 携带容器外 `new` 出来的渲染器 | 宿主自己把渲染器注册为 `ITraceSinkContributor` |
| 人工确认器 | `HostServiceOptions.ConfirmationProvider` 携带容器外 `new` 出来的确认器 | 宿主自己注册 `IConfirmationProvider`，共用装配的默认实现不会顶替它 |

`HostServiceOptions` 因此只承载**配置覆盖**，不再承载已构造的服务实例。

是否输出到控制台由来源自己回答：`ITraceSinkContributor` 新增 `IsEnabled`，
`ConsoleRenderer` 依据 `Tracing:Console` 声明，`JsonlTraceSink` 依据是否配置了目标文件声明，
`CompositeTraceSink` 按此取舍——组合层不必知道每种来源的开关含义。

### 13.4 默认实现也由容器构造

`NullTraceSink`、`NoOpAgentHooks`、`DenyByDefaultConfirmationProvider` 原先以共享静态实例注册，
改为按类型注册：注册表里不再出现"容器外造好的对象"。

### 13.5 仍然保留的构造点（及其理由）

| 位置 | 构造 | 理由 |
|---|---|---|
| `OpenAI/…/ServiceCollectionExtensions`、`OpenAiModelClientFactory`、`OpenAiModelProvider` | `new OpenAiChatModel(...)` | 协议配置按模型实例不同（备用模型有各自的地址、凭据与模型名），单例选项表达不了 |
| `Hosting.Shared/…/OpenAiExtensions` | `new FallbackChatModel(...)` | 模型清单由配置决定，且组合层本身就是 `IChatModel`，同类型注入会形成循环依赖 |
| `Hosting.Shared/…/McpExtensions` | 容器外建立的 MCP 注册表 | MCP 连接与工具发现只能异步建立，容器不支持异步工厂 |
| `Core/…/ServiceCollectionExtensions` | `new SubAgentRegistry(...)`、`new SessionStoreFactory(...)` | 值持有者：内容由宿主提供的委托或候选清单给出，本身没有依赖 |
| `Core/…/ReasoningStrategyFactory` | `new PlanAndExecuteStrategy(...)` / `new ReflectionStrategy(...)` | 装饰器要包住具体的基础策略，工厂是它们的组装点 |
| `HttpApi/…/HttpApiAgentFactory`、`Hosting.Shared/…/SubAgentFactory` | `new ReActAgent(...)`、`new CompositeToolRegistry(...)`、`new ToolExecutor(...)`、`new FilteringTraceSink(...)` | 组装点本身：它们产出的实例与主代理不同（覆盖的参数、排除委派工具的工具集合、不转发增量的轨迹） |





