# ReAct Agent (.NET 10) 开发计划

> 项目：`ReActAgent`
> 目标语言/框架：C# / .NET 10 (`net10.0`, C# 14)
> 模型协议：OpenAI 标准协议（`/v1/chat/completions`，含 `tools` 与 SSE 流式）
> 文档状态：**待评审 → 评审通过后作为执行基线**

---

## 0. 已确认的决策基线

| # | 议题 | 决策 |
|---|---|---|
| D1 | 目标框架 | 仅 `net10.0`，不做多目标框架 |
| D2 | ReAct 形态 | **双模式并存**：`NativeToolCall`（原生 function calling）+ `Textual`（经典 Thought/Action/Observation 文本解析） |
| D3 | 工具范围 | 计算器 / 时间 / 文件（沙箱）/ HTTP（域名白名单）/ Shell（默认关闭）/ MCP（可插拔工具源） |
| D4 | 流式输出 | 需要，完整支持 SSE（内容增量 + tool_call 增量累积） |
| D5 | 服务商 | 仅实现 OpenAI 协议；通过 `IModelProvider` + `BaseUrl` 保留扩展能力 |
| D6 | MCP | 支持；`IToolRegistry` 设计为可组合，MCP 作为独立实现接入 |
| D7 | 会话记忆 | 需要；首版仅内存实现，抽象 `ISessionStore` 便于后续扩展（文件 / 远程存储） |
| D8 | 测试框架 | xUnit + FluentAssertions + Microsoft.NET.Test.Sdk |
| D9 | 命名 | 命名空间与项目名统一为 `ReActAgent.*` |
| D10 | 本地环境 | 不提供 docker-compose；由使用者提供测试 API Key 与地址 |
| D11 | 端口下沉 | `IPromptBuilder`、`ITraceSink`、`TraceEvent`/`TraceEventType` 由 Core 移入 Abstractions，实现类留在 Core 与 Cli——端口只放抽象层，范式无关的执行骨架才能在契约层复用 |
| D12 | Agent 基类 | Core 提供 `AgentBase`（public abstract，成员 protected），承载范式无关的执行骨架（任务预算、会话读写、消息装配、结果组装、轨迹发射、钩子通知、重试包装）；`ReActAgent` 只保留推理循环、终止判定与工具执行 |

### 0.1 环境变量约定（不入库、不落盘）

| 变量 | 用途 | 示例 |
|---|---|---|
| `OPENAI_API_KEY` | 模型服务鉴权 | `sk-xxxx` |
| `OPENAI_BASE_URL` | 服务地址（含 `/v1`） | `https://api.openai.com/v1` |
| `OPENAI_MODEL` | 模型名 | `gpt-4o-mini` |
| `REACT_SESSION_DIR` | 可选：会话落盘目录（预留） | `./.sessions` |

密钥读取优先级：`环境变量 > appsettings.json`；配置文件中的 `ApiKey` 允许为空并在启动时校验（为空则报明确错误，不静默失败）。

---

## 1. 架构总览

```
┌────────────────────────────────────────────────────────────┐
│  ReActAgent.Cli            演示宿主：REPL / 单次问答          │
│  ReActAgent.Hosting        服务宿主：进程装配与启动           │
├────────────────────────────────────────────────────────────┤
│  ReActAgent.HttpApi        HTTP API 层：Controller / Swagger  │
├────────────────────────────────────────────────────────────┤
│  ReActAgent.Mcp            MCP 客户端（官方 SDK 适配层）      │
├────────────────────────────────────────────────────────────┤
│  ReActAgent.Tools          工具集 + 注册表 + Schema 生成      │
├────────────────────────────────────────────────────────────┤
│  ReActAgent.Core           Agent 基类 / ReAct 引擎 / 终止 / 记忆 │
├────────────────────────────────────────────────────────────┤
│  ReActAgent.OpenAI         OpenAI 协议适配器（含 SSE 流式）    │
├────────────────────────────────────────────────────────────┤
│  ReActAgent.Abstractions   领域模型 + 端口接口（零依赖）       │
└────────────────────────────────────────────────────────────┘
```

**依赖规则（强制）**

- `Abstractions` 不依赖任何其它项目与第三方包。
- `Core` 只依赖 `Abstractions` + `Microsoft.Extensions.Options` + `Microsoft.Extensions.DependencyInjection.Abstractions` + `Microsoft.Extensions.Logging.Abstractions`。
- `OpenAI` 只依赖 `Abstractions` + `Microsoft.Extensions.Http`。
- `Tools` 只依赖 `Abstractions`。
- `Mcp` 只依赖 `Abstractions`。
- `HttpApi` 只依赖 `Abstractions` + `Core`（不引用 `OpenAI` / `Tools` / `Mcp`）。
- `Cli` 与 `Hosting` 是组合根，依赖全部实现层。
- 禁止反向依赖；禁止 `Core → OpenAI`。

