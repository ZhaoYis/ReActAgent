# DI 作用域审计：服务注册的作用域是否合理

> 本文是对 2026-12 第 11 轮（请求级轨迹出口，issue #5）与第 12 轮（子代理轨迹转发，issue #6）
> 作用域改造之后的复查：把全仓服务注册重新过一遍，判断每个作用域选择是否成立。
>
> 复查方法：① 全量盘点注册点；② 用 `ValidateOnBuild` + `ValidateScopes` 做组合级校验；
> ③ 逐个核查带可变状态的单例是否有同步手段；④ 用临时探针验证可疑的覆盖行为。
> 探针已删除，结论以文中给出的复现方式为准。

---

## 1. 结论摘要

| 档位 | 数量 | 说明 |
|---|---|---|
| 作用域合理 | 全部单例与请求作用域服务 | 无捕获依赖；带可变状态的单例都有同步手段 |
| 真实缺陷 | 2 项（均已修复） | 宿主自定义注册被静默丢弃；单例协作者的事件绕过请求级出口 |
| 语义瑕疵 | 1 项（已修复） | `ISubAgentRegistry` 已是请求作用域，但 `Resolve` 每次仍新建实例 |
| 需在文档说明 | 3 项（已补文档） | 同一端口在不同宿主下作用域不同；CLI 的长生命周期作用域；进程级状态 |

修复记录见 §7。

**核心结论：不存在"单例捕获作用域对象"这一类错误。** 全量宿主组合在
`ValidateOnBuild = true` 且 `ValidateScopes = true` 下通过校验（复现方式见 §5.1）。
第 11、12 轮把委派链整体改为请求作用域是正确的，方向无需回退。

真正的问题出在**注册覆盖语义**与**事件归属**两处，与作用域本身无关。

---

## 2. 全量注册清单与判定

### 2.1 请求作用域（Scoped）

| 服务 | 注册处 | 判定 | 依据 |
|---|---|---|---|
| `IRequestTraceSink` → `RequestScopeTraceSink` | `Core/Extensions/ServiceCollectionExtensions.cs:66` | ✅ 合理 | 请求级出口的挂载槽必须每请求独立；不得登记为 `ITraceSinkContributor`（与自身依赖成环） |
| `IAgent` → `ReActAgent` | `Core/Extensions/ServiceCollectionExtensions.cs:111` | ✅ 合理 | 绑定本次请求的轨迹出口 |
| `IToolExecutor` → `ToolExecutor` | `Core/Extensions/ServiceCollectionExtensions.cs:102` | ✅ 合理 | 持有 `IToolRegistry`（组合注册表含请求作用域的子代理工具） |
| `ISubAgentRegistry` → `SubAgentRegistry` | `Core/Extensions/ServiceCollectionExtensions.cs:138` | ✅ 合理 | 注册项工厂在委派时解析请求作用域的子代理工厂 |
| `IToolRegistry` → `CompositeToolRegistry` | `Hosting.Shared/Extensions/ToolExtensions.cs:42` | ✅ 合理 | 来源里含请求作用域的子代理工具注册表 |
| `SubAgentFactory` | `Hosting.Shared/Extensions/SubAgentExtensions.cs:35` | ✅ 合理 | 要绑定本次请求的轨迹出口 |
| `SubAgentTool` / `HandoffTool` / `SubAgentToolRegistry` | `Tools/Extensions/SubAgentServiceCollectionExtensions.cs:30-32` | ✅ 合理 | 持有请求作用域的子代理注册表 |
| `ISubToolRegistry` → `SubAgentToolRegistry` | `Tools/Extensions/SubAgentServiceCollectionExtensions.cs:36` | ✅ 合理 | 同上 |

### 2.2 单例（Singleton）

