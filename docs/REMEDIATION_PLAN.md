# 遗留问题修复计划（Remediation Plan）

> 对应 `docs/DEVELOPMENT_PLAN-STATUS.md` 的复核结论：里程碑虽全部勾选，但存在
> **代码已写却未接线**、**覆盖率未达标**、**含真实密钥**三类未完成项。
> 本文档给出逐项修复方案，作为后续提交的执行基线。
>
> **状态**：✅ 已全部执行完毕
> **基线 commit**：`b106504`　**完成 commit**：`e7a724e`（C1 起）
> **结论摘要**：4 项接线失效全部修复，测试从 107 增至 215 个，覆盖率全部达标并加门禁；
> 复核过程中额外发现并修复了 3 个 MCP 真实缺陷（握手死锁、Accept 头误用、客户端泄漏）
> 与 1 个集成用例的期望值错误。逐条结论见 [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md) 第 5 节。

---

## 0. 总体安排

### 0.1 批次划分（一个批次 = 一组可独立回滚的提交）

| 批次 | 主题 | 包含项 | 风险 | 预估 |
|---|---|---|---|---|
| **A** | P0 功能接线 | A1 会话记忆、A2 JSONL 轨迹、A3 HTTP 写方法、A4 超时语义 | 中（改动 DI 装配与工具行为） | 1.5d |
| **B** | P1 测试补齐 | B1 MCP 测试、B2 领域模型测试、B3 零覆盖类补测、B4 覆盖率门禁 | 低（纯新增测试） | 2d |
| **C** | P2 安全与文档 | C1 密钥治理、C2 文档对齐、C3 验收清单 | 低 | 0.5d |

### 0.2 执行原则（沿用 AGENTS.md）

- 一次提交只做一件事；**接口签名变更与实现变更分开提交**（A4 涉及新增异常类型，必须拆 3 个提交）。
- 每个缺陷修复必须先写失败测试，再改实现（回归测试）。
- 每批次结束须满足：`dotnet build` 零警告、`dotnet test` 全绿、`dotnet format --verify-no-changes` 通过。
- 覆盖率门禁在 **B4 完成后**才具备强制力；A/B 批次期间以"不下降"为准。

### 0.3 需要确认的决策点

| # | 决策点 | 建议方案 | 影响 |
|---|---|---|---|
| D1 | HTTP 工具是否放开 POST/PUT/DELETE | **不放开默认行为**，改为白名单配置 `Tools.AllowedMethods`，默认 `["GET","HEAD"]` | 保持 AGENTS.md §8 "网络访问需显式开启"的取向 |
| D2 | 任务超时的异常类型 | 新增 `AgentTimeoutException : ReActException`，与用户 Ctrl+C 的 `OperationCanceledException` 区分 | 需在 Abstractions 新增类型，按规范拆分提交 |
| D3 | 会话容量配置位置 | 新增 `Session` 配置段（`MaxSessions`/`MaxMessagesPerSession`/`TimeToLive`），与计划 §9 对齐 | 配置项新增，文档同步 |
| D4 | 密钥治理方式 | `appsettings.json` 恢复为空值 + 真实配置放 `appsettings.Development.json`（gitignored） | 现有本地配置需迁移 |

> 四项决策均按建议方案执行。执行中额外发现两项计划未覆盖的问题，已一并处理：
> Core 的 DI 装配在未注册日志时会抛异常（已改为日志可选），
> 以及 MCP 客户端的握手死锁、Accept 头误用与客户端泄漏三个缺陷。

---

## 1. 批次 A：P0 功能接线

### A1. 会话记忆在 CLI 中失效

**现状**

`src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs:104` 通过
`provider.GetService<ISessionStore>()` 取会话存储，但**全仓库没有任何地方注册 `ISessionStore`**：

```
$ grep -rn "ISessionStore\|InMemorySessionStore" src
# 仅命中 Abstractions（接口）与 Core/Sessions（实现），无任何 AddSingleton/Register
```

因此 `ReActAgent._sessions` 恒为 `null`，`Agent.EnableSessionMemory=true`、`--session` 参数、
`/session` 交互指令全部无效，与 README:24、USAGE.md:77、计划 §7 的承诺不符。

**目标**：`ISessionStore` 在 DI 中可用且容量可配置；会话记忆在 CLI 真实生效。

**改动清单**