---

## 2. 目录结构（当前态）

> 本节已按最终实现同步。与原始设计稿的差异见
> [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md) 第 2 节。

```
ReActAgent/
├── ReActAgent.slnx                    # 解决方案（.slnx 格式）
├── Directory.Build.props              # 全仓库编译期约束
├── Directory.Packages.props           # 中央包版本管理
├── .editorconfig
├── nuget.config                       # 固定包源，避免多源导致的还原不稳定
├── .gitignore
├── README.md
├── AGENTS.md                          # 开发规范（强制约束）
├── docs/
│   ├── DEVELOPMENT_PLAN.md            # 本文档
│   ├── DEVELOPMENT_PLAN-STATUS.md     # 执行进度与实现差异
│   ├── REMEDIATION_PLAN.md            # 遗留问题修复计划与执行记录
│   ├── SKILL_DESIGN.md                # 技能支持设计方案
│   ├── SKILL_IMPLEMENTATION_PLAN.md   # 技能支持实施任务计划
│   ├── ACCEPTANCE_CHECKLIST.md        # 验收清单（可执行命令）
│   ├── ARCHITECTURE.md                # 分层详解与数据流
│   └── USAGE.md                       # 使用手册
├── scripts/
│   ├── check-coverage.sh              # 覆盖率门禁
│   ├── check-secrets.sh               # 密钥扫描
│   └── check_coverage.py              # 覆盖率汇总与阈值判定
├── samples/
│   └── skills/demo-skill/SKILL.md     # 示例技能
├── src/
│   ├── ReActAgent.Abstractions/       # 领域模型 + 端口 + 异常（零第三方依赖）
│   │   ├── IAgent.cs  IChatModel.cs  IModelProvider.cs
│   │   ├── ISessionStore.cs  ISessionStoreFactory.cs  ISkillProvider.cs  ITool.cs  IToolRegistry.cs
│   │   ├── IPromptBuilder.cs  ITraceSink.cs  IAgentHooks.cs
│   │   ├── IConfirmationProvider.cs  IEmbeddingModel.cs  IMessageSummarizer.cs
│   │   ├── ISoulProvider.cs  IToolRiskMetadata.cs
│   │   ├── Exceptions/                # 8 个异常类型
│   │   └── Models/                    # 21 个领域模型（含 TraceEvent）
│   ├── ReActAgent.Core/               # ReAct 引擎
│   │   ├── ReActAgent.cs  AgentBase.cs  AgentOptions.cs  TokenUsageTotals.cs
│   │   ├── Execution/                  # 工具执行器、执行参数与审批判定
│   │   ├── Extensions/                 # DI 装配入口
│   │   ├── Observability/              # 轨迹输出（4 种实现）
│   │   ├── Prompting/                  # 提示词构建（含技能感知装饰器）
│   │   ├── Reasoning/                  # 双模式推理策略与文本解析器
│   │   ├── Resilience/                 # 重试策略
│   │   ├── Sessions/                   # 内存与文件会话存储、滚动摘要、配置
│   │   ├── Soul/                       # 人设装载与来源
│   │   └── Termination/                # 终止策略组合
│   ├── ReActAgent.OpenAI/             # OpenAI 协议适配
│   │   ├── OpenAiChatModel.cs  OpenAiModelProvider.cs  OpenAiEmbeddingModel.cs
│   │   ├── OpenAiOptions.cs  OpenAiEmbeddingOptions.cs  OpenAiProtocolMapper.cs
│   │   ├── Dtos/                       # 协议 DTO（internal）
│   │   ├── Extensions/                 # DI 装配入口
│   │   └── Streaming/                  # SSE 解析
│   ├── ReActAgent.Tools/              # 工具层
│   │   ├── ToolRegistry.cs  CompositeToolRegistry.cs  ToolBase.cs
│   │   ├── ToolAttribute.cs  ToolDiscovery.cs  ToolSchemaFactory.cs
│   │   ├── PathSafety.cs               # 路径安全公共逻辑
│   │   ├── BuiltIn/                    # 7 个内置工具 + 表达式求值器
│   │   ├── Extensions/                 # DI 装配入口
│   │   ├── Options/                    # 工具配置
│   │   └── Skills/                     # 技能装载与 load_skill 工具
│   ├── ReActAgent.Mcp/                # MCP 客户端（官方 SDK 适配层）
│   │   ├── IMcpClientFactory.cs  IMcpTransportFactory.cs
│   │   ├── SdkMcpClientFactory.cs  SdkMcpTransportFactory.cs
│   │   ├── McpClient.cs  McpTool.cs  McpToolDescriptor.cs
│   │   ├── McpToolRegistry.cs  McpToolRegistryFactory.cs  McpContentExtractor.cs
│   │   ├── McpOptions.cs  McpServerOptions.cs  McpServerEntry.cs
│   │   ├── McpOAuthOptions.cs  McpTransportMode.cs  McpException.cs
│   │   └── Extensions/                 # DI 装配入口
│   ├── ReActAgent.HttpApi/            # HTTP API 层（Controller / DTO / SSE / Swagger）
│   │   ├── Controllers/                # ChatController / HealthController
│   │   ├── Contracts/                  # 请求与响应 DTO
│   │   ├── Sse/                        # SSE 帧格式化与轨迹输出
│   │   ├── Agents/                     # 按请求创建 Agent 的工厂
│   │   ├── Serialization/              # 统一的 JSON 序列化约定
│   │   ├── Swagger/                    # OpenAPI 文档与 UI（默认关闭）
│   │   ├── Extensions/                 # DI 装配入口
│   │   └── Options/                    # Swagger 配置
│   ├── ReActAgent.Hosting/            # 服务宿主（只装配与启动）
│   │   └── Program.cs
│   └── ReActAgent.Cli/                # 演示宿主（唯一允许写控制台的项目）
│       ├── Program.cs  CommandLineOptions.cs  ConsoleRenderer.cs
│       ├── ConsoleTimelineRenderer.cs  ConsoleConfirmationProvider.cs
│       └── appsettings.json
└── tests/
    ├── ReActAgent.Tests/              # 单元测试（零网络）
    │   ├── Cli/  Core/  Domain/  Fakes/  HttpApi/  Mcp/  OpenAI/  Tools/
    ├── ReActAgent.Tests.Integration/   # 集成测试（需环境变量，缺失时自动跳过）
    │   ├── LiveEnvironment.cs  LiveModelTests.cs  McpLiveTests.cs
    └── ReActAgent.SessionProbe/        # 跨进程锁竞争探针（测试辅助程序，非测试项目）
```