| 服务 | 注册处 | 判定 | 依据 |
|---|---|---|---|
| `ITraceSink` → `CompositeTraceSink` | `Hosting.Shared/Extensions/TraceExtensions.cs:42` | ⚠️ 见 F1 | 组合层本身合理，但**替换方式**会吞掉宿主注册 |
| `ITraceSink` → `NullTraceSink`（默认） | `Core/Extensions/ServiceCollectionExtensions.cs:62` | ✅ 合理 | 占位实现 |
| `JsonlTraceSink` / `OtlpTraceSink` / `ConsoleRenderer` | `TraceExtensions.cs:33`、`OtlpServiceCollectionExtensions.cs:35`、`Cli/Program.cs:46` | ✅ 合理 | 各自持锁写入，无请求语义 |
| `IChatModel` / `IModelProvider` / `IEmbeddingModel` | `OpenAI/Extensions/ServiceCollectionExtensions.cs:39,43,83` | ⚠️ 见 F1 | `HttpClient` 复用要求单例；但注册方式会吞掉宿主注册 |
| `IToolRegistry` → `ToolRegistry`（仅 Tools 宿主） | `Tools/Extensions/ServiceCollectionExtensions.cs:57` | ✅ 合理 | 只在未装组合层时生效 |
| `ITool` × 10 | `Tools/Extensions/ServiceCollectionExtensions.cs:37-46` | ✅ 合理 | 工具无请求语义；`HttpTool`/`WebSearchTool` 用静态共享 `HttpClient` |
| `ISubToolRegistry` → `ToolRegistry` / `SkillToolRegistry` / `McpToolRegistry` | `Tools:55,99`、`McpExtensions.cs:55` | ✅ 合理 | 多个来源，用 `Add` 而非 `TryAdd` 是对的 |
| `IPromptBuilder` → `ReActPromptBuilder` | `Core/Extensions/ServiceCollectionExtensions.cs:91` | ✅ 合理 | 无状态 |
| `IPromptBuilder` → `SkillAwarePromptBuilder` | `Hosting.Shared/Extensions/PromptExtensions.cs:27` | ⚠️ 见 F1 | 替换方式同上 |
| `IRetryPolicy` → `ExponentialBackoffRetryPolicy` | `Core/Extensions/ServiceCollectionExtensions.cs:92` | ⚠️ 见 F2 | 无状态，但**持有全局轨迹出口**，重试事件绕过请求级出口 |
| `ITerminationStrategy` / `IReasoningStrategy` / `IReasoningStrategyFactory` | `Core:93,96-98` | ✅ 合理 | 无状态；策略由工厂按请求挑选 |
| `IToolCallGuard` | `Core:99` | ✅ 合理 | 依赖全是单例 |
| `IToolGrantStore` → `SessionMetadataGrantStore` | `Core:85` | ✅ 合理 | 授权本就跨请求生效（同一会话） |
| `ISessionStore` / `ISessionStoreFactory` / `InMemorySessionStore` / `FileSystemSessionStore` | `Core:156-173` | ✅ 合理（⚠️ F2 部分） | 会话跨请求存活是设计意图；但工厂造出的 `SummarizingSessionStore` 持全局出口 |
| `ISoulProvider` → `SoulProvider` | `Core:70` | ✅ 合理 | 构造期快照，不可变 |
| `IAgentHooks` / `IConfirmationProvider` / `ICostEstimator` / `IJobRegistry` | `Core:73,76,79,82` | ✅ 合理 | 无状态或进程级语义；`InMemoryJobRegistry` 有过期清理 |
| `IInputGuardrail` / `IOutputGuardrail` | `Core:106-107` | ✅ 合理 | 只读配置 |
| `ISkillProvider` / `FileSystemSkillProvider` / `LoadSkillTool` / `SkillToolRegistry` | `Tools:83-99` | ✅ 合理 | 构造期快照，不可变 |
| `McpToolRegistry` | `McpExtensions.cs:52` | ✅ 合理 | 长连接，进程级存活是设计意图 |
| `IOptions<T>` 全部 | 各处 `AddOptions<T>()` | ✅ 合理 | Options 框架本身即单例 |

### 2.3 无注册（MVC 框架管理）

| 类型 | 说明 |
|---|---|
| `ChatController` / `HealthController` | 由 MVC 按请求激活（Transient）；构造函数注入的 `IAgent`、`IRequestTraceSink` 都是请求作用域，由请求作用域提供 |

---

## 3. 发现清单

### F1（P0）：`Replace` 会静默丢弃宿主自定义的注册

**现象.** 宿主先于共用装配注册自己的实现，`Hosting.Shared` 的 `Replace` 会把**宿主那一份**删掉。