| # | 文件 | 改动 |
|---|---|---|
| A1.1 | `src/ReActAgent.Core/Sessions/SessionOptions.cs` | **新增**。`public sealed class SessionOptions`：`SectionName = "Session"`、`MaxSessions = 1000`、`MaxMessagesPerSession = 500`、`TimeToLive = 24h`。带完整 XML Doc（CS1591 强制） |
| A1.2 | `src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs` | 在 `AddReActAgent` 中新增 `services.TryAddSingleton<ISessionStore>(...)`，按 `SessionOptions` 构造 `InMemorySessionStore(maxSessions, maxMessagesPerSession, timeToLive)`。用 `TryAdd` 保证宿主可覆盖 |
| A1.3 | `src/ReActAgent.Cli/Program.cs` | `BuildServices` 中增加 `services.AddOptions<SessionOptions>().Configure(o => configuration.GetSection(SessionOptions.SectionName).Bind(o));`（置于 `AddReActAgent` 之前） |
| A1.4 | `src/ReActAgent.Cli/appsettings.json` | 新增 `"Session": { "MaxSessions": 1000, "MaxMessagesPerSession": 500, "TimeToLive": "1.00:00:00" }` |
| A1.5 | `docs/USAGE.md` | 补 `Session` 段配置表；说明 `EnableSessionMemory=false` 时不记录历史 |

**测试用例**（`tests/ReActAgent.Tests/Core/SessionTests.cs` 扩展 + 新增）

| 用例 | 断言 |
|---|---|
| `AddReActAgent_未显式注册会话存储_默认解析出InMemorySessionStore` | `provider.GetService<ISessionStore>()` 非空且类型正确 |
| `AddReActAgent_宿主注册了自定义会话存储_使用宿主的实现` | `TryAdd` 语义验证 |
| `ResumeAsync_同一会话连续两次提问_第二次携带历史消息` | `ScriptedChatModel` 收到的第 2 轮请求中包含上一轮 assistant/user 消息 |
| `EnableSessionMemory为false_不写入会话存储` | store 中会话消息数不增长 |
| `SessionOptions_从配置节绑定_容量与过期时间正确` | 绑定值正确 |

**验收**：CLI 以 `--session demo` 连续两次提问，第二次模型能引用第一次的内容。

**提交**：`fix(core): 注册会话存储使会话记忆在宿主中真正生效`

---

### A2. `JsonlTraceSink` 未接入 CLI

**现状**

计划 §9 定义了 `Tracing.JsonlPath`，`JsonlTraceSink`（`src/ReActAgent.Core/Observability/JsonlTraceSink.cs`）
实现完整，但 `grep -rn "JsonlTraceSink" src` 仅命中自身文件——**从未被实例化**，覆盖率 0%。
`appsettings.json` 的 `Tracing` 段只有 `"Console": true`。

**目标**：配置 `Tracing.JsonlPath` 后，轨迹同时输出到控制台与 JSONL 文件。

**改动清单**

| # | 文件 | 改动 |
|---|---|---|
| A2.1 | `src/ReActAgent.Core/Observability/CompositeTraceSink.cs` | **新增**。把多个 `ITraceSink` 汇聚为一个：`OnStep`/`OnContentDelta` 依次广播；单个 sink 抛异常不影响其它 sink（记录并继续） |
| A2.2 | `src/ReActAgent.Cli/TracingOptions.cs` | **新增**。`SectionName = "Tracing"`、`Console = true`、`JsonlPath`（`string?`，空表示关闭） |
| A2.3 | `src/ReActAgent.Cli/Program.cs` | `BuildServices` 中按配置组装 sink 列表：`ConsoleRenderer`（受 `Tracing.Console` 控制）+ `JsonlTraceSink`（受 `JsonlPath` 控制），再以 `CompositeTraceSink` 注册为 `ITraceSink`。**`JsonlTraceSink` 必须用工厂委托注册**（`AddSingleton(sp => new JsonlTraceSink(path))`），使容器跟踪并在 `Dispose` 时释放文件句柄 |
| A2.4 | `src/ReActAgent.Cli/appsettings.json` | `Tracing` 段补 `"JsonlPath": ""` |
| A2.5 | `docs/USAGE.md` | 补 `Tracing` 段配置说明与 JSONL 字段含义 |

**测试用例**

| 文件 | 用例 | 断言 |
|---|---|---|
| `tests/ReActAgent.Tests/Core/CompositeTraceSinkTests.cs`（新增） | `OnStep_广播给全部sink_每个sink都收到` | 两个 sink 各收到 1 条 |
| | `OnStep_某个sink抛异常_其余sink仍收到` | 异常被隔离 |
| | `OnContentDelta_空字符串_不广播` | 无广播 |
| `tests/ReActAgent.Tests/Core/JsonlTraceSinkTests.cs`（新增） | `OnStep_写入文件_每行一个JSON对象` | 行数与可解析性 |
| | `OnContentDelta_写入增量_字段名为delta` | 字段校验 |
| | `Dispose之后再写入_不抛异常且不追加` | 幂等释放 |
| `tests/ReActAgent.Tests/Core/MemoryTraceSinkTests.cs`（新增） | `Clear_清空已记录内容` | `Steps`/`Content` 归零 |