## 3. 核心契约（签名级设计，实施时以此为准）

```csharp
// —— LLM 端口（Abstractions）
public interface IChatModel
{
    Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default);
    IAsyncEnumerable<ChatResponseChunk> StreamAsync(ChatRequest request, CancellationToken ct = default);
}

// —— 工具端口
public interface ITool
{
    string Name { get; }
    string Description { get; }
    JsonElement ParametersSchema { get; }                       // JSON Schema
    Task<ToolResult> ExecuteAsync(ToolCall call, CancellationToken ct = default);
}

// —— 工具注册表（可组合：内置 / 技能 / MCP / 自定义）
public interface IToolRegistry
{
    IReadOnlyList<ToolDefinition> Definitions { get; }
    bool Contains(string name);
    ITool Resolve(string name);                                 // 找不到抛 ToolNotFoundException
}

// —— 模型提供方（为 D5 的可扩展性预留）
public interface IModelProvider
{
    bool SupportsNativeToolCalls { get; }
    IChatModel CreateChatModel(ModelProfile profile);
}

// —— Agent
public interface IAgent
{
    Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default);
    Task<AgentResult> ResumeAsync(string sessionId, string userInput, CancellationToken ct = default);
}

// —— 会话记忆
public interface ISessionStore
{
    Task<AgentSession> GetOrCreateAsync(string sessionId, CancellationToken ct = default);
    Task SaveAsync(AgentSession session, CancellationToken ct = default);
    Task<AgentSession> UpdateAsync(string sessionId, Func<AgentSession, AgentSession> updater, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListSessionIdsAsync(CancellationToken ct = default);
    Task<bool> RemoveAsync(string sessionId, CancellationToken ct = default);
}

// —— 技能来源
public interface ISkillProvider
{
    IReadOnlyList<AgentSkill> List();
    AgentSkill? Find(string name);                              // 大小写不敏感；未找到返回 null
}
```

**领域模型要点**

- `ChatMessage`：不可变 `sealed record`，工厂方法 `System()/User()/Assistant()/Tool()`；`Assistant` 可携带 `IReadOnlyList<ToolCall>`。
- `ToolCall`：`Id + FunctionName + ArgumentsJson`（保留原始 JSON 字符串，避免序列化往返精度丢失）。
- `ToolResult`：`ToolCallId + Content + IsError`；失败同样可回填为 `role=tool` 消息。
- `ChatRequest`：`Messages + Tools + Temperature + MaxTokens + TopP + StopSequences + Stream + ToolChoice + ExtraBody`（`ExtraBody` 用于透传厂商扩展字段，如 `reasoning_content`）。
- `ChatResponseChunk`：`ContentDelta + ToolCallDeltas(带 Index) + FinishReason + Usage`。
- `AgentSkill`：`Name + Description + Body + SourcePath? + Resources`（来源路径不进入提示词）。
- 全部集合属性对外只读（`IReadOnlyList<T>`），杜绝外部篡改。