**根因.** `ServiceCollectionDescriptorExtensions.Replace` 的语义是"删掉第一个匹配 `ServiceType` 的描述符，再把新描述符追加到末尾"。
共用装配里被替换的这几个端口，在 Core 层用的是 `TryAddSingleton`——宿主先注册时 Core 就不再登记，
于是集合里**唯一**匹配该端口的描述符就是宿主自己那一份，`Replace` 删掉的正是它。

`HostServiceOptions` 的类型注释写着"本类型只承载配置覆盖，不承载已构造的服务实例：实例一律由宿主自己注册进容器"，
但这条约定对下面四个端口并不成立。

**受影响的端口.**

| 端口 | 替换处 | 宿主注册的效果 |
|---|---|---|
| `IChatModel` | `Hosting.Shared/Extensions/OpenAiExtensions.cs:43` | ❌ 宿主的模型被删，最终拿到 `OpenAiChatModel` |
| `ITraceSink` | `Hosting.Shared/Extensions/TraceExtensions.cs:42` | ❌ 宿主的轨迹出口被删，最终拿到 `CompositeTraceSink` |
| `IPromptBuilder` | `Hosting.Shared/Extensions/PromptExtensions.cs:27` | ❌ 宿主的提示词构建器被删，最终拿到 `SkillAwarePromptBuilder` |
| `IToolRegistry` | `Hosting.Shared/Extensions/ToolExtensions.cs:42` | ❌ 宿主的工具集合被删，最终拿到 `CompositeToolRegistry` |

**影响.** 宿主换模型、换轨迹出口、换提示词、换工具集合——全部不报错，只是**静默不生效**。
`IChatModel` 最严重：接入本地模型或第三方网关的宿主会发现自己拿到的仍是 OpenAI 客户端。

**复现.**

```csharp
var services = new ServiceCollection();
services.AddLogging();
services.AddSingleton<IChatModel>(new MyModel());     // 宿主自己的模型
services.AddReActHostServices(configuration, options);

using var provider = services.BuildServiceProvider();
// provider.GetRequiredService<IChatModel>() 是 OpenAiChatModel，不是 MyModel
```

**建议.** 把"覆盖"从"删掉别人"改成"自己后注册、后者胜出"：
`Replace` 换成 `services.AddSingleton<IPromptBuilder, SkillAwarePromptBuilder>()` 之类，
让宿主在共用装配**之后**注册时自然胜出；或让共用装配只替换**自己登记过的那一个**描述符
（例如先记下 `ServiceDescriptor` 实例，再按引用替换），而不是按服务类型删第一个。

> 附带影响：OpenAI 层的 `IModelProvider`、`IEmbeddingModel` 用的是 `AddSingleton` 而非 `TryAddSingleton`，
> 宿主先注册时容器里会有两份，`GetRequiredService` 取最后一份——宿主的注册同样不生效，
> 只是不会从集合里被删掉。四个端口的"宿主可覆盖"契约应一并统一。

---

### F2（P0）：单例协作者发出的事件绕过请求级出口

**现象.** 请求级轨迹出口（`RequestScopeTraceSink`）是 Agent 构造时绑定的，
只有经由 `AgentBase.EmitEvent` 发出的事件才会进入本次请求的 SSE。
由**单例协作者**发出的事件仍然只写全局轨迹出口，SSE 收不到。

**具体有两处.**

| 事件 | 发射方 | 持有的出口 | 后果 |
|---|---|---|---|
| `ModelRetry` | `ExponentialBackoffRetryPolicy`（单例，`Core:92`） | 全局 `ITraceSink`（构造注入） | 客户端看不到"模型正在重试" |
| `SessionSummary` | `SummarizingSessionStore`（经 `SessionStoreFactory` 造出，单例） | 全局 `ITraceSink`（工厂内 `GetService<ITraceSink>()`） | 客户端看不到会话摘要事件 |

**为什么是问题.** 第 11 轮把"Agent → SSE"的接线修好后，`/chat/stream` 的事件流是完整的；
但这两类事件从别处冒出来，走的是另一条路。HTTP 客户端因此无法区分
"模型慢"和"模型被限流正在退避"——而这正是 `ConsoleRenderer` 特意渲染 `ModelRetry` 的理由。
轨迹在两个出口之间被切成两半，"轨迹即真相"不成立。