**验收**：`dotnet run --project src/ReActAgent.Cli -- --input "你好" --session t1` 后，配置 `Tracing.JsonlPath=./trace.jsonl` 可生成合法 JSONL 文件。

**提交**：`feat(core): 新增 CompositeTraceSink 并接入 JSONL 轨迹输出`

---

### A3. HTTP 工具写方法被硬拒绝，`Body` 参数从未使用

**现状**

`src/ReActAgent.Tools/BuiltIn/HttpTool.cs`：

- 暴露了 `Method` / `Body` / `HeadersJson` 三个参数（计划 §8 规格），
- 但 `ExecuteAsync` 中 `ReadOnlyMethods` 白名单硬编码为 `GET`/`HEAD`，其余方法一律抛异常；
- `parameters.Body` 在整个文件中**零引用**——即使放开方法也不会发送请求体；
- `HttpTool` 内部使用 `private static readonly HttpClient SharedClient`，**无法注入**，导致无法用 `StubHttpMessageHandler` 对成功路径做单测。

**目标**：方法白名单可配置；允许的方法下 `Body`/`Headers` 真正生效；工具可注入 `HttpClient` 以便测试。

**改动清单**

| # | 文件 | 改动 |
|---|---|---|
| A3.1 | `src/ReActAgent.Tools/Options/ToolOptions.cs` | 新增 `public IList<string> AllowedMethods { get; } = ["GET", "HEAD"];`（默认保持只读语义，见 D1） |
| A3.2 | `src/ReActAgent.Tools/BuiltIn/HttpTool.cs` | ① 移除硬编码 `ReadOnlyMethods`，改读 `_options.AllowedMethods`；② 允许的方法下把 `parameters.Body` 写入请求体（`StringContent`，`text/plain`）；③ `HeadersJson` 解析结果应用到请求头；④ 构造函数增加接收 `HttpClient` 的重载（默认仍用共享实例）；⑤ 同步更新 `Description` 与参数 `Description`（说明"当前允许的方法：…"） |
| A3.3 | `src/ReActAgent.Tools/BuiltIn/HttpTool.cs` | 若共享 `HttpClient` 改为实例字段，需实现 `IDisposable` 或改用 `IHttpClientFactory`（**建议**：复用 `Microsoft.Extensions.Http`，Tools 项目需新增该包引用——注意 Tools 当前只依赖 Abstractions，引入 `Microsoft.Extensions.Http` 需评估；**备选**：保留构造函数注入 `HttpClient` 的重载，默认值仍为静态共享实例，不引入新依赖） |
| A3.4 | `docs/USAGE.md` | 补 `Tools.AllowedMethods` 说明与安全提示 |

> **依赖取舍**：优先走 A3.3 的"备选"方案（构造函数注入 + 默认静态共享实例），避免 Tools 项目新增依赖，保持 AGENTS.md §3 的最小依赖原则。

**测试用例**（`tests/ReActAgent.Tests/Tools/HttpToolTests.cs` 扩展）

| 用例 | 断言 |
|---|---|
| `ExecuteAsync_默认配置使用POST_被拒绝` | 抛 `ToolExecutionException`，消息含"不允许的方法" |
| `ExecuteAsync_白名单含POST_请求体被发送` | `StubHttpMessageHandler.RequestBodies[0]` 等于请求体文本 |
| `ExecuteAsync_白名单含POST_自定义请求头被发送` | 请求头出现在 `Requests[0].Headers` |
| `ExecuteAsync_响应体超长_被截断并标注原始长度` | 结果含截断标记 |
| `ExecuteAsync_请求超时_抛出ToolExecutionException` | 超时异常 |
| `ExecuteAsync_请求头不是JSON对象_被拒绝` | 异常消息含"JSON 对象" |

**验收**：配置 `Tools.AllowedMethods=["GET","HEAD","POST"]` 后，模型可发起带请求体的 POST 请求并拿到响应。

**提交**：`feat(tools): HTTP 工具方法白名单可配置并支持请求体与请求头`

---

### A4. 任务超时与用户中断无法区分，且 `TerminationReason.TimeBudget` 是死枚举

**现状**

- `src/ReActAgent.Core/AgentOptions.cs:112` 的 `TaskTimeout` 由 `ReActAgent.CreateTimeBudget`（`ReActAgent.cs:351`）用 CTS 实现——机制本身可用；
- 但超时触发后抛的是 `OperationCanceledException`，CLI 统一捕获后打印"已取消"，**用户无法分辨是超时还是自己按了 Ctrl+C**；
- `src/ReActAgent.Core/Termination/TerminationReason.cs:21` 的 `TimeBudget = 4` **永不产生**（无任何赋值点），是死枚举成员；
- 计划 §4.2 第 3 条 `TimeBudgetTerminationStrategy` 标注为"（可选）"，当前以 CTS 方案替代——**需在文档中明确该差异**，避免两套语义并存造成误解。