> 本节签名与 `src/ReActAgent.Abstractions` 保持一致；差异说明见
> [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md) 第 2 节。

---

## 4. ReAct 循环规格

```
输入 userInput（可选 sessionId）
 │
 ├─ 载入会话历史 → messages = [system(ReAct 提示词), ...历史, user(本次输入)]
 │
 └─ for i in 0..MaxIterations-1
      │
      ├─ step = await strategy.NextStepAsync(messages, ct)
      │     ├─ NativeToolCallStrategy
      │     │    流式：累积 content / tool_call 分片 → 组装完整 assistant 消息
      │     │    若有 tool_calls → ReasoningStep(Action)；否则 → ReasoningStep(FinalAnswer)
      │     └─ TextualReasoningStrategy
      │          解析 "Thought: / Action: / Action Input: / Observation: / Final Answer:"
      │          Action → 解析出 tool 名与参数；Final Answer → 结束；否则按"未理解"重试一次
      │
      ├─ 若 FinalAnswer → 追加 assistant 消息 → 返回 AgentResult
      │
      ├─ 若 Action(s)：
      │     ├─ 并发执行（同轮多个 tool_call 用 Task.WhenAll，ParallelToolCalls 可关）
      │     ├─ 成功 → ToolResult(Content=输出)
      │     ├─ 异常/超时 → ToolResult(IsError=true, Content="错误: ...")  ← 不中断，交给模型自我纠正
      │     └─ 每个结果回填为 role=tool 消息（携带 tool_call_id）
      │
      └─ 继续下一轮

超出 MaxIterations → 抛 MaxIterationsExceededException（AgentResult 同时携带已产生的轨迹）
```

### 4.1 双模式差异与选择策略

| 维度 | NativeToolCall | Textual |
|---|---|---|
| 工具描述传递 | `tools` 字段（JSON Schema） | 系统提示词内嵌工具清单与调用格式说明 |
| Action 来源 | `tool_calls` 数组 | 文本正则解析 `Action:` / `Action Input:` |
| Observation 回填 | `role=tool` 消息 + `tool_call_id` | 追加 `Observation: ...` 到上下文 |
| 并行工具调用 | 协议原生支持 | 需自行拆分多条 Action |
| 适用模型 | 支持 function calling 的模型 | 不支持 function calling 的模型（小模型/部分国产模型） |
| 选型 | 默认 | `AgentOptions.Mode` 或运行时按 `IModelProvider.SupportsNativeToolCalls` 自动降级 |

