# AGENTS.md — ReActAgent 开发规范

本文件是本仓库的**强制性编码规范**，面向所有参与本项目的人与 AI 编码助手。它只约束**怎么写代码**。路线图、任务计划、进度与历史决策不在本文件。

架构与数据流见 `docs/ARCHITECTURE.md`，配置与用法见 `docs/USAGE.md`。编译期开关以 `Directory.Build.props` 为准。

---

## 1. 项目定位

| 项 | 值 |
|---|---|
| 用途 | 通用 ReAct（Reasoning + Acting）Agent，C# 实现 |
| 框架 | .NET 10（`net10.0`） |
| 模型协议 | OpenAI 标准协议 `/v1/chat/completions`（含 `tools` 与 SSE 流式） |
| 命名空间 | `ReActAgent.*` |
| 测试 | xUnit + FluentAssertions |
| 依赖管理 | 中央包版本管理（`Directory.Packages.props`） |

---

## 2. 验证门禁

提交前必须通过：

```bash
dotnet build
dotnet test --filter "Category!=Integration"
dotnet format --verify-no-changes
dotnet format analyzers --verify-no-changes
bash scripts/check-coverage.sh
bash scripts/check-secrets.sh
```

- 构建必须零警告。
- 单元测试零网络依赖。
- 集成测试依赖 `OPENAI_API_KEY` / `OPENAI_BASE_URL` / `OPENAI_MODEL`。缺失时必须**跳过**，不得因为缺密钥而失败。

---

## 3. 分层与依赖规则（硬性）

依赖方向单向。宿主不得被实现层反向引用，实现层之间互不引用。

| 项目 | 职责 | 允许依赖 |
|---|---|---|
| `ReActAgent.Abstractions` | 领域模型、端口接口、异常体系 | **无**（零第三方包） |
| `ReActAgent.Core` | Agent 基类、ReAct 循环、推理策略、终止策略、工具执行、记忆、追踪 | Abstractions |
| `ReActAgent.OpenAI` | OpenAI 协议适配器（DTO、映射、HTTP、SSE） | Abstractions |
| `ReActAgent.Tools` | 工具实现、注册表、JSON Schema 生成、技能装载 | Abstractions |
| `ReActAgent.Mcp` | MCP 客户端与 MCP 工具注册表（官方 `ModelContextProtocol` SDK） | Abstractions |
| `ReActAgent.OpenTelemetry` | 轨迹的 OTLP 导出 | Abstractions |
| `ReActAgent.HttpApi` | Controller、请求/响应契约、SSE 输出、Swagger | Abstractions / Core |
| `ReActAgent.Hosting.Shared` | Cli 与 Hosting 共用的能力装配 | Abstractions / Core / OpenAI / Tools / Mcp |
| `ReActAgent.Cli` | 演示宿主、配置装配 | 实现层与 Hosting.Shared |
| `ReActAgent.Hosting` | 服务宿主：进程装配与启动，不持有端点定义 | 实现层与 Hosting.Shared |

**依赖与包边界**

- `Core` 不引用 `OpenAI` / `Tools` / `Mcp` / `Cli`。
- `Abstractions` 不引用任何第三方 NuGet 包，也不出现 HTTP、文件系统、进程等基础设施细节。
- 实现层之间互不引用。
- `HttpApi` 只依赖 `Core` 与 `Abstractions`，不引用 `OpenAI` / `Tools` / `Mcp`。HTTP 端点用 Controller 与特性路由，不用 Minimal API。
- `Hosting.Shared` 只做能力装配，不引用 `HttpApi`。`FrameworkReference` 会经项目引用传递到运行时配置，拉进来会让只装了 .NET 运行时的机器上 `Cli` 起不来。
- 宿主（`Cli` / `Hosting`）是组合根，可以依赖实现层。实现层不得反向引用宿主。
- 两个宿主共用的能力装配只写在 `Hosting.Shared`。宿主只保留自己的进程入口与展示逻辑。
- 第三方包只出现在实现层：`Tools` 用 `YamlDotNet` 解析技能 frontmatter；`Mcp` 用官方 `ModelContextProtocol.Core`；`HttpApi` 用 `Swashbuckle.AspNetCore`。
- 模型协议手写，不引入任何模型厂商 SDK。
- MCP 只通过官方 `ModelContextProtocol` SDK 接入。SDK 类型只允许出现在 `ReActAgent.Mcp`。
- 新增模型协议时新建实现层项目，实现 `IChatModel` 与 `IModelProvider`。除非新增的是通用能力，否则不改 `Abstractions` 与 `Core`。