**目标**：超时与用户中断可区分；清除死枚举；文档记录实现差异。

**改动清单（按规范拆成 3 个提交）**

| 提交 | 文件 | 改动 |
|---|---|---|
| C-1 `feat(abstractions): 新增 AgentTimeoutException` | `src/ReActAgent.Abstractions/Exceptions/AgentTimeoutException.cs` | **新增**，`public sealed class AgentTimeoutException : ReActException`，携带 `Timeout` 属性的 `TimeSpan`；XML Doc 说明触发条件 |
| C-2 `feat(core): 任务超时时抛出专用异常并移除失效的TimeBudget枚举` | `src/ReActAgent.Core/ReActAgent.cs`、`src/ReActAgent.Core/Termination/TerminationReason.cs` | ① `CreateTimeBudget` 记录的 CTS 与用户 `ct` 区分：预算到期且用户未取消时，捕获 `OperationCanceledException` 并抛 `AgentTimeoutException`；② 删除 `TerminationReason.TimeBudget` 成员（枚举值变更属接口变更，单独提交）；③ 在 `ReActAgent` 的 XML Doc `<remarks>` 说明超时语义 |
| C-3 `fix(cli): 区分任务超时与用户中断的提示` | `src/ReActAgent.Cli/Program.cs` | 增加 `catch (AgentTimeoutException ex)` 分支，输出"任务超时（{ex.Timeout}）"；用户 Ctrl+C 仍输出"已取消" |

**测试用例**

| 文件 | 用例 | 断言 |
|---|---|---|
| `tests/ReActAgent.Tests/Core/ReActAgentTests.cs` | `RunAsync_任务预算耗尽_抛出AgentTimeoutException` | 异常类型与 `Timeout` 值 |
| | `RunAsync_用户取消_抛出OperationCanceledException` | 不被误判为超时 |
| `tests/ReActAgent.Tests/Core/TerminationTests.cs` | `TerminationReason_不含TimeBudget成员_枚举值连续` | 枚举定义校验（防止死值回流） |

**验收**：`Agent.TaskTimeout=00:00:02` 且模型慢响应时，CLI 提示"任务超时"而非"已取消"。

---

## 2. 批次 B：P1 测试补齐

### B1. MCP 项目零测试

**现状**：`tests/ReActAgent.Tests/` 下**无 `Mcp/` 目录**（虽然 csproj 已引用 `ReActAgent.Mcp`）。
`ReActAgent.Mcp` 共 1128 行语句，覆盖率 **0%**。Mcp 项目的 `AssemblyInfo.cs` 已配置
`InternalsVisibleTo("ReActAgent.Tests")`，内部 DTO 可直接测。

**目标**：MCP 客户端协议流程、双传输、工具注册表全部有单测。

**改动清单**

| # | 文件 | 改动 |
|---|---|---|
| B1.1 | `tests/ReActAgent.Tests/Mcp/FakeMcpTransport.cs` | **新增**。实现 `IMcpTransport`：① 预置响应队列 `EnqueueJson`；② `SendAsync` 回调 `Func<string,string?>`（收到方法名可动态应答）；③ 记录全部已发送消息；④ `ConnectAsync`/`DisposeAsync` 可控 |
| B1.2 | `tests/ReActAgent.Tests/Mcp/McpClientTests.cs` | **新增**（见下表） |
| B1.3 | `tests/ReActAgent.Tests/Mcp/McpToolRegistryTests.cs` | **新增** |
| B1.4 | `tests/ReActAgent.Tests/Mcp/HttpMcpTransportTests.cs` | **新增**，复用 `StubHttpMessageHandler` |
| B1.5 | `tests/ReActAgent.Tests/Mcp/StdioMcpTransportTests.cs` | **新增**，只覆盖不依赖具体 shell 的失败路径 |

**测试用例**