**文本模式解析容错要求**：大小写不敏感、允许多余空行与缩进、容忍 ```json 代码块包裹、`Action Input` 支持 JSON 对象 / 纯文本 / 数字三种形态、单条响应中出现多个 `Action:` 时按序依次执行。

### 4.2 终止策略

`ITerminationStrategy` 组合（`CompositeTerminationStrategy`，任一命中即终止）：

1. `FinalAnswerTerminationStrategy`：识别最终答案（Native 模式：无 tool_calls 的 assistant 回复；Textual 模式：出现 `Final Answer:`）。
2. `MaxIterationsTerminationStrategy`：`MaxIterations` 硬上限。
3. `ConsecutiveErrorTerminationStrategy`：连续 N 次工具错误即终止，防止死循环。

> **超时预算的落地方式**：整体超时预算未实现为终止策略，而是由
> `AgentOptions.TaskTimeout` + 取消令牌实现——超时会中止正在进行的模型调用与工具执行，
> 并抛出 `AgentTimeoutException` 与"用户主动取消"区分开。终止策略只负责"何时收敛"，
> 超时属于"被迫中止"，语义不同。

### 4.3 错误与韧性

| 故障 | 处理 |
|---|---|
| 工具抛出异常 | 转 `IsError=true` 的 Observation 回喂模型，循环继续 |
| 工具超时 | `ToolExecutionOptions.Timeout` 到期 → 转错误 Observation |
| 工具不存在 | `ToolNotFoundException` → 转错误 Observation（同时在轨迹中标记） |
| 模型 HTTP 5xx / 429 | `IRetryPolicy` 指数退避重试（可配次数与退避基数），耗尽 → `ModelInvocationException` |
| 模型返回非 JSON / 字段缺失 | `ProtocolException` → 重试 1 次后抛出 |
| 流式中途断开 | 视为该轮失败，允许重试本轮（不提交半截消息） |
| 用户 Ctrl+C | `CancellationToken` 贯穿全链路，优雅退出并输出已有轨迹 |

---

## 5. 流式输出设计

- `OpenAiChatModel.StreamAsync` 产出 `ChatResponseChunk`。
- SSE 解析器 `SseStreamReader` 负责：按空行切分事件、解析 `data:` 载荷、识别 `data: [DONE]` 终止、忽略注释行与未知事件、容忍跨 chunk 断裂。
- **tool_call 增量累积**：`delta.tool_calls[].index` 标识同一调用的分片，需按 index 聚合 `id / function.name / function.arguments`，聚合完成后才允许执行工具。
- CLI `ConsoleRenderer` 负责渲染：assistant 正文增量直出；`Thought:`/`Action:`/`Observation:` 分步彩色标注；工具参数与结果做长度截断（默认 500 字符）后打印。
- 非流式路径（`CompleteAsync`）保持可用，用于测试与不兼容场景；由 `AgentOptions.Stream` 控制。

---

## 6. MCP 集成设计

> 2026-12 变更：MCP 协议层改用官方 `ModelContextProtocol.Core` SDK（Apache-2.0），
> 自实现的 JSON-RPC 2.0 与传输层已删除。实施计划见 [MCP_SDK_REFACTOR_PLAN.md](MCP_SDK_REFACTOR_PLAN.md)。

- 传输：`McpTransportFactory` 把配置映射为官方 SDK 的传输 —— `StdioClientTransport`（启动子进程，stdin/stdout）、`HttpClientTransport`（Streamable HTTP，支持 SSE 自动回退、会话恢复、附加头与 OAuth）。
- `McpClient`：适配层，封装 SDK 的握手（`initialize`）、`tools/list` 与 `tools/call`，并把 SDK 异常映射为本项目的 `McpException`。
- `McpToolRegistry : IToolRegistry`：把 MCP 的 tool 描述映射为 `ITool`，因此可与内置 `ToolRegistry` 通过 `CompositeToolRegistry` 合并，对 Agent 完全透明。
- 配置：`appsettings.json` 的 `Mcp:Servers` 数组（name / transport / command / args / url / env / headers / oauth），支持多服务器。
- 失败降级：MCP 服务器不可用时不影响内置工具与主流程，仅记录告警并跳过该服务器。

---

## 7. 会话记忆设计

- `AgentSession`：`SessionId + List<ChatMessage> Messages + CreatedAt/UpdatedAt + Metadata`。
- `InMemorySessionStore`：基于 `ConcurrentDictionary`，线程安全，支持 TTL 清理与容量上限（默认 1000 会话 / 每会话 500 条消息，超限按 FIFO 截断）。
- `Agent.RunAsync` / `ResumeAsync`：新会话走 `RunAsync`，带 `sessionId` 走 `ResumeAsync` 载入历史。
- 扩展预留：`ISessionStore` 已抽象。新增实现类、声明存储方式、增加 `SessionStorageMode` 取值并登记为 `ISessionStore` 即可接入其它存储；已有候选保持登记。`ISessionStoreFactory` 按配置挑选，智能体通过工厂取存储，不改核心。

---

## 8. 工具集规格

| 工具 | 参数 | 约束 |
|---|---|---|
| `calculator` | `expression` | 表达式求值，禁止反射/类型名访问；除零等异常转为错误 Observation |
| `current_time` | `timezone?` | 默认 UTC+本地 |
| `read_file` / `write_file` / `list_directory` | `path`, `content?` | 限定在 `ToolOptions.SandboxRoot` 内；拒绝 `..` 穿越与符号链接逃逸；单文件大小上限 |
| `http_request` | `url`, `method?`, `body?`, `headers?` | 域名白名单 `ToolOptions.AllowedHosts`；方法白名单 `ToolOptions.AllowedMethods`（默认仅 `GET`/`HEAD`，写入类方法需显式放开）；仅 http/https；超时上限；响应体截断 |
| `run_shell` | `command` | **默认禁用**（`EnableShellTool=false`）；启用需显式配置 + 命令黑名单；执行超时强制 |
| MCP 工具 | 由服务器提供 | 名称加服务器前缀避免冲突（如 `mcp__github__create_issue`） |

工具注册：既支持 `[Tool]` 特性 + 反射自动注册（`ToolDiscovery.RegisterFromAssembly`），也支持手工 `new` 注入。

---

## 9. 配置项清单

| 段 | 键 | 默认 | 说明 |
|---|---|---|---|
| `OpenAI` | `BaseUrl` | `https://api.openai.com/v1` | OpenAI 兼容地址 |
| | `ApiKey` | 空 | 优先读 `OPENAI_API_KEY`；**禁止写入入库的配置文件** |
| | `Model` | `gpt-4o-mini` | 优先读 `OPENAI_MODEL` |
| | `TimeoutSeconds` | `120` | 单次请求超时 |
| | `MaxRetries` | `3` | 失败重试次数（实际配置项为 `Agent:MaxModelRetries`） |
| | `Organization` | 空 | 可选 |
| `Agent` | `Mode` | `NativeToolCall` | `NativeToolCall` / `Textual` / `Auto` |
| | `MaxIterations` | `12` | ReAct 循环上限 |
| | `Temperature` | `0.2` | 采样温度 |
| | `MaxTokens` | 空 | 可选上限 |
| | `ParallelToolCalls` | `true` | 同轮多工具并行 |
| | `Stream` | `true` | 是否流式 |
| | `SystemPrompt` | 空 | 自定义系统提示词（覆盖默认模板） |
| | `MaxToolOutputChars` | `4000` | 工具输出截断长度 |
| | `MaxConsecutiveErrors` | `3` | 连续工具错误达该次数即终止 |
| | `ToolTimeout` | `00:00:30` | 单次工具调用超时 |
| | `TaskTimeout` | `00:05:00` | 单次任务总时长上限，超时抛 `AgentTimeoutException` |
| | `EnableSessionMemory` | `true` | 是否启用会话记忆 |
| `Session` | `MaxSessions` | `1000` | 内存会话上限 |
| | `MaxMessagesPerSession` | `500` | 单会话消息上限 |
| | `TimeToLive` | `1.00:00:00` | 会话存活时长 |
| `Tools` | `SandboxRoot` | `./.sandbox` | 文件工具根目录 |
| | `AllowedHosts` | 空数组 | HTTP 工具白名单（空 = 禁止 HTTP） |
| | `AllowedMethods` | `["GET","HEAD"]` | HTTP 允许的请求方法 |
| | `EnableShellTool` | `false` | Shell 工具开关 |
| | `MaxFileSizeBytes` | `1048576` | 单文件大小上限 |
| | `HttpTimeoutSeconds` | `30` | HTTP 请求超时 |
| | `MaxHttpResponseChars` | `20000` | HTTP 响应体截断长度 |
| | `ShellTimeoutSeconds` | `30` | Shell 命令超时 |
| `Mcp` | `Enabled` | `false` | MCP 总开关 |
| | `Servers[]` | 空 | 服务器列表 |
| `Tracing` | `Console` | `true` | 控制台轨迹 |
| | `JsonlPath` | 空 | 开启则写 JSONL 轨迹文件 |