**建议.** 二选一：

- 让默认实现改为请求作用域并注入请求级出口：`IRetryPolicy` 与 `ISessionStore` 的默认实现改 `Scoped`，
  构造注入 `IRequestTraceSink?`；或
- 把事件发射上移到 Agent 层：端口只返回"重试了/摘要了"的结果，由 Agent 用自己的 `Trace` 发事件。
  端口契约不变，但默认实现与 Agent 都要改。

> 注意 `ISessionStore` 改请求作用域的影响面更大：会话本就跨请求存活，
> 改成请求作用域会破坏会话续接。**推荐走第二条路**——把 `SessionSummary` 的发射上移到 Agent。

---

### F3（P1）：`ISubAgentRegistry` 已是请求作用域，但 `Resolve` 每次仍新建实例

**现象.** `Core/Execution/SubAgentRegistry.cs` 的 `Resolve` 每次调用都执行 `factory()`，
而方法的 XML 文档写的是"首次解析时才创建"。实现与文档不一致。

第 12 轮把注册表改为请求作用域之后，"每请求一个子代理实例"本可以顺理成章地成立，
但注册表没有缓存，每次委派都重建一个 `ReActAgent`（连带选项克隆、工具组合注册表、工具执行器）。

**影响.** 一次请求里委派同一子代理两次，会得到两个互不相干的实例——
各自的会话状态、选项克隆、工具执行器都不同。对当前实现无功能缺陷，但与"请求作用域"的语义预期不符，
且每次委派都有一次完整的对象图重建。

**建议.** 注册表按名字缓存已创建的实例（`ConcurrentDictionary<string, IAgent>`），
使"请求作用域 ⇒ 每请求一个子代理实例"真正成立；同时修正文档注释。

---

### F4（需说明）：同一端口在不同宿主下作用域不同

| 宿主 | `IToolRegistry` |
|---|---|
| 仅装 `ReActAgent.Tools`（如 Eval） | 单例 `ToolRegistry` |
| 装 `ReActAgent.Hosting.Shared`（Cli、Hosting） | 请求作用域 `CompositeToolRegistry` |

`IToolExecutor` 在两种宿主下都是请求作用域，依赖单例注册表是合法的。
但代码里出现"注册表是单例"与"注册表是请求作用域"两种假设时，
判断"是否捕获"必须先确认走的是哪条装配路径。

**建议.** 在 `docs/ARCHITECTURE.md` 的端口表里标注这两个口径，
或统一为请求作用域（Tools-only 路径下改为 `TryAddScoped` 亦可，代价是每次请求重建工具清单）。

---

### F5（需说明）：CLI 用一个贯穿进程的长生命周期作用域

`Cli/Program.cs` 在 `BuildServiceProvider()` 之后立即 `CreateScope()`，整个交互会话共用这一个作用域。
因此 `IAgent`、`IToolExecutor`、`CompositeToolRegistry`、`SubAgentFactory`、`ISubAgentRegistry`
在 CLI 进程存活期内只有一份。

单用户串行的 CLI 场景下没有正确性问题，但要注意两点：

- 交互式多轮之间**复用同一个 Agent 实例**，其内部状态（如 `ConsoleRenderer` 的活动流）跨轮残留；
  `ConsoleRenderer.Reset()` 就是为此存在的。
- CLI 的 `BuildServiceProvider()` 未开 `ValidateScopes`（默认 `false`），
  根解析作用域服务不报错但会形成捕获——当前 CLI 的解析点已全部改到作用域内，这一点是干净的。

---

### F6（需说明）：进程级单例持有跨请求状态

| 服务 | 状态 | 边界 |
|---|---|---|
| `ISessionStore`（内存实现） | 全部会话的消息 | 有 `MaxSessions` 上限、会话过期与消息条数裁剪 ✅ |
| `ISessionStore`（文件实现） | 磁盘上的会话文件 | 文件锁 + 临时文件原子替换 ✅ |
| `IJobRegistry` | 后台任务登记项 | 有 `EvictExpired()` 过期清理 ✅ |
| 工具授权记录 | 会话内的工具授权 | 随会话过期 ✅（授权记录本身是请求作用域对象，落在会话元数据里） |