| 用例 | 断言 |
|---|---|
| `InitializeAsync_服务端正常响应_握手完成且已发送initialized通知` | 发送序列含 `initialize` 与 `notifications/initialized` |
| `InitializeAsync_服务端返回错误_抛出McpException` | 异常消息含错误码与描述 |
| `ListToolsAsync_返回两个工具_映射为描述符且保留Schema` | 数量与字段正确 |
| `ListToolsAsync_工具缺少name字段_被跳过` | 只返回合法项 |
| `ListToolsAsync_未初始化直接调用_抛出McpException` | 异常消息含"尚未初始化" |
| `CallToolAsync_返回文本内容数组_拼接为换行分隔文本` | 内容正确 |
| `CallToolAsync_服务端返回错误_抛出McpException` | 异常含方法名 |
| `CallToolAsync_参数不是合法JSON_传空对象给服务端` | 请求体 `arguments` 为 `{}` |
| `连接被关闭_挂起的请求以异常结束` | 不永久挂起 |
| `HandleMessage_收到无法解析的JSON_被忽略不抛出` | 无异常 |
| `McpToolRegistry_InitializeAsync_单个服务器失败_其余服务器工具仍可用` | 降级行为 |
| `McpToolRegistry_Definitions_工具名带服务器前缀` | `mcp__github__create_issue` 格式 |
| `McpToolRegistry_Resolve_工具不存在_抛出ToolNotFoundException` | 异常类型 |
| `HttpMcpTransport_SendAsync_请求体与方法正确` | HTTP 方法与 JSON-RPC 内容 |
| `HttpMcpTransport_ReceiveAsync_SSE响应_取首个事件的data` | 取值正确 |
| `StdioMcpTransport_ConnectAsync_命令不存在_抛出McpException` | 异常含命令名 |
| `StdioMcpTransport_ConnectAsync_未配置Command_抛出McpException` | 异常消息含"Command" |

> **说明**：stdio 传输的成功路径需要真实 MCP 服务器，放入集成测试（B/C3），单测只覆盖失败路径，避免依赖特定 shell。

**验收**：`ReActAgent.Mcp` 行覆盖率 ≥ 60%（协议主体全覆盖）。

**提交**：`test(mcp): 补充 MCP 客户端、传输与工具注册表的单元测试`

---

### B2. 领域模型专项测试缺失

**现状**：计划 §12 的测试计划列有 `Core/ModelTests.cs`（领域模型不可变性、集合只读、`ToolCall` JSON 保真），
但 `tests/ReActAgent.Tests/` 下**没有该文件**，也没有其它针对 Abstractions 的专项测试。

**改动清单**：新增 `tests/ReActAgent.Tests/Abstractions/ModelTests.cs`

| 用例 | 断言 |
|---|---|
| `ChatMessage_Assistant携带工具调用_工具调用集合对外只读` | 集合类型为 `IReadOnlyList<ToolCall>`，尝试修改抛 `NotSupportedException` |
| `ToolCall_参数保留原始JSON文本_往返后精度不丢失` | `{"a":1.0000000000000002}` 原样保留 |
| `ChatRequest_ExtraBody_可承载厂商扩展字段` | 任意 JSON 扩展字段可透传 |
| `AgentSession_消息集合为只读` | 只读暴露 |
| `AgentResult_轨迹集合为只读` | 只读暴露 |
| `ToolResult_失败结果携带错误标记` | `IsError` 语义 |

**验收**：Abstractions 覆盖率 ≥ 90%。

**提交**：`test(abstractions): 补充领域模型不可变性与 JSON 保真的单元测试`

---

### B3. 零覆盖类补测

**现状**（coverlet 实测）

| 项目 | 0 覆盖的类 |
|---|---|
| Core | `JsonlTraceSink`、`MemoryTraceSink`、`ServiceCollectionExtensions` |
| OpenAI | `OpenAiModelProvider`、`ServiceCollectionExtensions` |
| Tools | `ToolDiscovery`、`ToolAttribute`、`DateTimeTool`、`ShellTool`、`HttpTool.ParseHeaders`、`ServiceCollectionExtensions` |

**改动清单**（全部为新增测试文件）

| 文件 | 覆盖目标 | 关键用例 |
|---|---|---|
| `tests/ReActAgent.Tests/Core/ServiceCollectionExtensionsTests.cs` | Core DI 装配 | `AddReActAgent_能解析出IAgent与全部协作者`；`AddReActAgent_自定义配置_AgentOptions被应用` |
| `tests/ReActAgent.Tests/OpenAI/OpenAiModelProviderTests.cs` | 提供方能力声明 | `CreateChatModel_返回可用模型实例`；`SupportsStreaming_为真`；`SupportsNativeToolCalls_为真` |
| `tests/ReActAgent.Tests/OpenAI/ServiceCollectionExtensionsTests.cs` | OpenAI DI 装配 | `AddOpenAiChatModel_注册IChatModel与IModelProvider` |
| `tests/ReActAgent.Tests/Tools/ToolDiscoveryTests.cs` | 特性发现 | `RegisterFromAssembly_带Tool特性的类型被注册`；`RegisterFromAssembly_未实现ITool的类型被跳过`；`RegisterFromAssembly_缺少无参构造的类型被跳过` |
| `tests/ReActAgent.Tests/Tools/DateTimeToolTests.cs` | 时间工具 | `ExecuteAsync_不带时区_返回UTC时间`；`ExecuteAsync_指定时区_返回对应时区时间`；`ExecuteAsync_非法时区_抛出ToolExecutionException` |
| `tests/ReActAgent.Tests/Tools/ShellToolTests.cs` | Shell 工具 | `EnableShellTool为false_工具不被注册`；`ExecuteAsync_命中黑名单命令_被拒绝`；`ExecuteAsync_命令超时_抛出ToolExecutionException` |
| `tests/ReActAgent.Tests/Tools/ServiceCollectionExtensionsTests.cs` | Tools DI 装配 | `AddBuiltInTools_注册六个内置工具`；`AddBuiltInTools_Shell关闭_不注册Shell工具` |