---

## 4. 编码规范

### 4.1 编译期约束

约束写在 `Directory.Build.props`，所有项目生效。放宽前必须先改本节。

- 警告即错误。禁止 `#pragma warning disable`、禁止新增 `<NoWarn>` 掩盖问题。
- 开启 `GenerateDocumentationFile` 后，所有 `public` / `protected` 成员缺 XML 文档会编译失败（CS1591）。
- 测试项目关闭 XML 文档强制生成，见 `tests/Directory.Build.props`。这是唯一例外。

### 4.2 命名与结构

| 对象 | 规范 | 示例 |
|---|---|---|
| 命名空间 | 与目录完全一致 | `ReActAgent.Core.Reasoning` |
| 类型 | 一个类型一个文件 | `TextualReasoningStrategy.cs` |
| 接口 | `I` 前缀 | `IToolRegistry` |
| 异步方法 | `Async` 后缀，返回 `Task` / `ValueTask` / `IAsyncEnumerable<T>` | `CompleteAsync` |
| 布尔属性 | `Is` / `Has` / `Can` 前缀 | `IsError` |
| 私有字段 | `_camelCase` | `_httpClient` |
| 常量 | `PascalCase` | `MaxToolOutputChars` |
| 工具名 | `snake_case`，全局唯一 | `read_file` |

- 禁止公开字段，一律用属性。
- 禁止 `public set`。集合属性用 `IReadOnlyList<T>` 只读暴露。
- 禁止 `static` 服务定位器、全局单例、`Program` 类静态状态。跨层共享用构造注入。
- 一个文件只放一个顶级类型。内部小辅助类可放同一文件，但需加 `internal`。

### 4.3 不可变性

- 领域模型优先 `sealed record` + `init`。
- 对外集合一律 `IReadOnlyList<T>` / `IReadOnlyDictionary<K,V>`。
- 需要可变累加时，用局部可变变量，结束时产出不可变结果。不要让领域模型带 setter 集合。

### 4.4 异步与取消

- 所有可能耗时的方法必须接受并透传 `CancellationToken ct = default`。
- 禁止 `.Result` / `.Wait()` / `.GetAwaiter().GetResult()`。同步入口除外，且需注释说明。
- 禁止 `async void`。
- `Task.WhenAll` 并发执行时，每个任务保留自己的取消语义。单个任务失败不得取消其它任务的取消源。

### 4.5 错误处理

| 场景 | 规范 |
|---|---|
| 工具执行失败 | 不抛出，捕获并转为 `ToolResult(IsError=true, Content="错误: ...")` 回喂模型 |
| 工具不存在 | 抛 `ToolNotFoundException`，在 `ToolExecutor` 内捕获后转错误观测 |
| 工具超时 | `ToolExecutionOptions.Timeout` 到期后转错误观测 |
| 模型调用失败（5xx/429） | `IRetryPolicy` 指数退避重试；耗尽后抛 `ModelInvocationException` |
| 协议异常 | 抛 `ProtocolException`；由策略层决定是否重试本轮 |
| 迭代超限 | 抛 `MaxIterationsExceededException`，异常中携带已产生的轨迹 |
| 不可恢复的编程错误 | 让异常冒泡 |

- 禁止 `catch (Exception) { }` 空吞异常。
- 禁止裸打印异常。用 `ILogger<T>` 或 `ITraceSink`。
- 所有异常类型继承 `ReActException`，消息包含上下文，如工具名、模型名、HTTP 状态码。
- 异常消息不得包含 API Key、完整请求体中的敏感头。
- 工具内部不要自己吞异常。抛出的异常由 `ToolExecutor` 统一转为观测。

### 4.6 日志与可观测