这四处都是"进程存活期 = 数据存活期"的语义，符合设计意图，且都有边界控制。
需要说明的是：**进程重启即丢**，与 `SessionOptions.Storage` 的取值相关，文档已述。

---

## 4. 已核查为合理、无需改动的项

**捕获依赖.** 全量宿主组合在 `ValidateOnBuild = true` + `ValidateScopes = true` 下通过校验，
不存在"单例依赖作用域对象"。第 11、12 轮的改造方向正确。

**带可变状态的单例的同步手段.**

| 单例 | 同步方式 |
|---|---|
| `JsonlTraceSink` | `lock` + 临时文件原子替换；序号用 `Interlocked.Increment` |
| `ConsoleRenderer` | 全部状态在 `lock (_gate)` 内；提供 `Reset()` 供跨任务复用 |
| `InMemorySessionStore` | `ConcurrentDictionary` + 锁条带；`MaxSessions`、过期、消息裁剪 |
| `FileSystemSessionStore` | 跨进程文件锁 + 临时文件 + `File.Move(overwrite)` 原子替换 |
| `InMemoryJobRegistry` | `lock` + `EvictExpired()` |
| `ToolRegistry` | `lock` + 定义缓存失效 |
| `SoulProvider` / `FileSystemSkillProvider` | 构造期快照，之后不可变 |
| `ExponentialBackoffRetryPolicy` | 无可变状态；抖动用 `Random.Shared`（线程安全） |
| `HttpTool` / `WebSearchTool` | 静态共享 `HttpClient` |
| `RequestScopeTraceSink` | 挂载槽用 `Interlocked.Exchange`；各目标独立 `try/catch` |

**端口与模型的单例化.** `IChatModel` / `IModelProvider` / `IEmbeddingModel` 持 `HttpClient`，
必须单例才能复用连接；`IHttpClientFactory` 的命名客户端本身也提供池化。

---

## 5. 验证方式

### 5.1 组合级作用域校验（无捕获依赖）

```csharp
var services = new ServiceCollection();
services.AddLogging();
services.AddReActHostServices(configuration, options);

using var provider = services.BuildServiceProvider(new ServiceProviderOptions
{
    ValidateScopes = true,
    ValidateOnBuild = true,
});
```

已固化为回归测试：`tests/ReActAgent.Tests/Hosting.Shared/HostExtensionsTests.cs`
的 `装配服务_开启作用域校验_委派链在请求作用域内解析`。

### 5.2 覆盖语义探针（F1 的复现）

```csharp
var services = new ServiceCollection();
services.AddLogging();
services.AddSingleton<IPromptBuilder>(new MyPromptBuilder());
services.AddSingleton<ITraceSink>(new MyTraceSink());
services.AddSingleton<IChatModel>(new MyChatModel());

services.AddReActHostServices(configuration, options);

using var provider = services.BuildServiceProvider();
// 实测：prompt=SkillAwarePromptBuilder; trace=CompositeTraceSink; model=OpenAiChatModel
```

宿主注册的三份实现全部被丢弃，且**没有任何报错或日志**。

### 5.3 事件归属探针（F2 的复现）

比较"发射方持有的出口"与"请求作用域的出口"是不是同一个实例：

```csharp
using var scope = provider.CreateScope();
var policy = scope.ServiceProvider.GetRequiredService<IRetryPolicy>();
var held = policy.GetType()
    .GetField("_trace", BindingFlags.NonPublic | BindingFlags.Instance)!
    .GetValue(policy);

var global  = provider.GetRequiredService<ITraceSink>();
var request = scope.ServiceProvider.GetRequiredService<IRequestTraceSink>();
// 实测：held=CompositeTraceSink; sameAsGlobal=True; sameAsRequest=False
```

发射方拿的是全局出口，不是请求级出口——它发出的事件自然进不了本次 SSE。
另一条佐证：在 `POST /chat/stream` 的响应里检索 `event: model.retry` 与
`event: session.summary`，两者都不会出现，但同样的事件在 JSONL 轨迹文件里存在——
这正是"事件走了另一条路"的直接证据。

---

## 6. 建议的处理顺序