**验收**：上述 0 覆盖类全部 > 0；Tools 项目覆盖率 ≥ 80%。

**提交**：`test(tools): 补充工具发现、时间工具、Shell 工具与 DI 装配的单元测试`

---

### B4. 覆盖率门禁脚本化

**现状**：计划 §12 与 AGENTS.md §9 要求 Core/OpenAI/Tools ≥ 80%，但仓库中**没有可执行的校验入口**，
实测 Core 78.49% / OpenAI 74.65% / Tools 55.45% —— 指标未被验证过。

**改动清单**

| # | 文件 | 改动 |
|---|---|---|
| B4.1 | `scripts/check-coverage.sh` | **新增**。执行 `dotnet test --collect:"XPlat Code Coverage"`，解析 cobertura XML，按项目汇总行覆盖率，阈值 Core/OpenAI/Tools = 80%、Abstractions = 85%，不达标以非 0 退出并打印缺口 |
| B4.2 | `scripts/check-coverage.ps1` | **新增**（Windows 等价实现）或在 README 中注明仅支持 Unix |
| B4.3 | `README.md` / `AGENTS.md` §10 | 把 `scripts/check-coverage.sh` 加入提交前自检清单 |
| B4.4 | `docs/DEVELOPMENT_PLAN-STATUS.md` | 记录门禁阈值与当前实测值 |

**验收**：`bash scripts/check-coverage.sh` 在 B 批次全部完成后退出码为 0。

**提交**：`chore(scripts): 增加覆盖率门禁脚本并纳入提交前自检`

---

## 3. 批次 C：P2 安全与文档

### C1. 真实 API Key 存在于工作区配置

**现状**：`src/ReActAgent.Cli/appsettings.json` 的**工作区版本**含真实 minimax 密钥
（`sk-cp-...`），`git diff` 显示其为未提交改动（HEAD 版本 `ApiKey` 为空，仓库历史干净）。
但只要执行一次 `git add .` 就会把密钥带入提交，违反 AGENTS.md §8
「API Key 只从环境变量读取；禁止把密钥写入仓库」。

**改动清单**

| # | 文件 | 改动 |
|---|---|---|
| C1.1 | `src/ReActAgent.Cli/appsettings.json` | `ApiKey` 置空；`BaseUrl`/`Model` 恢复默认值（`https://api.openai.com/v1` / `gpt-4o-mini`） |
| C1.2 | `src/ReActAgent.Cli/appsettings.Development.json` | **新建且 gitignored**：放置本地真实配置（BaseUrl/Model/ApiKey） |
| C1.3 | `.gitignore` | 新增 `appsettings.*.local.json`、`src/ReActAgent.Cli/appsettings.Development.json` |
| C1.4 | `src/ReActAgent.Cli/Program.cs` | 确认 `appsettings.{Environment}.json` 已加载（现有 `BuildConfiguration` 已支持，无需改动；仅在 XML Doc 注释中说明开发环境配置文件不入库） |
| C1.5 | `scripts/check-secrets.sh` | **新增**。扫描暂存区与工作区中疑似密钥（`sk-[A-Za-z0-9_\-]{20,}`、`api[_-]?key"\s*:\s*"[^"]{16,}`），命中即非 0 退出 |
| C1.6 | `docs/USAGE.md` | 新增"本地配置"小节：推荐环境变量 > `appsettings.Development.json`（不入库）> `appsettings.json` |

**验收**：`git grep -n "sk-" -- ':!*.md'` 无命中；`bash scripts/check-secrets.sh` 通过。

**提交**：`chore(cli): 移除配置文件中的真实密钥并改用不入库的开发环境配置`

---

### C2. 文档与实现不一致

**现状**