---

## 10. 依赖清单

**运行时**

| 包 | 用途 | 归属项目 |
|---|---|---|
| `Microsoft.Extensions.Http` | `IHttpClientFactory` | OpenAI |
| `Microsoft.Extensions.Options` | Options 模式 | Core, OpenAI, Tools |
| `Microsoft.Extensions.Configuration` / `.Json` / `.EnvironmentVariables` | 配置 | Cli |
| `Microsoft.Extensions.DependencyInjection` | 装配 | Cli |
| `Microsoft.Extensions.Logging.Abstractions` / `.Console` | 日志 | Core, Cli |

**测试**

`xunit` / `xunit.runner.visualstudio` / `FluentAssertions` / `Microsoft.NET.Test.Sdk` / `Microsoft.Extensions.Options` / `Microsoft.Extensions.Logging.Abstractions`（测试用 stub）。

**明确不引入**：任何模型厂商 SDK（OpenAI/Azure/DeepSeek/Qwen 等）、官方 `ModelContextProtocol` 之外的任何 MCP 实现、任何 DI 容器以外的重型框架。

**已引入**：官方 MCP C# SDK 的 `ModelContextProtocol.Core`（Apache-2.0，只取客户端能力，不引入含宿主与 DI 扩展的主包）。

---

## 11. 实施阶段（Milestones）

> 单人粗略工期，仅用于排期参考。每个阶段结束必须"可编译 + 测试通过"方可进入下一阶段。

| 阶段 | 内容 | 交付物 | 估算 |
|---|---|---|---|
| **M0** | 仓库脚手架：sln、Directory.Build.props、Directory.Packages.props、.editorconfig、.gitignore、目录骨架 | 空解决方案可 `dotnet build` | 0.5d |
| **M1** | Abstractions：全部领域模型 + 6 个接口 + 异常体系 | 契约层编译通过 | 1.5d |
| **M2** | OpenAI 适配器：DTO、`OpenAiProtocolMapper`、`OpenAiChatModel`（非流式）、错误映射、`IHttpClientFactory` 接入 | 能发起一次真实/模拟 chat 调用 | 2d |
| **M3** | OpenAI 流式：SSE 解析器、`StreamAsync`、tool_call 分片累积 | 流式可输出，工具参数正确聚合 | 1.5d |
| **M4** | Core 引擎：ReAct 循环、AgentOptions、终止策略、ToolExecutor、RetryPolicy、PromptBuilder | 引擎可跑（用 fake model） | 2.5d |
| **M5** | 推理策略双模式：`NativeToolCallStrategy`、`TextualReasoningStrategy` + 三个解析器 | 两种模式端到端可跑 | 2d |
| **M6** | 工具层：`ToolRegistry`、`ToolSchemaFactory`、`[Tool]` 自动注册、5 个内置工具 + 沙箱/白名单 | 工具可被模型调用 | 2d |
| **M7** | 会话记忆 + 可观测：`AgentSession`、`InMemorySessionStore`、`ITraceSink` 三种实现 | 多轮可用，轨迹可落盘 | 1.5d |
| **M8** | CLI 与配置：`Program.cs`、REPL/单次模式、`appsettings.json`、DI 扩展、ConsoleRenderer | `dotnet run` 可交互使用 | 1.5d |
| **M9** | MCP：`IMcpTransport`、stdio/http 实现、`McpClient`、`McpToolRegistry`、配置 | MCP 工具可被发现与调用 | 2.5d |
| **M10** | 测试补齐：单测 + 协议契约测试 + 集成测试（环境变量门控） | 覆盖率 ≥ 80%（Core/OpenAI/Tools） | 2d |
| **M11** | 文档：README、ARCHITECTURE、USAGE；最终联调与代码走查 | 交付验收 | 1d |