| 序号 | 事项 | 涉及 |
|---|---|---|
| 1 | F1：统一"宿主可覆盖"的注册语义，四个端口一并处理 | `Hosting.Shared` 四个扩展方法 + `OpenAI` 两个注册点 |
| 2 | F2：把 `SessionSummary` / `ModelRetry` 的发射上移到 Agent 层 | `SummarizingSessionStore`、`ExponentialBackoffRetryPolicy`、`AgentBase` |
| 3 | F3：子代理实例按作用域缓存，修正文档 | `SubAgentRegistry` |
| 4 | F4/F5/F6：补文档说明 | `docs/ARCHITECTURE.md`、`docs/USAGE.md` |

1 与 2 属公开行为变更（宿主覆盖语义、轨迹事件归属），按仓库规范应各自独立提交，
且接口签名变更与实现变更分开提交。

---

## 7. 修复状态

| 编号 | 状态 | 提交 | 说明 |
|---|---|---|---|
| F1 | 已修 | `0adc793`、`8c354ca` | 四个端口改为"先注册者胜出" |
| F2 | 已修 | `5428bdb`、`177496b` | 重试与摘要事件改写请求级出口 |
| F3 | 已修 | `3b159fe` | 子代理实例按注册表缓存 |
| F4 | 已补文档 | `docs/ARCHITECTURE.md`、`docs/USAGE.md` | 端口作用域的口径差异 |
| F5 | 已补文档 | 同上 | CLI 的长生命周期作用域 |
| F6 | 已补文档 | 同上 | 进程级状态的边界 |

### 7.1 F1 的修法：端口语义统一为"先注册者胜出"

`ServiceCollectionDescriptorExtensions.Replace` 删掉的是**第一个**匹配 `ServiceType` 的描述符。
引擎与协议层用 `TryAdd` 登记默认实现，宿主先注册时那份默认实现根本不会进容器——
于是 `Replace` 唯一能删掉的就是宿主自己注册的那份。

改法：四个端口一律 `TryAdd`，并调整登记顺序。

| 端口 | 引擎/协议层默认 | 装配层增强实现 | 宿主先注册时 |
|---|---|---|---|
| `IChatModel` | — | `FallbackChatModel`（含协议客户端） | 宿主实现胜出 |
| `ITraceSink` | `NullTraceSink` | `CompositeTraceSink` | 宿主实现胜出 |
| `IPromptBuilder` | `ReActPromptBuilder` | `SkillAwarePromptBuilder` | 宿主实现胜出 |
| `IToolRegistry` | `ToolRegistry`（Tools-only） | `CompositeToolRegistry` | 宿主实现胜出 |

装配层的实现先于引擎层登记，因此宿主未注册时增强实现落位、宿主注册时宿主实现胜出——
每个端口最终只剩一个描述符，也不再有"最后一个描述符胜出"的隐式规则。
`IModelProvider` / `IEmbeddingModel` 同样由 `AddSingleton` 改为 `TryAddSingleton`。

回归测试：`HostExtensionsTests.装配端口_宿主自行注册实现时以宿主实现为准`。

### 7.2 F2 的修法：事件写入请求级出口

重试与会话摘要原先由单例协作者写入全局轨迹。改法不是把事件上移到 Agent 层
（会话存储的压缩事实拿不到），而是让这两个协作者绑定本次请求的出口：

| 协作者 | 原作用域 | 现作用域 | 事件写入 |
|---|---|---|---|
| `IRetryPolicy` | 单例 | 请求作用域 | 请求级出口（转发到全局） |
| `ISessionStoreFactory` / `ISessionStore` | 单例 | 请求作用域 | 请求级出口（转发到全局） |
| `IToolGrantStore` | 单例 | 请求作用域 | 依赖会话存储，随之调整 |
| `IToolCallGuard` | 单例 | 请求作用域 | 依赖授权记录，随之调整 |

请求级出口自身会转发到全局出口，因此全局轨迹既不漏记也不重复记录。
会话存储的**底层实现仍是单例**：会话内容跨请求保留，作用域内只多一层摘要装饰器。

回归测试：`RequestScopedTraceEventsTests` 的
`重试事实_写入请求级出口_挂载的目标能收到事件` 与
`会话摘要_写入请求级出口_挂载的目标能收到事件`。