| 不一致点 | 位置 |
|---|---|
| 计划 §9 的 `Session.MaxSessions` / `MaxMessagesPerSession` 从未存在 | `DEVELOPMENT_PLAN.md` §9 |
| 计划 §9 的 `Tracing.JsonlPath` 从未存在 | `DEVELOPMENT_PLAN.md` §9、`USAGE.md` |
| 计划 §9 把 `MaxToolOutputChars` 列在 `Tools` 段，实际在 `Agent` 段 | `DEVELOPMENT_PLAN.md` §9 |
| 计划 §4.2 列出 `TimeBudgetTerminationStrategy`（可选），实际以 `Agent.TaskTimeout` + CTS 实现 | `DEVELOPMENT_PLAN.md` §4.2 |
| 计划 §8 写 `http_request` 支持 `method/body/headers`，实际写方法被硬拒绝 | `DEVELOPMENT_PLAN.md` §8 |
| STATUS 文档称 M7/M8/M11 全部完成，但会话记忆与 JSONL 轨迹未接线 | `DEVELOPMENT_PLAN-STATUS.md` §1 |
| 计划 §12 的 `Core/ModelTests.cs` 一直缺失 | `DEVELOPMENT_PLAN.md` §12 |

**改动清单**（A/B 批次完成后统一做，避免文档追着代码改）

| # | 文件 | 改动 |
|---|---|---|
| C2.1 | `docs/DEVELOPMENT_PLAN.md` | §9 配置清单补齐 `Session.*`、`Tracing.JsonlPath`、`Tools.AllowedMethods`；修正 `MaxToolOutputChars` 归属；§4.2 标注超时以 `TaskTimeout` 实现；§8 标注写方法需显式配置 |
| C2.2 | `docs/DEVELOPMENT_PLAN-STATUS.md` | §1 里程碑表：M7/M8 标注"接线修复于 REMEDIATION_PLAN 批次 A"；新增 §5「遗留问题修复记录」章节，逐项记录状态 |
| C2.3 | `docs/USAGE.md` | 同步新增的配置项与会话记忆生效说明 |
| C2.4 | `README.md` | 同步特性表（会话记忆实际可用、轨迹可落盘） |
| C2.5 | `docs/DEVELOPMENT_PLAN.md` §16 | 执行清单补注批次标识 |

**提交**：`docs: 同步配置清单、里程碑状态与遗留问题修复记录`

---

### C3. 集成验收缺少可执行清单

**现状**：计划 §15 的验收标准 8 条中，第 3/4/5/6 条依赖真实模型与真实 MCP 服务器；
当前 3 个集成测试在缺少环境变量时 early-return 空跑通过（实测 27ms），
**从未真实验证过**任何一条。

**改动清单**

| # | 文件 | 改动 |
|---|---|---|
| C3.1 | `docs/ACCEPTANCE_CHECKLIST.md` | **新增**。把 §15 的 8 条拆成可勾选清单，每条给出**可复制的命令**与**期望输出**，标注"需要密钥/需要 MCP 服务器" |
| C3.2 | `tests/ReActAgent.Tests.Integration/LiveModelTests.cs` | ① 缺少环境变量时输出醒目提示（`ITestOutputHelper`）说明"本用例被跳过"；② 补充 §15 对应用例：会话记忆续接、越权路径被拒、纯对话不触发工具 |
| C3.3 | `tests/ReActAgent.Tests.Integration/` | 新增 `McpLiveTests.cs`（`[Trait("Category","Integration")]`）：对真实 MCP 服务器执行 `initialize → tools/list → tools/call` |
| C3.4 | `docs/USAGE.md` | 记录运行集成测试的前置条件与命令 |

**验收**：在有密钥的环境下 `dotnet test --filter "Category=Integration"` 全绿，且清单逐条可勾。

**提交**：`test(integration): 补充真实模型与 MCP 服务器的验收用例与执行清单`

---

## 4. 提交清单（实际执行记录）

> 执行顺序与原计划略有调整：C1（密钥治理）提到最前执行，以消除密钥误入库的风险；
> A4 按规范拆成 3 个提交；MCP 部分因复核中发现真实缺陷，额外拆出 3 个修复提交。