**总计约 20 人日**，可拆为 4 个迭代：
- 迭代 1（M0–M3）：契约 + 协议层打通 → 里程碑"能跟模型对话并流式输出"
- 迭代 2（M4–M6）：ReAct 引擎 + 双模式 + 工具 → 里程碑"Agent 能自主调工具解决问题"
- 迭代 3（M7–M8）：记忆 + 追踪 + CLI → 里程碑"可交付演示程序"
- 迭代 4（M9–M11）：MCP + 测试 + 文档 → 里程碑"可交付工程质量"

---

## 12. 测试计划

| 分类 | 覆盖点 | 位置 |
|---|---|---|
| 领域模型 | 不可变性、集合只读、`ToolCall` JSON 保真 | `Domain/ModelTests.cs` |
| ReAct 循环 | 正常收敛、最大迭代、工具错误后自我纠正、多工具并行、空响应 | `Core/ReActAgentTests.cs` |
| 文本解析 | 大小写、空行、代码块包裹、JSON/文本/数字三种参数、多 Action、缺失字段 | `Core/TextualParserTests.cs` |
| 终止策略 | Final Answer 命中、迭代上限、连续错误终止 | `Core/TerminationTests.cs` |
| 工具执行 | 异常→Observation、超时、工具不存在、并发顺序稳定 | `Core/ToolExecutorTests.cs` |
| 会话 | 创建/续接/隔离、容量截断、并发访问 | `Core/SessionTests.cs` |
| 依赖注入 | 会话存储注册、协作者可解析、工具与协议层装配 | `Core/ServiceCollectionExtensionsTests.cs`、`Tools/ServiceCollectionExtensionsTests.cs`、`OpenAI/ServiceCollectionExtensionsTests.cs` |
| 轨迹输出 | 控制台汇聚、JSONL 写入与释放、内存轨迹 | `Core/CompositeTraceSinkTests.cs`、`Core/JsonlTraceSinkTests.cs`、`Core/MemoryTraceSinkTests.cs` |
| 协议映射 | 请求 JSON 字段（`tools`/`tool_choice`/`stream`）、响应反序列化、未知字段忽略、`ExtraBody` 透传 | `OpenAI/MappingTests.cs` |
| SSE | 分片边界、空行/`[DONE]`、注释行、tool_call 分片聚合、异常载荷 | `OpenAI/SseParsingTests.cs` |
| HTTP 层 | 4xx/5xx/429 → 重试与异常映射、超时、非 JSON 响应 | `OpenAI/OpenAiChatModelTests.cs` |
| 工具实现 | 计算器边界与非法表达式、文件沙箱逃逸拒绝、HTTP 域名白名单与方法白名单拦截、Shell 默认禁用与黑名单 | `Tools/*.cs` |
| MCP | 握手、工具列举与调用、错误响应、连接关闭、双传输失败路径、服务器降级 | `Mcp/McpClientTests.cs`、`Mcp/McpToolRegistryTests.cs`、`Mcp/HttpMcpTransportTests.cs`、`Mcp/StdioMcpTransportTests.cs` |
| 集成（需密钥） | 真实模型跑通一轮 ReAct、流式、会话记忆、沙箱读写与越权拒绝、MCP 工具发现 | `ReActAgent.Tests.Integration/LiveModelTests.cs`、`ReActAgent.Tests.Integration/McpLiveTests.cs`，`[Trait("Category","Integration")]`，缺环境变量自动跳过 |

**覆盖率门禁**：`bash scripts/check-coverage.sh` 校验 Abstractions ≥ 85%、Core/OpenAI/Tools ≥ 80%、Mcp ≥ 60%。
**验收清单**：`docs/ACCEPTANCE_CHECKLIST.md` 把第 15 章的验收标准拆成可执行命令。