- 库代码禁止直接 `Console.WriteLine`。统一走 `ILogger<T>`，或走 `ITraceSink` 记录 Agent 轨迹。
- 只有 `Cli` 项目允许直接写控制台。
- 日志级别：`Debug` 细节，`Information` 关键状态变更，`Warning` 降级与可恢复错误，`Error` 不可恢复。
- 工具输出、模型回复写入轨迹前，按 `AgentOptions.MaxToolOutputChars` 截断。

### 4.7 依赖注入

服务由容器装配。新增服务一律构造注入，不在业务代码里解析容器。

- 依赖写在构造函数上。禁止服务定位器、静态单例，以及在方法里 `GetRequiredService` 自己拼依赖。
- 只有组合根可以解析容器：`Cli`、`Hosting`，以及测试里搭建容器的代码。请求作用域的服务从作用域解析，不从根容器解析。
- 一条登记包含服务类型、生命周期和实现来源。实现来源是实现类型、工厂委托或已有实例。
- 端口默认用 `TryAdd` 登记：该服务类型已有实现时不再登记，宿主先登记的实现不被默认实现盖掉。`TryAdd` 不能用来登记同一端口的第二个实现。
- `Add` 每次都追加。同一服务类型登记多次时，解析单个服务得到最后一次登记，解析 `IEnumerable<T>` 得到全部登记。
- 同一端口有多个实现时，每一种候选都登记。重复调用需要避免同一实现登记两次时，用 `TryAddEnumerable`。它要求描述符带有实现类型，且不是多实现登记的前提。
- 使用方依赖工厂，工厂按配置挑选。禁止直接解析该端口来取得“当前实现”：解析到的是最后一个候选，与配置无关。也可以用键控登记，按配置键取出指定实现。
- 工厂挑出的实现不要再登记回同一个端口。工厂枚举 `IEnumerable<T>` 时会把这个实现再算进候选。
- 新增一种实现：实现端口、声明挑选键、登记为候选。工厂和已有实现不改。挑选键必须有配置能取到的取值。
- 登记方法和实例构造分开决定。容器能注入的构造函数已经拿到全部依赖时，用实现类型登记。构造函数拿不到共享状态、可选协作者或请求作用域依赖时，用工厂委托创建实例。换成另一个同样走实现类型的登记方法，不会补上这些依赖。工厂委托和已有实例不能放进 `TryAddEnumerable`。
- 容器在能解析的构造函数里选择参数最多的那个。参数即使带默认值，对应服务已登记时仍会被注入。
- 跨请求保留的状态登记为单例。绑定本次请求出口的实例登记为请求作用域。作用域可以依赖单例，单例不能捕获作用域对象。
- 可选依赖不要写进会被容器无条件解析的构造函数。依赖尚未登记时，能力关闭，而不是让没有该依赖的宿主构造失败。

---

## 5. 注释与文档

注释描述当前职责、边界与契约。设计取舍与背景叙述属于设计文档与提交信息。

### 5.1 原则

- 写这段代码在做什么、边界在哪，不写当初为什么这么设计。
- 改了行为必须改注释。过期注释比没有注释更糟。
- 禁止注释掉的死代码。
- 显而易见的代码不需要注释。
- 同一概念只用一个词。

### 5.2 形式

| 形式 | 使用场景 |
|---|---|
| `///` XML Doc | 所有 `public` / `protected` 类型与成员 |
| `//` 行注释 | 实现内部的职责、约束与契约；独立成行，置于被说明代码上方 |
| `/* */` 块注释 | 多行连续说明；临时禁用代码时首行说明原因、移除条件，并关联 issue 或 TODO |

行尾注释仅用于极短的补充说明，不用来解释本行的“是什么”。

### 5.3 XML Doc

所有 `public` / `protected` 的类型、成员都必须写，包括 `override` 与显式接口实现。

| 标签 | 要求 |
|---|---|
| `<summary>` | 总是必填。一句话概括职责，句末加句号，不以类型名开头 |
| `<param>` | 每个参数一个。说明语义、取值范围、是否可空、默认值含义 |
| `<typeparam>` | 说明类型约束的业务含义 |
| `<returns>` | 有返回值时必填。异步方法说明完成时的状态 |
| `<exception>` | 每个可能的异常一行，说明触发条件 |
| `<remarks>` | 可选。放约束、线程安全、副作用、性能注意事项、已知限制 |