| # | 提交信息 | 批次 | 状态 |
|---|---|---|---|
| 1 | `chore(cli): 移除配置文件中的真实密钥并改用不入库的开发环境配置` | C1 | ✅ `e7a724e` |
| 2 | `feat(abstractions): 新增 AgentTimeoutException` | A4 | ✅ `98a4c12` |
| 3 | `feat(core): 任务超时时抛出专用异常并移除失效的TimeBudget枚举` | A4 | ✅ `77fcd3f` |
| 4 | `fix(cli): 区分任务超时与用户中断的提示` | A4 | ✅ `5148673` |
| 5 | `fix(core): 依赖注入装配在未注册日志时不再抛出解析异常` | 额外 | ✅ `cdbcc95` |
| 6 | `fix(core): 注册会话存储使会话记忆在宿主中真正生效` | A1 | ✅ `640d570` |
| 7 | `feat(core): 新增 CompositeTraceSink 并接入 JSONL 轨迹输出` | A2 | ✅ `796cde1` |
| 8 | `feat(tools): HTTP 工具方法白名单可配置并支持请求体与请求头` | A3 | ✅ `fd2fa59` |
| 9 | `fix(mcp): 初始化前启动读取循环避免握手死锁` | 额外 | ✅ `be1f0dc` |
| 10 | `test(mcp): 补充 MCP 客户端协议流程与 stdio 传输的单元测试` | B1 | ✅ `4a10fdf` |
| 11 | `fix(mcp): HTTP 传输把Accept错当内容头导致发送必然失败` | B1 | ✅ `452427f` |
| 12 | `fix(mcp): 注册表释放时一并释放客户端避免子进程残留` | B1 | ✅ `bcf9b13` |
| 13 | `test(abstractions): 补充领域模型不可变性与 JSON 保真的单元测试` | B2 | ✅ `a80f0dc` |
| 14 | `test(tools): 补充工具发现、时间工具、Shell 工具与 DI 装配的单元测试` | B3 | ✅ `ed6f989` |
| 15 | `test(openai): 补充模型提供方与协议层 DI 装配的单元测试` | B3 | ✅ `1f2ccd4` |
| 16 | `chore(scripts): 增加覆盖率门禁脚本并纳入提交前自检` | B4 | ✅ `2f16f0f` |
| 17 | `test(integration): 补充真实模型与 MCP 服务器的验收用例与执行清单` | C3 | ✅ `88360eb` |
| 18 | `docs: 同步配置清单、里程碑状态与遗留问题修复记录` | C2 | ✅ 本次提交 |

**最终结果**：215 个单元测试 + 8 个集成测试全部通过；覆盖率 Abstractions 96.67%、
Core 88.66%、OpenAI 86.74%、Tools 82.89%、Mcp 78.16%，全部达标。

## 5. 依赖关系

```
A4(1→2→3)          A1(4) ─────────┐
                  A2(5) ──────┐   │
                  A3(6) ──────┼───┤
                             │   │
B1(7) ──┐                    │   │
B2(8) ──┤                    │   │
B3(9) ──┼──► B4(11) ─────────┘   │
B3'(10)┘                           │
                                    ▼
                            C3(13) ──► C2(14)
C1(12) ──────────────────────────────┘
```

- A 批次内部 4 项互不依赖，可并行推进；
- B4 必须在 B 批次其余项完成后进行；
- C2 必须在 A、B 全部完成后进行（文档追代码）；
- C3.2 依赖 A1（会话记忆修好后才能验证续接场景）。

## 6. 风险与回滚

| 风险 | 影响 | 缓解 |
|---|---|---|
| 注册 `ISessionStore` 后暴露历史串味 | 多用户场景下上下文泄漏 | 会话以显式 `sessionId` 隔离；`EnableSessionMemory=false` 可整体关闭；补隔离性单测 |
| 放开 HTTP 写方法后被模型滥用 | 对第三方服务产生副作用 | 默认白名单仅 GET/HEAD（D1），改动需显式配置；写方法与 `Body` 一并受域名白名单约束 |
| `JsonlTraceSink` 忘记释放 | 文件句柄泄漏、尾部数据丢失 | 用容器工厂注册使其被跟踪释放；补 Dispose 后行为测试 |
| 新增覆盖率门禁导致 CI 抖动 | 提交被阻塞 | 阈值取整数下限（80%），先按"不下降"跑一轮再切强制 |
| 真实密钥已泄漏到本地历史 | 需轮换密钥 | 若确认曾推送过，立即在服务商侧吊销并轮换；仓库当前历史干净（`git log -p \| grep sk-` 可复核） |

## 7. 完成后需同步的状态

- [ ] `docs/DEVELOPMENT_PLAN-STATUS.md` §1 里程碑表状态更新
- [ ] `docs/DEVELOPMENT_PLAN-STATUS.md` 新增「遗留问题修复记录」章节
- [ ] `docs/DEVELOPMENT_PLAN.md` §9 配置清单与 §16 执行清单更新
- [ ] `docs/USAGE.md` 配置表与「本地配置」小节更新
- [ ] `README.md` 特性表更新
- [ ] `AGENTS.md` §10 提交前自检清单加入覆盖率门禁与密钥扫描
- [ ] 全部批次完成后 `dotnet build` / `dotnet test` / `dotnet format --verify-no-changes` / `scripts/check-coverage.sh` 全绿