**测试原则**：单测默认零网络；HTTP 通过 `StubHttpMessageHandler` 拦截；模型通过 `ScriptedChatModel` 脚本化。

---

## 13. 代码规范与工程约定

- `Nullable enable` + `TreatWarningsAsErrors` + `AnalysisLevel=latest`；开启 IDE analyzers 建议集。
- 命名空间匹配目录；一个类型一个文件；禁止 `public` 字段，一律属性。
- 构造函数注入，无静态服务定位器；异步方法以 `Async` 结尾并透传 `CancellationToken`。后续服务一律由容器装配。
- 同一端口有多个实现时，候选全部登记，使用方依赖工厂按配置挑选，或用键控登记按配置键取出实现；生效实现不回登同一端口。`Add`、`TryAdd`、`TryAddEnumerable` 只决定登记几次和宿主能否覆盖。构造函数拿不到共享状态、可选协作者或请求作用域依赖时，用工厂委托构造实例。跨请求状态用单例，绑定本次请求的实例用请求作用域。
- 领域模型优先 `record` / `sealed class` + `init`。
- 注释使用中文，XML doc 对公共 API 必备。
- 提交规范：Conventional Commits（`feat(core): ...` / `fix(openai): ...` / `test: ...` / `docs: ...`）。
- 提交粒度：一个 Milestone 至少一次提交，接口签名变更与实现变更分开提交。

---

## 14. 风险与缓解

| 风险 | 影响 | 缓解 |
|---|---|---|
| 部分模型 tool_call 参数流式分片格式不一致 | 流式下参数拼装错误 | 聚合逻辑按 `index` 聚合且对 `arguments` 做增量拼接；提供非流式降级开关 |
| 文本模式解析鲁棒性不足（模型不守格式） | Action 解析失败 | 多次容错 + 失败信息回喂 + 提示词强化 + 提供"重试一次"策略 |
| 工具副作用（写文件/Shell）误用 | 破坏环境 | 沙箱 + 白名单 + Shell 默认关闭 + 显式确认开关 |
| 上游 API 字段变动 | 协议解析失败 | DTO 宽松解析 + 未知字段忽略 + `ExtraBody` 透传 + 契约测试兜底 |
| 内存会话无限增长 | 内存泄漏 | 每会话消息上限 + 会话数上限 + TTL 清理 |
| 敏感信息泄漏到轨迹文件 | 安全问题 | 轨迹输出截断 + 头部类工具默认不记录完整内容 + 文档提示 |

---

## 15. 验收标准（Definition of Done）

1. `dotnet build` 全解决方案无警告（TreatWarningsAsErrors 生效）。
2. `dotnet test` 全绿；集成测试在无密钥环境下自动跳过而非失败。
3. CLI 可用两种模式跑通至少 3 个真实场景：
   - 需要计算 + 联网信息 → 多轮工具调用后给出最终答案
   - 需要读写沙箱文件 → 成功落盘且越权路径被拒
   - 纯对话 → 直接返回答案不触发工具
4. 流式输出稳定，无重复/丢字；工具参数聚合正确。
5. 会话记忆：同一 `sessionId` 连续提问，模型能利用历史上下文。
6. MCP：至少一个真实 MCP 服务器的工具可被发现并调用成功。
7. 文档齐备：README（快速开始 + 支持的服务商配置）、ARCHITECTURE（分层与扩展点）、USAGE（配置项 + CLI 用法 + 工具清单）。
8. 所有 API Key 仅来自环境变量，仓库中无任何密钥。

---

## 16. 执行顺序清单

> 状态说明与实现差异详见 [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md)。

- [x] M0 脚手架
- [x] M1 Abstractions 契约层
- [x] M2 OpenAI 适配器（非流式）
- [x] M3 OpenAI 流式（SSE）
- [x] M4 Core 引擎（循环/终止/执行器/重试/提示词）
- [x] M5 双模式推理策略
- [x] M6 工具层与内置工具
- [x] M7 会话记忆与可观测（接线修复见 [REMEDIATION_PLAN.md](REMEDIATION_PLAN.md) 批次 A）
- [x] M8 CLI 与配置装配（接线修复见 [REMEDIATION_PLAN.md](REMEDIATION_PLAN.md) 批次 A）
- [x] M9 MCP 集成（含三项缺陷修复，见 [REMEDIATION_PLAN.md](REMEDIATION_PLAN.md)）
- [x] M10 测试补齐（543 个单元测试 + 8 个集成测试，覆盖率全部达标）
- [x] M11 文档与最终联调

---

## 17. 待补充信息（不阻塞开发，联调阶段需要）

- 测试用 `BaseUrl` / `Model` / `ApiKey`（开发中用环境变量注入，Phase M10 联调时提供即可）。
- 是否存在需要特殊适配的厂商字段（如 `reasoning_content`、思维链回传）——已通过 `ExtraBody` 预留。