- 不用 HTML 标签。
- 不用 `/// <inheritdoc />` 代替实现类自己的说明。
- `<summary>` 不写成长文；长内容放 `<remarks>`。
- `internal` / `private` 成员用 `//`，不强制 XML Doc。
- 不写空壳占位，不写密钥、内网地址、真实用户数据。

### 5.4 行注释写什么

写职责、约束与契约。不逐行翻译代码，不复述类型名或方法名，不把代码逻辑换一种语言重写一遍。

### 5.5 TODO / FIXME / HACK

统一格式：`// TODO(责任人): 描述内容 [#issue]`

| 标记 | 含义 |
|---|---|
| `TODO` | 待完成的功能或重构，必须有责任人与 issue |
| `FIXME` | 已知缺陷，必须有问题描述与复现条件 |
| `HACK` | 技术债式的绕过，必须说明原因与代价 |

描述必须具体到“做什么”。修复某个 TODO 时，在同一提交中删除该 TODO。

### 5.6 文件头

仅在文件超过 300 行、包含非显然算法、或需要说明整体约束时添加。不超过 10 行。不写创建日期、作者花名。不给每个文件套同一个模板头。

### 5.7 按成员说明什么

| 成员 | 必须说明 |
|---|---|
| `public` 接口 | 职责边界与成员契约；并发、幂等、生命周期与失败行为写在相关成员上 |
| 抽象类 / 基类 | 扩展点，以及派生类必须遵守的约定 |
| `public` 具体类 | 一句话概括职责；用法、并发、生命周期与失败行为写在相关成员上 |
| `enum` | 每个成员的业务含义；`0` 值成员说明特殊语义 |
| `record` / 模型 | 字段语义、单位、取值范围、是否可空、序列化约定 |
| 构造函数 | 各参数含义，以及抛出 `ArgumentNullException` / `ArgumentException` 的条件 |
| 属性 | 语义、是否可空、是否有副作用 |
| 方法 | 前置条件、后置条件、副作用 |
| 事件 | 何时触发、订阅方需要做什么 |
| `const` / `static readonly` | 取值含义与来源 |

### 5.8 本项目必须写清的注释

| 元素 | 必须说明 |
|---|---|
| `ITool` 实现类 | 副作用（写文件 / 执行进程 / 发起网络请求）、失败条件、权限与路径约束、风险等级 |
| `ITool.ParametersSchema` | 参数语义、必填性、取值范围 |
| `IChatModel` 实现类 | 是否支持流式、是否持有需释放的 `HttpClient`；并发契约写在相关成员上 |
| `IReasoningStrategy` 实现类 | 依赖的 prompt 格式、适用模型能力、解析失败时的降级行为 |
| 文本模式解析器 | 每个容错点都要注明为何要容忍这种脏输入 |
| OpenAI DTO 字段 | 对应的协议字段路径 |
| 协议映射方法 | 双向映射的非对称之处 |
| SSE 聚合逻辑 | `index` 语义，以及 `arguments` 为增量拼接 |
| `ReActAgent` 主循环 | 关键状态流转处写明继续或终止的条件 |
| 安全相关代码 | 校验规则，并标注对应安全条款 |
| 工具错误转观测处 | 错误转为观测后由模型自行纠正 |

### 5.9 语言与排版

- 面向人的描述用中文。标识符、API 名、协议字段名、技术术语保留英文原文。
- 中英文之间加空格。描述性文字用中文全角标点；代码、路径、命令用半角。
- 每行注释建议不超过 100 字符。
- XML Doc 缩进 4 空格，标签对齐同一层级。

### 5.10 术语

| 规范用语 | 避免使用 |
|---|---|
| 工具调用（tool call） | 函数调用。仅在指 OpenAI 协议的 `function` 字段时用 function calling |
| 观测（observation） | 结果 / 返回值 |
| 推理步骤（reasoning step） | 思考过程 |
| 终止策略（termination strategy） | 结束条件 |
| 工具注册表（tool registry） | 工具管理器 |
| 轨迹（trace） | 日志。Agent 步进记录用轨迹，进程日志用日志 |
| 最终答案（final answer） | 最终内容 / 结果 |

---

## 6. 领域模型与协议约定

### 6.1 协议映射

- 领域模型与 wire 格式分离。DTO 只在对应的协议适配层内部可见。
- 未知字段忽略而不报错。
- 厂商扩展字段走 `ChatRequest.ExtraBody` 透传，不为单一厂商污染领域模型。
- `ToolCall.ArgumentsJson` 保留原始 JSON 字符串，不做 `JsonElement` 往返。
- HTTP 状态码：401/403 为鉴权错误；404 为地址或模型名错误；429 为限流，可重试；5xx 为服务端错误，可重试。

### 6.2 流式 SSE

- `delta.tool_calls[]` 按 `index` 聚合成同一次调用。`id` 与 `function.name` 由首个分片携带；`function.arguments` 是多个分片的增量拼接，不是覆盖。
- tool_call 参数必须聚合完整后才能执行工具。
- `data: [DONE]` 结束流；空行分隔事件；忽略 `:` 开头的注释行；容忍跨 chunk 的半行数据。
- 流式中断时，本轮视为失败，不提交半截消息到会话历史。
- 必须有非流式降级开关（`AgentOptions.Stream=false`）。

### 6.3 推理模式

- 各推理模式对 Agent 暴露相同语义：`ReasoningStep` 只有两种终态，`Action`（工具调用集合）或 `FinalAnswer`（文本）。
- 新增推理策略实现 `IReasoningStrategy`。不在 `ReActAgent` 主循环里写 `if (mode == ...)` 分支。
- 文本模式解析器必须容错：大小写、多余空行、```json 代码块包裹、JSON / 纯文本 / 数字三种 `Action Input`、单条回复多个 `Action:`。

### 6.4 工具与 MCP

- 文件、网络、Shell 类工具的安全约束见第 7 章。
- MCP 工具命名加服务器前缀，例如 `mcp__github__create_issue`。
- MCP 服务器不可用时只告警，不中断主流程。
- 新的 MCP 传输方式映射为官方 SDK 的传输实现，不在 `ReActAgent.Mcp` 之外引用 SDK 类型。

---

## 7. 安全规范（强制）

| 项 | 规则 |
|---|---|
| API Key | 只从环境变量读取。配置文件 `ApiKey` 可留空。禁止把密钥写入仓库、日志、异常信息、轨迹文件 |
| 文件访问 | 限定在 `ToolOptions.SandboxRoot` 内。先 `Path.GetFullPath` 规范化再校验前缀。拒绝符号链接逃逸 |
| 网络访问 | 域名白名单；仅 `http` / `https`；设置超时；响应体截断 |
| Shell | 默认禁用；启用需显式配置；命令黑名单；强制超时；禁止交互式命令 |
| 输出截断 | 工具输出与模型回复写轨迹前按 `MaxToolOutputChars` 截断 |
| 越权 | 任何拒绝路径都必须有对应单测覆盖 |

---

## 8. 测试规范

- 单测零网络。用 `StubHttpMessageHandler` 拦截 HTTP，用 `ScriptedChatModel` 脚本化模型回复。
- 测试类名 `{被测类}Tests`，测试方法名 `方法名_场景_预期`。
- Arrange / Act / Assert 三段之间空行分隔。
- 每个缺陷修复必须附带回归测试。
- 断言用 FluentAssertions。
- 覆盖率目标：`Core` / `OpenAI` / `Tools` 三个项目不低于 80%。
- 集成测试打 `[Trait("Category", "Integration")]`，缺少环境变量时跳过而非失败。

---

## 9. 提交与变更

- Conventional Commits：`feat(core): ...` / `fix(openai): ...` / `test(tools): ...` / `docs: ...` / `refactor: ...` / `chore: ...`。
- scope 用项目名：`core` / `openai` / `tools` / `mcp` / `abstractions` / `cli`。
- `feat` / `fix` 标题用中文，正文说明动机与影响。
- 一次提交只做一件事。接口签名变更与实现变更分开提交。
- 提交必须可编译且测试通过。
- 不把密钥、`.DS_Store`、`bin` / `obj` 入库。
- 规范变更在提交信息中说明。
