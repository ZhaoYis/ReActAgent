# AGENTS.md — ReActAgent 开发规范

> 本文件是本仓库的**强制性开发规范**，面向所有参与本项目的人与 AI 编码助手。
> 与 `docs/DEVELOPMENT_PLAN.md`（路线图与架构设计）配套使用：
> **AGENTS.md = 怎么写代码**，**DEVELOPMENT_PLAN.md = 写什么、按什么顺序写**。
> 若两者冲突，以 `DEVELOPMENT_PLAN.md` 的架构决策为准；本文件的编码细则可按需演进（改动需在提交信息中说明）。

---

## 1. 项目概览

| 项 | 值 |
|---|---|
| 用途 | 通用 ReAct（Reasoning + Acting）Agent，C# 实现 |
| 框架 | .NET 10（`net10.0`，C# 14） |
| 模型协议 | OpenAI 标准协议 `/v1/chat/completions`（含 `tools` 与 SSE 流式） |
| 命名空间 | `ReActAgent.*` |
| 测试 | xUnit + FluentAssertions |
| 依赖管理 | 中央包版本管理（`Directory.Packages.props`） |

**核心能力**：双 ReAct 模式（原生 function calling / 经典文本 Thought-Action-Observation）、SSE 流式输出、可插拔工具集（含 MCP）、会话记忆、可观测轨迹。

---

## 2. 常用命令

```bash
# 构建（必须零警告）
dotnet build                    # 整个解决方案
dotnet build src/ReActAgent.Core

# 测试
dotnet test                                     # 全部
dotnet test tests/ReActAgent.Tests              # 单测（零网络依赖）
dotnet test --filter "Category!=Integration"    # 排除需要真实密钥的集成测试

# 运行 CLI
dotnet run --project src/ReActAgent.Cli -- --help
dotnet run --project src/ReActAgent.Cli -- --mode textual --input "1+1等于几"

# 运行服务宿主（启动档已固定 Development 环境与 5000 端口，Swagger 随之开启）
dotnet run --project src/ReActAgent.Hosting

# 格式与静态检查（提交前必须执行）
dotnet format --verify-no-changes
dotnet format analyzers --verify-no-changes
```

**集成测试门控**：集成测试依赖 `OPENAI_API_KEY` / `OPENAI_BASE_URL` / `OPENAI_MODEL` 环境变量。缺失时必须**跳过**（`Skip`/early-return），绝不允许因为缺密钥而失败。

---

## 3. 分层与依赖规则（硬性）

```
ReActAgent.Cli / ReActAgent.Hosting   宿主：配置装配与启动
  ├── ReActAgent.HttpApi              HTTP API 层：Controller / SSE / Swagger
  ├── ReActAgent.Mcp
  ├── ReActAgent.Tools
  ├── ReActAgent.Core
  ├── ReActAgent.OpenAI
  └── ReActAgent.Abstractions   ← 所有项目最终依赖它
```

| 项目 | 职责 | 允许依赖 |
|---|---|---|
| `ReActAgent.Abstractions` | 领域模型 + 端口接口 + 异常体系 | **无**（零第三方包） |
| `ReActAgent.Core` | Agent 基类、ReAct 循环、推理策略、终止策略、工具执行、记忆、追踪 | Abstractions |
| `ReActAgent.OpenAI` | OpenAI 协议适配器（DTO、映射、HTTP、SSE） | Abstractions |
| `ReActAgent.Tools` | 工具实现、注册表、JSON Schema 生成、技能装载 | Abstractions |
| `ReActAgent.Mcp` | MCP 客户端与 MCP 工具注册表（基于官方 `ModelContextProtocol` SDK） | Abstractions |
| `ReActAgent.HttpApi` | HTTP API 层：Controller、请求/响应契约、SSE 输出、Swagger 文档 | Abstractions / Core |
| `ReActAgent.Hosting.Shared` | 宿主共用装配库：Cli 与 Hosting 共用的能力装配（模型、工具来源、记忆、护栏、轨迹、配置段绑定） | Abstractions / Core / OpenAI / Tools / Mcp |
| `ReActAgent.Cli` | 演示宿主、配置装配 | 全部实现层 |
| `ReActAgent.Hosting` | 服务宿主：进程装配与启动，不持有端点定义 | 全部实现层 |

> 第三方包只允许出现在实现层：`Tools` 引入 `YamlDotNet`（MIT、零传递依赖）解析技能包
> 的 frontmatter；`Mcp` 引入官方 MCP C# SDK（`ModelContextProtocol.Core`，Apache-2.0）承担协议实现；
> `HttpApi` 引入 `Swashbuckle.AspNetCore`（MIT）生成 OpenAPI 文档与 Swagger UI；
> 其余协议适配仍全部手写，不引入任何模型厂商 SDK。

**禁止项（违反即需重构）**

- ❌ `Core` 引用 `OpenAI` / `Tools` / `Mcp` / `Cli`。
- ❌ `Abstractions` 引用任何第三方 NuGet 包。
- ❌ 任何实现层之间互相引用（`Tools` ↔ `OpenAI` 也不行）。
- ❌ `HttpApi` 引用 `OpenAI` / `Tools` / `Mcp`——API 层只依赖 `Core` 与 `Abstractions`，不绑定协议与工具实现。
- ❌ `ReActAgent.Hosting.Shared` 引用 `ReActAgent.HttpApi`——共用装配库只管**能力装配**；
  HTTP API 是契约层，拉进来会让只装了 .NET 运行时的机器上 `Cli` 起不来
  （`FrameworkReference` 会经项目引用传递到运行时配置）。
- ✅ 宿主项目（`Cli` / `Hosting`）是组合根，允许依赖实现层；依赖方向仍单向，宿主不得被实现层反向引用。
- ✅ `ReActAgent.Hosting.Shared` 是两个宿主共用的装配层：能力装配只写一份，
  宿主只保留自己的进程入口与展示逻辑。
- ❌ 在 `Abstractions` 中出现 HTTP / 文件系统 / 进程等基础设施细节。
- ❌ 引入任何模型厂商 SDK（OpenAI / Azure / DeepSeek / Qwen 等）——协议必须手写，保持可扩展。
- ❌ 引入官方 `ModelContextProtocol` 之外的任何 MCP 实现（含第三方 MCP SDK 或厂商自研的 MCP 客户端）——
  MCP 协议只允许通过官方 SDK 接入，避免多套协议实现并存导致行为分叉。
- ❌ 在 `ReActAgent.Mcp` 之外直接使用 MCP SDK 类型——MCP 相关类型只允许经由本项目的适配层暴露。

---

## 4. 编码规范

### 4.1 编译期约束（写在 `Directory.Build.props`，所有项目生效）

```xml
<TargetFramework>net10.0</TargetFramework>
<LangVersion>latest</LangVersion>
<Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
<AnalysisLevel>latest</AnalysisLevel>
<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
<InvariantGlobalization>true</InvariantGlobalization>
<GenerateDocumentationFile>true</GenerateDocumentationFile>   <!-- 强制生成 XML 文档 -->
<WarningsAsErrors>$(WarningsAsErrors);CS1591</WarningsAsErrors> <!-- 缺失 XML 文档即报错 -->
```

- **禁止 `#pragma warning disable`、禁止 `NoWarn` 掩盖问题**——有警告就修。
- 禁止 `<NoWarn>` 添加新的告警抑制项。
- 开启 `GenerateDocumentationFile` 后，**所有 public/protected 成员缺 XML 文档会编译失败**（CS1591），这是强制约束，不是可选建议。

### 4.2 命名与结构

| 对象 | 规范 | 示例 |
|---|---|---|
| 命名空间 | 与目录完全一致 | `ReActAgent.Core.Reasoning` |
| 类型 | 一个类型一个文件 | `TextualReasoningStrategy.cs` |
| 接口 | `I` 前缀 | `IToolRegistry` |
| 异步方法 | `Async` 后缀 + 返回 `Task`/`ValueTask`/`IAsyncEnumerable<T>` | `CompleteAsync` |
| 布尔属性 | `Is/Has/Can` 前缀 | `IsError`、`SupportsNativeToolCalls` |
| 私有字段 | `_camelCase` | `_httpClient` |
| 常量 | `PascalCase` | `MaxToolOutputChars` |

- **禁止公开字段**，一律用属性。
- **禁止 `public set`**（集合属性用 `IReadOnlyList<T>` 只读暴露）。
- 禁止 `static` 服务定位器 / 全局单例 / `Program` 类静态状态。跨层共享用构造注入。细则见 4.7。
- 一个文件只放一个顶级类型（内部小辅助类可放同一文件，但需加 `internal`）。

### 4.3 不可变性（领域模型层强制）

```csharp
// ✅ 正确
public sealed record ChatMessage
{
    public required ChatRole Role { get; init; }
    public required string Content { get; init; }
    public IReadOnlyList<ToolCall> ToolCalls { get; init; } = [];
}

// ❌ 错误：可变集合外泄
public List<ToolCall> ToolCalls { get; set; } = new();
```

- 领域模型优先 `sealed record` + `init`。
- 对外集合一律 `IReadOnlyList<T>` / `IReadOnlyDictionary<K,V>`。
- 需要可变累加的场景（如流式聚合）用**局部可变变量 + 结束时产出不可变结果**，不要让领域模型带 setter 集合。

### 4.4 异步与取消

- 所有可能耗时的方法**必须**接受并透传 `CancellationToken ct = default`。
- **禁止** `.Result` / `.Wait()` / `.GetAwaiter().GetResult()`（同步入口除外，且需注释说明）。
- 禁止 `async void`。
- `Task.WhenAll` 并发执行时，仍需为**每个**任务保留自己的 `ct` 语义；单个任务失败不得取消其它任务的取消源（用 `CancellationTokenSource.CreateLinkedTokenSource` 时注意区分）。

### 4.5 错误处理

| 场景 | 规范 |
|---|---|
| 工具执行失败 | **不抛出**，捕获并转为 `ToolResult(IsError=true, Content="错误: ...")` 回喂模型 |
| 工具不存在 | 抛 `ToolNotFoundException` → 在 `ToolExecutor` 内捕获 → 转错误 Observation |
| 工具超时 | `ToolExecutionOptions.Timeout` 到期 → 转错误 Observation |
| 模型调用失败（5xx/429） | `IRetryPolicy` 指数退避重试；耗尽 → 抛 `ModelInvocationException` |
| 协议异常（响应非 JSON / 字段缺失） | 抛 `ProtocolException`；由策略层决定是否重试本轮 |
| 迭代超限 | 抛 `MaxIterationsExceededException`，异常中携带已产生的轨迹 |
| 不可恢复的编程错误 | 让异常冒泡，**禁止** catch 后吞掉 |

- **禁止** `catch (Exception) { }` 空吞异常。
- **禁止** `catch (Exception ex) { Console.WriteLine(ex); }` 裸打印——用 `ILogger` 或 `ITraceSink`。
- 所有异常类型继承 `ReActException`，并提供有意义的 `Message`（含上下文，如工具名、模型名、HTTP 状态码）。
- 异常消息**不得**包含 API Key、完整请求体中的敏感头。

### 4.6 日志与可观测

- 库代码**禁止**直接 `Console.WriteLine`——统一走 `ILogger<T>`（Core/Impl 层）或 `ITraceSink`（Agent 轨迹）。
- 只有 `Cli` 项目允许直接写控制台。
- 日志级别约定：`Debug` 细节 / `Information` 关键状态变更 / `Warning` 降级与可恢复错误 / `Error` 不可恢复。
- 工具输出、模型回复写入轨迹前必须按 `AgentOptions.MaxToolOutputChars` 截断。

### 4.7 依赖注入（后续服务强制）

整个系统的服务由容器装配。后续新增的服务一律构造注入，不在业务代码里解析容器。

- 依赖写在构造函数上，由容器传入。禁止服务定位器、静态单例，以及在方法里 `GetRequiredService` 自己拼依赖。
- 只有组合根可以解析容器：`Cli`、`Hosting`，以及测试里搭建容器的代码。请求作用域的服务从作用域解析，不从根容器解析。
- 一条登记包含服务类型、生命周期和实现来源。实现来源是实现类型、工厂委托或已有实例。`AddSingleton`、`AddScoped`、`AddTransient` 登记实现类型，由容器选择构造函数并注入参数。
- 端口默认用 `TryAdd` 登记：该服务类型已有实现时不再登记，宿主先登记的实现不被默认实现盖掉。`TryAdd` 不能用来登记同一端口的第二个实现。
- `Add` 每次都追加。同一服务类型登记多次时，解析单个服务得到最后一次登记，解析 `IEnumerable<T>` 得到全部登记。
- 同一端口有多个实现时，每一种候选都登记。候选可以用 `Add` 追加；重复调用需要避免同一实现登记两次时，用 `TryAddEnumerable`。`TryAddEnumerable` 只在同一实现类型尚未登记时追加，并且要求描述符带有实现类型。它不是多实现登记的前提。
- 使用方依赖工厂，工厂按配置挑选。禁止直接解析该端口来取得“当前实现”：解析到的是最后一个候选，与配置无关。也可以用键控登记，按配置键取出指定实现。
- 工厂挑出的实现不要再登记回同一个端口。工厂枚举 `IEnumerable<T>` 时会把这个实现再算进候选。
- 新增一种实现：实现端口、声明挑选键、登记为候选。工厂和已有实现不改。挑选键必须有配置能取到的取值，否则工厂选不中。会话存储的挑选键是 `SessionStorageMode`，新增存储方式时要同时增加枚举取值。
- 登记方法和实例构造分开决定。容器能注入的构造函数已经拿到全部依赖时，用实现类型登记。构造函数拿不到共享状态、可选协作者或请求作用域依赖时，用工厂委托创建实例。换成另一个同样走实现类型的登记方法，不会补上这些依赖。工厂委托和已有实例不能放进 `TryAddEnumerable`。
- 容器在能解析的构造函数里选择参数最多的那个。参数即使带默认值，对应服务已登记时仍会被注入。
- 跨请求保留的状态登记为单例，例如会话表、文件锁。绑定本次请求出口的实例登记为请求作用域。作用域可以依赖单例，单例不能捕获作用域对象。
- 可选依赖不要写进会被容器无条件解析的构造函数。依赖尚未登记时，能力关闭，而不是让没有该依赖的宿主构造失败。例如摘要器依赖模型客户端：没有模型时存储不压缩。

---

## 5. 注释与文档编写规范

> 注释是代码的一部分，与代码同等对待。**注释描述当前职责、边界与契约**，不写解释性内容——
设计取舍与背景叙述属于设计文档与提交信息。

### 5.1 总体原则

| # | 原则 | 说明 |
|---|---|---|
| P1 | **注释描述当前职责与约束，不写解释性内容** | 写"这段代码在做什么、边界在哪"，不写"当初为什么这么设计"；后者属于设计文档 |
| P2 | **注释必须与代码同步** | 改了行为必须改注释。**过期注释比没有注释更糟**（它会主动误导读者） |
| P3 | **禁止注释掉的死代码** | 删除即可。Git 已经是最好的历史记录。需要保留就写进提交信息 |
| P4 | **注释面向"未来的维护者"** | 他不需要读历史，只需要知道当前代码的职责与约束 |
| P5 | **宁缺毋滥** | 显而易见的代码不需要注释；不确定该不该写 → 不写 |
| P6 | **术语全文统一** | 同一概念只用一个词，不混用同义词 |
| P7 | **解释性内容不进代码注释** | 设计取舍、背景叙述、"为什么当初这么做"写进设计文档或提交信息；注释只留当前职责、边界与契约 |

### 5.2 三类注释的选用

| 注释形式 | 使用场景 | 使用限制 |
|---|---|---|
| `///` XML Doc | 所有 `public` / `protected` 类型与成员 | **强制**，见 5.3 |
| `//` 行注释 | 实现内部的职责、约束与契约 | 主要形式；独立成行优先 |
| `/* */` 块注释 | 大段说明（> 3 行）、临时禁用代码 | 尽量少用；禁用代码必须满足 5.6 的要求 |

### 5.3 XML Doc 注释规范（公共 API 强制）

**何时必须写**：所有 `public` / `protected` 的类型、成员（包括继承覆盖的 `override`、显式接口实现）。

**必备标签**

| 标签 | 何时必填 | 写法要求 |
|---|---|---|
| `<summary>` | **总是** | 一句话概括职责，句末加句号；**不要**以类型名开头（`"ReActAgent。"` 是废话） |
| `<param name="x">` | 每个参数一个 | 说明语义、取值范围、是否可空、默认值含义 |
| `<typeparam name="T">` | 泛型类型参数 | 说明类型约束的业务含义 |
| `<returns>` | 有返回值的方法 | 说明返回内容；异步方法要说明"完成时"的状态（如"模型返回的完整回复"） |
| `<exception cref="...">` | 会抛出的异常 | 每个可能的异常一行，说明**触发条件**（不只是异常名） |
| `<remarks>` | 可选 | 放约束、线程安全、副作用、性能注意事项、已知限制 |
| `<example>` | 可选 | 用法示例，代码块用 `<code>` 包裹 |
| `<see cref="...">` | 可选 | 交叉引用类型/成员，路径用 `cref` 属性并正确转义 |

**禁止事项**

- ❌ XML Doc 里使用 HTML 标签（`<b>`、`<br>`）→ 用普通 Markdown 风格文本。
- ❌ 使用 `/// <inheritdoc />` 代替具体说明：实现类的文档应写清**本实现**的职责与契约，
  而不是把接口注释原样搬运；读者看的是实现，不是接口
- ❌ `<summary>` 写成三段式长文 → 长内容放 `<remarks>`。
- ❌ 为 `internal` / `private` 成员强制写 XML Doc（用 `//` 即可）。
- ❌ XML Doc 中出现密钥、内网地址、真实用户数据。
- ❌ 使用 `/// <summary></summary>` 之类空壳占位（视为缺失文档）。

**标准示例**

```csharp
/// <summary>
/// 按 OpenAI Chat Completions 协议发起一次对话补全调用。
/// </summary>
/// <param name="request">补全请求，包含消息历史与可选的工具定义。</param>
/// <param name="ct">取消令牌，用于中止正在进行的 HTTP 请求。</param>
/// <returns>模型返回的完整响应，包含生成内容、工具调用与 token 用量。</returns>
/// <exception cref="ModelInvocationException">网络异常或服务端返回错误状态码，且重试次数已耗尽时抛出。</exception>
/// <exception cref="ProtocolException">响应体无法解析为约定的协议结构时抛出。</exception>
public Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken ct = default)
```

### 5.4 行注释（`//`）

**位置**：独立成行，置于被说明代码**上方**；行尾注释仅允许用于极短的补充说明（≤ 30 字符），且不可用于解释本行的"是什么"。

**应该写**

- 这段代码的**职责**（"裁剪送往模型的视图，会话内容保持完整"）
- **约束与边界**（"只接受相对路径，解析失败时回落到内置人设"）
- **契约**（"不抛异常，失败通过返回值表达"）
- **临时方案与后续计划**（配合 TODO）

**不应该写**

- ❌ 逐行翻译代码（`// 声明变量` / `// 调用方法` / `// 返回结果`）
- ❌ 复述类型名或方法名
- ❌ 把代码逻辑用另一种语言重写一遍
- ❌ 设计取舍与背景叙述（"当初这么做是因为…"）——这类内容写进设计文档

```csharp
// ✅ 描述职责
// SSE 的 tool_call 分片按 index 归属同一次调用，arguments 为增量片段。
toolCalls[index].ArgumentsJson += delta.Function?.Arguments;

// ❌ 复述代码
// 拼接参数
toolCalls[index].ArgumentsJson += delta.Function?.Arguments;

// ❌ 解释性内容（属于设计文档）
// 当初这么做是因为流式协议不保证分片顺序，怕下游解析出错。
```

### 5.5 块注释（`/* */`）

- 适用于**多行连续说明**（如一段协议约定的完整描述）。
- **禁止**用于注释掉大段代码；确需临时禁用时按 5.6 处理。
- 块注释内容同样遵循 P1（描述职责与约束）。

### 5.6 临时禁用 / 临时方案的注释

任何被临时禁用、跳过或绕过的代码，**必须**满足：

1. 用 `/* ... */` 包裹，并在**首行**说明禁用原因；
2. 注明**移除条件**（"待 Xxx 上线后移除"）；
3. 关联 issue 或 TODO 标记。

```csharp
/*
 * 暂时跳过批量预热：当前 provider 对并发请求会返回 429，
 * 批量调用反而更慢。待服务端支持并发后移除此分支。
 * 关联：#42
 */
```

### 5.7 TODO / FIXME / HACK 标记规范

**统一格式**：`// TODO(责任人): 描述内容 [#issue]`

| 标记 | 含义 | 要求 |
|---|---|---|
| `TODO` | 待完成的功能或重构 | 必须有责任人与 issue 链接 |
| `FIXME` | **已知的缺陷**，行为不符合预期 | 必须有问题描述与复现条件 |
| `HACK` | 技术债式的绕过手段 | 必须说明绕过原因与代价 |

**硬性规则**

- ❌ 禁止无责任人的 `// TODO: 优化`。
- ❌ 禁止 `// TODO: 以后再说` 这类不可执行的描述——描述必须具体到"做什么"。
- ✅ 修复某个 TODO 时，**在同一提交中删除该 TODO**（提交信息里注明关联的 TODO）。
- 提交前自检：本次提交新增的 TODO 数量 ≤ 本次删除的数量（除非本次任务本身就是补 TODO）。

### 5.8 文件头注释

- **仅**在下列情况添加：文件超过 300 行、或包含非显然算法、或需要说明整体取舍。
- 统一模板（标题 + 要点，不超过 10 行）：

```csharp
// 用途：SSE 事件流解析器。
// 关键约束：单条事件可跨 chunk 断裂；tool_call 需按 index 聚合。
// 协议参考：OpenAI Chat Completions（stream=true）。
```

- ❌ 禁止每个文件都套同一个模板头（纯噪声）。
- ❌ 文件头禁止写创建日期、作者花名等 Git 已经记录的信息。

### 5.9 按成员的注释要求

| 成员类型 | 必须说明 |
|---|---|
| `public` 接口 | 职责边界与成员契约；并发、幂等、生命周期与失败行为写在相关成员上，不在类型级 `<remarks>` 中重复说明 |
| 抽象类 / 基类 | 扩展点说明 + **派生类必须遵守的约定** |
| `public` 具体类 | 一句话概括职责；用法、并发约束、生命周期与失败行为写在相关成员上，不在类型级 `<remarks>` 中说明 |
| `enum` | 每个成员的业务含义；`0` 值成员要说明其特殊语义（如 `Unknown`） |
| `record` / 模型 | 字段语义、单位、取值范围、是否可空、序列化约定 |
| 构造函数 | 各参数含义 + 抛出的 `ArgumentNullException` / `ArgumentException` 条件 |
| 属性 | 语义 + 是否可空 + **是否有副作用**（"每次读取会触发一次网络请求"必须写明） |
| 方法 | 前置条件、后置条件、**副作用**（是否写文件 / 发请求 / 改状态） |
| 事件 | 何时触发、订阅方需做什么 |
| `const` / `static readonly` | 取值含义与来源 |

### 5.10 本项目专属的注释强制要求

| 元素 | 强制注释内容 |
|---|---|
| `ITool` 实现类 | **副作用声明**：是否写文件 / 执行进程 / 发起网络请求；**失败条件**；**权限与路径约束**；**风险等级**（实现 `IToolRiskMetadata` 时说明该等级对应哪些调用形态） |
| `ITool.ParametersSchema` | 参数语义、必填性、取值范围 |
| `IChatModel` 实现类 | 是否支持流式、是否持有需释放的 `HttpClient`；并发契约写在相关成员上 |
| `IReasoningStrategy` 实现类 | 依赖的 prompt 格式、**适用模型能力要求**、**解析失败时的降级行为** |
| 文本模式解析器 | 每个容错点都要注明"为何要容忍这种脏输入"（例如"部分模型会输出 ```json 包裹"） |
| OpenAI DTO 字段 | 标注**对应的 OpenAPI 字段路径**，例如 `/// 对应 OpenAI 响应中的 choices[0].message.tool_calls[].function.arguments` |
| 协议映射方法 | 双向映射的**非对称之处**必须说明（"OpenAI 侧没有 X，故此字段仅在本地保留"） |
| SSE 聚合逻辑 | 说明 `index` 语义与"arguments 为增量拼接"（**最易错点，必须写**） |
| `ReActAgent` 主循环 | 关键状态流转处写明"**此处继续 / 终止的条件**"，不要写"进入下一轮" |
| 安全相关代码（路径规范化、域名白名单、命令过滤） | 必须说明**校验规则**，并标注对应安全条款 |
| 工具执行错误转 Observation 处 | 说明转换规则（错误转为观测后由模型自行纠正） |

### 5.11 注释语言与排版

- **语言**：面向人的描述用**中文**；标识符、API 名、协议字段名、技术术语（function calling、SSE、JSON-RPC、MCP、tool_call）保留英文原文，不翻译。
- **中英文之间加空格**：`使用 SSE 流式响应` ✅ ／ `使用SSE流式响应` ❌
- 描述性文字用中文全角标点；代码、路径、命令用半角。
- 每行注释建议 ≤ 100 字符（与代码行宽一致）；超长说明改为块注释。
- XML Doc 缩进 4 空格，标签对齐同一层级。

### 5.12 术语表（全文统一）

| 规范用语 | 避免使用 | 说明 |
|---|---|---|
| 工具调用（tool call） | 函数调用 | 仅在指 OpenAI 协议的 `function` 字段时用"function calling" |
| 观测（observation） | 结果 / 返回值 | ReAct 语境统一用"观测" |
| 推理步骤（reasoning step） | 思考过程 | 对应 `ReasoningStep` |
| 终止策略（termination strategy） | 结束条件 | 对应 `ITerminationStrategy` |
| 工具注册表（tool registry） | 工具管理器 | 对应 `IToolRegistry` |
| 轨迹（trace） | 日志 | Agent 步进记录用"轨迹"，进程日志用"日志" |
| 最终答案（final answer） | 最终内容 / 结果 | 对应 `AgentResult.Content` 与 `ReasoningStepKind.FinalAnswer` |

### 5.13 注释评审检查项

代码评审时逐条核对：

- [ ] 所有 public/protected 成员有完整 XML Doc（编译期 CS1591 已保证存在，需检查**内容质量**）
- [ ] `<exception>` 说明了**触发条件**而非仅列类型
- [ ] 关键算法、协议细节、流式聚合、安全校验处有描述职责与约束的注释
- [ ] 无逐行翻译式注释、无注释掉的死代码
- [ ] 所有 TODO/FIXME/HACK 有责任人与可执行描述
- [ ] 注释内容与当前代码行为一致
- [ ] 无密钥、内网地址、真实数据出现在注释中

### 5.14 正反例对照

| ❌ 反例 | ✅ 正例 |
|---|---|
| `// 调用工具` | `// 工具执行失败转为错误观测，不中断流程` |
| `/// <summary>ReActAgent 类。</summary>` | `/// <summary>驱动"推理—行动—观测"循环，按终止策略收敛后给出最终答案。</summary>` |
| `// TODO: 优化` | `// TODO(zhangsan): 将重试退避改为可配置指数退避 [#58]` |
| `// 复制自 StackOverflow` | `// 采用 Tony Hoare 的快速选择算法，平均 O(n)，最坏 O(n²)。参考：https://...` |
| 无注释的 `Path.Combine(sandbox, userPath)` | `// 先规范化再校验前缀，拒绝 ../ 序列` |

---

## 6. 领域模型与协议约定

### 6.1 OpenAI 协议映射规则

- **领域模型与 wire 格式严格分离**：`ChatMessage` 等是自有模型，`OpenAiProtocolMapper` 负责双向转换。DTO 只在 `ReActAgent.OpenAI` 内部可见（`internal`）。
- **宽松解析**：未知字段必须忽略而不报错（厂商扩展字段不断变化）。
- **厂商扩展字段**走 `ChatRequest.ExtraBody`（`Dictionary<string, JsonElement>`）透传，不为单一厂商污染领域模型。
- `ToolCall.ArgumentsJson` **保留原始 JSON 字符串**，不做 `JsonElement` 往返，避免精度/转义丢失；仅在需要时解析。
- HTTP 状态码映射：401/403 → 鉴权错误；404 → 地址/模型名错误；429 → 限流（可重试）；5xx → 服务端错误（可重试）。

### 6.2 流式 SSE 关键陷阱（最容易出错的地方）

```
delta.tool_calls[] 按 index 聚合成同一次调用：
  id            → 首个分片携带，后续分片可能为 null
  function.name → 首个分片携带
  function.arguments → 多个分片增量拼接（不是覆盖！）
```

**规则**

- tool_call 参数**必须聚合完整后**才能执行工具，绝不能拿半截 JSON 去解析。
- `data: [DONE]` 结束流；空行分隔事件；忽略 `:` 开头的注释行；容忍跨 chunk 的半行数据。
- 流式中断 → 本轮视为失败，**不提交半截消息**到会话历史。
- 必须有非流式降级开关（`AgentOptions.Stream=false`）。

### 6.3 双模式一致性

`NativeToolCall` 与 `Textual` 两种模式必须对 Agent 暴露**相同语义**：`ReasoningStep` 只有两种终态 —— `Action(工具调用集合)` 或 `FinalAnswer(文本)`。

- 新增推理策略必须实现 `IReasoningStrategy`，**不得**在 `ReActAgent` 主循环里写 `if (mode == ...)` 分支。
- 文本模式的解析器（`ThoughtParser` / `ActionParser` / `FinalAnswerParser`）必须容错：大小写、多余空行、```json 代码块包裹、JSON/纯文本/数字三种 `Action Input`、单条回复多个 `Action:`。

---

## 7. 新增功能的落地清单

### 7.1 新增一个工具

1. 在 `ReActAgent.Tools/BuiltIn/` 新建 `XxxTool.cs`，实现 `ITool`。
2. `Name` 用 `snake_case`（如 `read_file`），全局唯一。
3. `ParametersSchema` 手写或用 `ToolSchemaFactory` 由参数对象生成 JSON Schema。
4. **安全**：文件类工具必须做路径规范化并校验在 `ToolOptions.SandboxRoot` 内，拒绝 `..` 穿越与符号链接逃逸；网络类工具必须校验域名在 `AllowedHosts` 白名单内；Shell 类工具必须默认关闭且受命令黑名单约束。
5. 抛出的异常由 `ToolExecutor` 统一捕获转 Observation，工具内部**不要**自己吞异常。
6. 在 `ToolRegistry` 注册；在 `ToolOptions` 增加必要配置项；补单元测试（至少覆盖正常路径 + 越权路径被拒）。

### 7.2 新增一个模型协议适配器（未来扩展）

1. 在 `src/` 新建 `ReActAgent.<Vendor>` 项目。
2. 实现 `IChatModel`（+ 流式）与 `IModelProvider`。
3. **禁止**修改 `Abstractions` 与 `Core`（除非新增的是通用能力）。
4. 在 `Cli` 的 `IModelProvider` 注册表中登记。

### 7.3 新增一个终止条件

1. 实现 `ITerminationStrategy`。
2. 在 `CompositeTerminationStrategy` 中组合，并在 `AgentOptions` 增加对应配置。
3. 补单元测试：命中条件时终止、未命中时继续。

### 7.4 新增一个 MCP 传输协议

1. 在 `McpTransportFactory` 中把新的传输方式映射为官方 SDK 的 `IClientTransport` 实现。
2. 在 `McpOptions` 增加配置项（含传输方式取值）。
3. MCP 工具命名统一加服务器前缀（如 `mcp__github__create_issue`）避免冲突。
4. MCP 服务器不可用时**只告警不中断**主流程。
5. 不在 `ReActAgent.Mcp` 之外直接引用 SDK 类型。

---

## 8. 安全规范（强制）

| 项 | 规则 |
|---|---|
| API Key | **只**从环境变量读取；配置文件 `ApiKey` 可留空；**禁止**把密钥写入仓库、日志、异常信息、轨迹文件 |
| 文件访问 | 必须限定在 `ToolOptions.SandboxRoot` 内；先 `Path.GetFullPath` 规范化再校验前缀；拒绝符号链接逃逸 |
| 网络访问 | 必须域名白名单；仅 `http`/`https`；设置超时；响应体截断 |
| Shell | 默认禁用；启用需显式配置；命令黑名单；强制超时；禁止交互式命令 |
| 输出截断 | 工具输出与模型回复写轨迹前按 `MaxToolOutputChars` 截断 |
| 越权 | 任何"拒绝"路径都必须有对应单测覆盖 |

---

## 9. 测试规范

- **单测零网络**：所有单元测试不得访问外网。用 `StubHttpMessageHandler` 拦截 HTTP，用 `ScriptedChatModel` 脚本化模型回复。
- 每个测试项目一个职责；测试类名 `{被测类}Tests`，测试方法名 `方法名_场景_预期`（如 `CompleteAsync_返回429_触发重试后成功`）。
- **AAA 模式**：Arrange / Act / Assert 三段之间空行分隔。
- 每个缺陷修复必须附带**回归测试**（先写失败测试，再改实现）。
- 断言用 FluentAssertions：`.Should().Be(...)` / `.Should().Contain(...)`，禁止裸 `Assert.AreEqual`（xUnit 的 `Assert` 风格不采用）。
- 覆盖率目标：`Core` / `OpenAI` / `Tools` 三个项目 **≥ 80%**。
- 集成测试：必须打 `[Trait("Category", "Integration")]` 标记，且在缺少环境变量时**跳过而非失败**。

---

## 10. 提交与变更规范

- **Conventional Commits**：`feat(core): ...` / `fix(openai): ...` / `test(tools): ...` / `docs: ...` / `refactor: ...` / `chore: ...`
  - scope 用项目名（`core` / `openai` / `tools` / `mcp` / `abstractions` / `cli`）。
  - `feat`/`fix` 标题用中文，正文说明动机与影响。
- **一次提交只做一件事**：接口签名变更与实现变更**分开提交**。
- 每个 Milestone 至少一次提交，且该提交必须"可编译 + 测试通过"。
- 提交前自检清单：
  - [ ] `dotnet build` 零警告
  - [ ] `dotnet test` 全绿
  - [ ] `dotnet format --verify-no-changes` 通过
  - [ ] `bash scripts/check-coverage.sh` 覆盖率达标（Core/OpenAI/Tools ≥ 80%）
  - [ ] `bash scripts/check-secrets.sh` 未发现疑似密钥
  - [ ] 无密钥/无 `.DS_Store`/无 `bin`/`obj` 入库
  - [ ] 本次新增的 TODO/FIXME 均带责任人与 issue 链接
- 进度同步：完成一个 Milestone 后更新 `docs/DEVELOPMENT_PLAN.md` 的执行清单勾选状态。

---

## 11. 反模式清单（见到即改）

| 反模式 | 正确做法 |
|---|---|
| `Core` 里 `if (model is OpenAiChatModel)` | 用 `IChatModel` 端口 + `IModelProvider` 能力声明 |
| 循环里直接写 `switch (mode)` | 策略模式：`IReasoningStrategy` 多态 |
| `ToolCall.Arguments` 存 `JsonElement` 往返 | 存原始 `ArgumentsJson` 字符串 |
| 工具异常直接冒泡终止 Agent | 转错误 Observation 回喂模型 |
| `catch (Exception) { }` | 分类捕获 + 明确处理或冒泡 |
| 集合属性暴露 `List<T>` | 暴露 `IReadOnlyList<T>` |
| 在 `Abstractions` 引入 `HttpClient` | 端口接口只留抽象 |
| 把 API Key 写进 `appsettings.json` 提交 | 环境变量注入 |
| 流式下拿半截 `arguments` 就执行工具 | 按 `index` 聚合完整后再执行 |
| 一个类塞 500 行混杂多个职责 | 按职责拆分 + 单一职责 |
| 注释复述代码（`// 调用工具`） | 注释描述职责与约束 |
| `// TODO: 优化` 无责任人 | `// TODO(责任人): 具体动作 [#issue]` |
| 注释掉的死代码留在仓库 | 删除；历史交给 Git |
| 过期注释与代码行为不一致 | 改代码同步改注释；过期注释比没注释更糟 |
| 依赖具体实现而非接口 | 依赖 `Abstractions` 中的端口 |
| 业务代码里解析容器取依赖 | 构造函数注入；只有组合根解析容器 |
| 多实现端口直接解析接口，当作当前实现 | 依赖工厂，由工厂按配置挑选 |
| 把登记方法当成实例构造方式 | 登记方法决定登记几次、宿主能否覆盖；实例由实现类型或工厂委托构造 |
| 用会调用公开构造函数的登记，去登记该构造函数拿不到依赖的实现 | 构造函数能注入全部依赖时用实现类型；否则用工厂委托 |
| 单例捕获请求作用域对象 | 跨请求状态用单例；绑定本次请求的实例用请求作用域 |

---

## 12. 扩展点索引（新增能力挂哪里）

| 需求 | 挂载点 | 文件 |
|---|---|---|
| 新的模型协议 | `IModelProvider` / `IChatModel` | 新建 `src/ReActAgent.<Vendor>/` |
| 新的工具 | `ITool` + `ToolRegistry` | `src/ReActAgent.Tools/BuiltIn/` |
| 新的工具来源（MCP/自定义） | `IToolRegistry` + `CompositeToolRegistry` | `src/ReActAgent.Mcp/` |
| 新的 ReAct 推理方式 | `IReasoningStrategy`（声明 `Mode`）+ `IReasoningStrategyFactory` | `src/ReActAgent.Core/Reasoning/` |
| 新的终止条件 | `ITerminationStrategy` | `src/ReActAgent.Core/Termination/` |
| 新的重试/熔断策略 | `IRetryPolicy` | `src/ReActAgent.Core/Resilience/` |
| 新的会话存储 | `ISessionStore`（声明 `Mode`），全部登记为 `ISessionStore`；`ISessionStoreFactory` 按 `SessionStorageMode` 挑选 | `src/ReActAgent.Core/Sessions/` |
| 新的追踪输出 | `ITraceSink` / `ITraceSinkContributor`（声明 `IsEnabled`） | `src/ReActAgent.Abstractions/ITraceSink.cs` |
| 新的请求级追踪输出 | `IRequestTraceSink`（`Attach` / `Detach`） | `src/ReActAgent.Abstractions/IRequestTraceSink.cs` |
| 新的提示词模板 | `IPromptBuilder` | `src/ReActAgent.Abstractions/IPromptBuilder.cs` |
| 新的 Agent 范式（规划、多智能体等） | `AgentBase` | `src/ReActAgent.Core/AgentBase.cs` |
| 新的技能来源 | `ISkillProvider` | `src/ReActAgent.Tools/Skills/` |
| 新的智能体灵魂（人设） | `ISoulProvider` | `src/ReActAgent.Core/Soul/` |
| 新的生命周期拦截点 | `IAgentHooks` | `src/ReActAgent.Abstractions/IAgentHooks.cs` |
| 新的危险操作审批 | `IConfirmationProvider` + `IToolRiskMetadata` | `src/ReActAgent.Abstractions/` |
| 新的输入/输出护栏 | `IInputGuardrail` / `IOutputGuardrail` | `src/ReActAgent.Abstractions/` |
| 新的上下文裁剪口径 | `TokenEstimator` + `ContextTrimmer` | `src/ReActAgent.Core/Sessions/` |
| 新的临时观测（不进会话历史） | `ITransientObservationTool` | `src/ReActAgent.Abstractions/` |
| 新的挂起/恢复语义 | `AgentSessionState` / `AgentRunState` / `AgentSession.PendingToolCall` | `src/ReActAgent.Abstractions/Models/` |
| 新的多代理编排 | `IWorkflow` + `Sequential` / `Concurrent` / `Conditional` | `src/ReActAgent.Core/Workflows/` |
| 新的服务化宿主 | `Program` 装配 + `AddReActHttpApi` / `MapReActHttpApi` | `src/ReActAgent.Hosting/` |
| 新的能力装配项 | `HostExtensions.AddReActHostServicesAsync` + `HostServiceOptions` | `src/ReActAgent.Hosting.Shared/` |
| 新的 HTTP 端点 | Controller + DTO（`[ApiController]` + 特性路由，**禁用 Minimal API**） | `src/ReActAgent.HttpApi/Controllers/` |
| 新的长时任务 | `IJobRegistry` + `get_job_status` | `src/ReActAgent.Abstractions/`、`src/ReActAgent.Core/` |
| 新的工具授权粒度 | `IToolGrantStore` | `src/ReActAgent.Core/Execution/IToolGrantStore.cs` |
| 新的工具调用判定策略 | `IToolCallGuard` | `src/ReActAgent.Abstractions/IToolCallGuard.cs` |
| 新的上下文压缩方式 | `IMessageSummarizer` | `src/ReActAgent.Abstractions/IMessageSummarizer.cs` |
| 新的向量化来源 | `IEmbeddingModel` | `src/ReActAgent.Abstractions/IEmbeddingModel.cs` |

---

## 13. 参考文档

| 文档 | 内容 |
|---|---|
| `docs/DEVELOPMENT_PLAN.md` | 路线图、架构设计、里程碑、验收标准、风险表 |
| `docs/DEVELOPMENT_PLAN-STATUS.md` | 执行进度、与原计划的差异、过程中修复的缺陷、已知限制 |
| `docs/REMEDIATION_PLAN.md` | 遗留问题的逐项修复计划与执行记录 |
| `docs/DI_REFACTOR_AUDIT.md` | 依赖注入审计与分阶段改造记录（服务装配、工厂化、组合根收口） |
| `docs/SKILL_DESIGN.md` | 技能注入与使用的设计方案 |
| `docs/SKILL_IMPLEMENTATION_PLAN.md` | 技能支持的实施任务计划 |
| `docs/MCP_SDK_REFACTOR_PLAN.md` | MCP 接入官方 SDK 的实施计划 |
| `docs/ACCEPTANCE_CHECKLIST.md` | 验收清单（可执行命令） |
| `docs/ARCHITECTURE.md` | 分层详解与数据流 |
| `docs/ARCHITECTURE_DIAGRAM.md` | 系统架构图（Mermaid），与 ARCHITECTURE.md 配套 |
| `docs/USAGE.md` | 配置项、CLI 用法、工具清单、服务商配置 |
| `docs/CURRENT_MUST_HAVE_SCOPE.md` | 当前阶段必须具备的能力与明确推后的能力 |
| `docs/IMPLEMENTATION_PLAN_CURRENT_SCOPE.md` | 必须能力的落地任务计划（改动文件、风险、最小安全方案） |
| `docs/GAP_ANALYSIS_AND_ROADMAP.md` | 与主流框架的能力差距调研与原始补齐路线 |
| `docs/OPTIMIZATION_PLAN.md` | 优化计划（逐项任务、改法与验收口径） |
| `docs/TRACE_SOURCE_PLAN.md` | 轨迹来源标注方案（子代理轨迹接入、契约变更与任务分解） |

---

**规范维护**：本文件随架构演进更新。任何规范变更必须（1）在本文件留痕修改原因，（2）同步 `docs/DEVELOPMENT_PLAN.md` 中受影响章节。

### 规范变更记录

| 日期 | 变更 | 原因 |
|---|---|---|
| 2026-12 | 修正 4.7：登记方法与实例构造分开写。`Add`、`TryAdd`、`TryAddEnumerable` 和键控登记各自解决登记次数、宿主覆盖和多实现共存；实例由实现类型或工厂委托构造。`TryAddEnumerable` 不是多实现登记的前提 | 上一版把 `TryAddEnumerable` 写成了登记会话存储的固定做法。它只是避免同一实现登记两次的一种方法。会话存储的问题在于登记走了公开构造函数，该构造函数拿不到共享会话表、文件锁、摘要器和请求轨迹；换成同样走实现类型的 `Add`，结果不变 |
| 2026-12 | 新增 4.7：后续服务一律构造注入。多实现端口全部登记候选，使用方依赖工厂按配置挑选；生效实现不回登同一端口。公开构造函数拿不到共享状态、可选协作者或请求作用域依赖时，不用 `TryAddEnumerable` 走公开构造函数 | 会话存储接入工厂时，直接解析 `ISessionStore` 拿到的是最后一个候选；按具体类型跳过登记会挡住新增存储；`TryAddEnumerable` 会调用公开构造函数，丢掉跨请求的会话表、文件锁、压缩和请求轨迹 |
| 2026-12 | 智能体、会话级授权记录与命令行改为通过 `ISessionStoreFactory.Create()` 取会话存储；每一种候选实现都登记为 `ISessionStore`，工厂按 `SessionStorageMode` 挑选，生效的存储不另外登记（**公开签名变更**：`AgentBase` / `ReActAgent` 与 `SessionMetadataGrantStore` 的构造参数由 `ISessionStore` 改为 `ISessionStoreFactory`） | 工厂已按配置挑选存储，但原先没有调用方：直接解析 `ISessionStore` 拿到的是最后一个候选，与 `Storage` 配置无关。候选全部登记后，新增一种存储只需实现接口、声明存储方式并登记，不必改工厂 |
| 2026-12 | 会话压缩从 `SummarizingSessionStore` 装饰器收进 `SessionStoreBase`；`FileSystemSessionStore` 与 `InMemorySessionStore` 继承该基类，按 `SummarizeAfterMessages` 决定是否压缩。默认存储实例改为请求作用域，会话表与文件锁条带保持单例；`SessionStoreFactory` 只按存储方式挑选，不再包装装饰器（**公开签名变更**：工厂构造函数只接收候选实现） | 装饰器把压缩放在存储之外，默认实现各自重复同一套阈值判断；摘要事件仍要进入本次请求的轨迹出口，所以存储实例绑定请求作用域，而会话内容必须跨请求保留 |
| 2026-12 | 收口工具执行与模型提供方端口：`IToolExecutor` 的两个 `ExecuteAsync` 合并为一个，`sessionId` 可选；`IToolCallGuard` 删除 `NotifyAfterToolCallAsync`，工具成功执行后由 `ToolExecutor` 直接调用 `IAgentHooks.OnAfterToolCallAsync`，`ToolExecutor` 构造函数在 `guard` 之后新增可选参数 `hooks`；`IModelProvider` 删除无人读取的 `Name` 与 `SupportsStreaming`，保留 `SupportsNativeToolCalls`（**公开契约变更**） | 无会话的执行重载只是把会话标识传成空；事后通知不是判定，挂在判定接口上名不副实；两个模型能力位在生产代码里没有读取方，流式能力由 `IChatModel.StreamAsync` 表达 |
| 2026-12 | 移除子代理实现：删除 `ISubAgentRegistry`、`SubAgentInfo`、`ISharedToolRegistry`、`SubAgentFactory`、`SubAgents` 配置、`delegate_to_agent` / `handoff_to_agent`，以及只为转交存在的 `ToolResult.HandoffTarget`、`AgentResult.HandoffTarget`、`TerminationReason.Handoff`（**公开契约变更**）。工具来源改为直接实现 `ISubToolRegistry`。保留 `AgentName` 轨迹归属与 `Core/Workflows` 编排 | 系统暂时不做子代理，相关装配、工具与转交链路不再有调用方 |
| 2026-12 | 端口注册语义统一为“先注册者胜出”：Hosting 的 `IChatModel` / `ITraceSink` / `IPromptBuilder` / `IToolRegistry` 由 `Replace` 改为 `TryAdd` 并调整登记顺序，OpenAI 的 `IModelProvider` / `IChatModel` / `IEmbeddingModel` 由 `AddSingleton` 改为 `TryAddSingleton`（**公开行为变更**） | `Replace` 删掉的是第一个匹配 `ServiceType` 的描述符，而引擎层用 `TryAdd` 登记默认实现：宿主先注册时那份默认实现根本不在容器里，`Replace` 唯一能删掉的就是宿主自己注册的实现——表现为“配置写了却不生效”，且没有任何报错。改为 `TryAdd` 并让装配层的增强实现先于引擎层登记后：宿主注册则宿主胜出，未注册则增强实现落位，每个端口只剩一个描述符 |
| 2026-12 | Core DI 中 `IRetryPolicy`、`ISessionStoreFactory`、`ISessionStore`、`IToolGrantStore`、`IToolCallGuard` 由单例改为请求作用域；`ExponentialBackoffRetryPolicy` 与 `SessionStoreFactory` 构造函数尾部新增可选参数 `requestTrace`（**公开签名变更**）；会话存储的底层实现保持单例 | 重试与会话摘要原先由单例协作者写入全局轨迹，请求级出口（如 SSE）看不到这两类事件：一次慢调用里其实重试了多次、会话被压缩这一事实都无从察觉。这两个协作者改为绑定本次请求的出口后，事件既能进请求级出口，又由该出口转发到全局轨迹，全局既不漏记也不重复记录。会话存储的底层实现必须保持单例——会话内容跨请求保留，作用域内只多一层摘要装饰器。连带调整授权记录与工具调用判定器：后者依赖前者，单例会捕获作用域对象 |
| 2026-12 | Core 的 `ISubAgentRegistry`、Tools 的委派与转交工具及其注册表、Hosting 的子代理工厂与组合工具注册表、Core 的 `IToolExecutor` 均由单例改为请求作用域；`SubAgentFactory`（internal）构造函数尾部新增可选参数 `requestTrace`；CLI 与相关测试改为在显式作用域内解析这些服务 | 子代理的事件此前只落进全局轨迹，请求级 SSE 通道里看不到子代理做了什么。根因是生命周期而非接线：请求级出口是请求作用域对象，单例的子代理工厂拿不到它；`IHttpContextAccessor` 不可用（Tools/Core 不依赖 ASP.NET，CLI 与 Eval 没有 HttpContext），`AsyncLocal` 与静态状态被规范禁止，改 `ITool.ExecuteAsync` 签名则波及全部工具。把作用域延伸到委派链上，子代理工厂才能注入请求级出口。内置工具、技能工具与 MCP 来源保持单例：作用域可以依赖单例，反之不行 |
| 2026-12 | Abstractions 新增端口 `IRequestTraceSink`（请求级轨迹出口，继承 `ITraceSink`）；Core 新增 `RequestScopeTraceSink`（请求作用域，转发全局 + 挂载请求级出口）；`AgentBase` / `ReActAgent` 构造函数尾部新增可选参数 `requestTrace`（**公开签名变更**）；Core DI 中 `IAgent` 由单例改为请求作用域，`IRequestTraceSink` 注册为请求作用域；CLI 与 Eval 改为在显式作用域内解析 `IAgent` | 重构把"按请求创建 Agent"换成容器单例后，请求级出口无处安放：模型增量只流向全局轨迹，`POST /chat/stream` 拿不到增量，只能等整轮跑完写一帧 `done`。全局 `ITraceSink` 跨请求共享，承载不了"随请求创建、随请求结束"的 SSE 通道——写进去会让并发请求的事件互相串台。请求级出口必须是请求作用域对象，因此 `IAgent` 也必须是请求作用域：单例会把作用域对象捕获在根容器里（Development 下 `ValidateScopes=true` 直接报错）。挂载语义定为"转发不是替换"：全局轨迹照常收到事件与增量，不因引入请求级出口而丢数据 |
| 2026-12 | 新增实现层项目 `src/ReActAgent.HttpApi`（HTTP API 层：Controller / DTO / SSE / Swagger，依赖 Core + Abstractions）；`src/ReActAgent.Hosting` 退化为纯宿主（只装配与启动）；端点从 Minimal API 改为 `[ApiController]` + 特性路由；新增 `Swashbuckle.AspNetCore`（MIT）为唯一新增第三方包；AGENTS.md §3 明确"宿主是组合根，允许依赖实现层，实现层之间仍禁止互相引用" | 宿主与 API 层混在一个包里时，端点定义、DTO 与装配入口互相缠绕，宿主无法被复用为纯组合根；Minimal API 的委托式端点也难以挂出规范的 OpenAPI 描述。拆层后：HTTP 契约集中在 `HttpApi`，宿主只回答"用什么模型、什么工具、怎么启动"。Swagger 引入第三方包是必要代价——内置 `Microsoft.AspNetCore.OpenApi` 只产出文档，不含 UI |
| 2026-12 | Abstractions 的 `TraceEvent` 与 `AgentStep` 各新增可选的 `AgentName`（**公开契约变更**）；Core 的 `AgentOptions` 新增 `AgentName`，`AgentBase` 新增 `EmitStep` 并在发出口统一打标；Core 新增 `FilteringTraceSink`；`TrajectoryProjection` 的配对键改为（执行体名称，工具调用标识） | 子代理的轨迹此前完全不可见：主代理只能看到一条委派调用与最终答案，看不到子代理调了哪些工具、重试了几次、耗时在哪里——而委派恰是成本最容易失控的地方。归属必须在**产生处**打标（`AgentOptions.AgentName`），而不是在 sink 里包一层：后者只要某条装配路径漏包一层，归属就静默丢失。配对键必须含执行体名称：各代理各自可能产生 `call_1`，只按调用标识配对会跨代理串台。`ITraceSink` 接口**未改**：内容增量不参与归属（增量通道没有执行体标识，改接口签名的代价高于收益） |
| 2026-12 | Abstractions 新增 `IJobRegistry` / `JobInfo` / `JobStatus`；Core 新增 `InMemoryJobRegistry`；Tools 新增 `get_job_status`，`run_shell` 增加 `background` 参数 | 补上"Agent 跑长任务"这处缺口。长时任务以任务号跨轮次查询，登记项进程内保存 |
| 2026-12 | 新增实现层项目 `src/ReActAgent.OpenTelemetry`：手写 OTLP/HTTP + JSON 的 span 导出（`OtlpTraceSink` / `OtlpEventMapper` / `OtlpTraceOptions`），零第三方依赖 | 可观测导出需要把轨迹发到标准后端，但为一处导出引入整套 OpenTelemetry SDK 不划算：协议只用到 span 导出这一小段，手写即可。边界明确写进文档——只支持 OTLP/HTTP + JSON，不含 metrics、logs 与 gRPC |
| 2026-12 | Core 的 `ReasoningContext` 新增可选的 `Instruction`；Core 新增 `PlanAndExecuteStrategy` 与 `ReflectionStrategy`（均为 `IReasoningStrategy` 装饰器）；`AgentOptions` 新增 `EnablePlanning` / `EnableReflection` | 规划与反思以**策略装饰器**落地：主循环不感知其存在，关闭开关时行为与未开启完全一致（AGENTS.md §6.3）。指令经 `Instruction` 传达并**并入系统提示词**——在 assistant 的工具调用请求与对应工具结果之间插入任何消息都会破坏配对，因此不能用新增用户消息的方式传递 | 
| 2026-12 | Abstractions 新增 `ISubAgentRegistry` / `SubAgentInfo` / `ToolResult.HandoffTarget` / `AgentResult.HandoffTarget`；Core 新增 `Core/Workflows`（`IWorkflow` 与三种编排模式）；Tools 新增 `delegate_to_agent` 与 `handoff_to_agent` | 补上"单 Agent 只能自己扛"的短板：委派让主代理可以调用专精子代理并拿到结论，转交把后续对话整体交给对方，编排模式则把若干代理按顺序/并行/条件组织起来。委派**只允许一层**（子代理不再拥有委派工具），避免互相委派导致成本无界；转交意图走结构化字段而非内容文本 | 
| 2026-12 | Core 新增 `FallbackChatModel`（`IChatModel` 装饰器，只依赖端口）；OpenAI 层新增 `OpenAiOptions.Fallbacks` 与 `OpenAiFallbackOptions` | 单 provider 是单点故障：一次 429 或 5xx 就让整轮失败。装饰器放在 Core 而不是 OpenAI，是为了让故障转移能力对任意协议可用；OpenAI 层只负责把配置翻译成客户端实例，不引入对 Core 的反向依赖 |
| 2026-12 | Abstractions 新增 6 个端口：`IMessageSummarizer`、`IAgentHooks`（含 `NoOpAgentHooks`）、`IConfirmationProvider`、`IToolRiskMetadata`、`IEmbeddingModel`；Core 新增 `IToolGrantStore`。端口一律只放抽象，具体实现留在实现层 | 为会话持久化、上下文裁剪、结构化输出、可拦截管线、危险操作审批、成本估算与后续 RAG 铺路。端口先于实现落地，避免为了加能力回头改 `Abstractions` 的公开契约；范围与取舍见 `docs/CURRENT_MUST_HAVE_SCOPE.md` 与 `docs/IMPLEMENTATION_PLAN_CURRENT_SCOPE.md` |
| 2026-12 | Abstractions 新增 `ITransientObservationTool`（临时观测）、`AgentSessionState` / `AgentRunState` / `AgentSession.PendingToolCall` / `AgentResult.State` / `AgentResult.PendingQuestion`、异常 `UserInputRequiredException`；`IAgentHooks` 新增 `OnRewriteFinalAnswerAsync`（**接口签名变更**） | 补上三处真实缺口：技能正文长期占用上下文（改为临时观测）、模型无法主动向用户提问（新增挂起/恢复）、护栏只能拒绝不能修正（允许改写最终答案）。挂起状态属会话数据，因此 `AgentSession` 需要能记录“等待人工输入的调用”；改写范围严格限定在最终答案这一条消息——带工具调用的消息一旦被改写，配对关系即被破坏 |
| 2026-12 | Abstractions 新增端口 `IInputGuardrail` / `IOutputGuardrail` 与判定结果 `GuardrailVerdict`；Abstractions 新增异常 `GuardrailViolationException`；Core 新增 `TokenEstimator` 与 `ContextTrimmer.TrimByTokens`；Core 新增 `AgentOptions.MaxContextTokens` / `BlockedInputKeywords` / `MaxOutputChars`；最终答案统一经密钥脱敏 | 补上两项真实缺口：**最终答案未脱敏**（轨迹有脱敏，交付给用户的答案没有）与**上下文只按字符裁剪**（中文场景高估安全边际 2–3 倍）。护栏挂在 `AgentBase` 的统一入口（输入在模型调用前、输出在会话提交与轨迹发射前），命中即以明确原因终止；新增端口仍遵守“只放抽象、实现在 Core” |
| 2026-12 | 第 3 章允许 `ReActAgent.Mcp` 引入官方 `ModelContextProtocol.Core`（Apache-2.0），并禁止引入官方之外的任何 MCP 实现；第 7.4 节改为"在 `McpTransportFactory` 中映射 SDK 传输" | 自实现 JSON-RPC 2.0 无法持续跟进协议演进（版本协商、会话管理、分页、重连），且已产生"MCP HTTP 传输只取首个 SSE 事件"等已知限制。改为官方 SDK 后，`ReActAgent.Mcp` 退化为适配层，工具层与装配层的对外形状保持不变；相关实施计划见 `docs/MCP_SDK_REFACTOR_PLAN.md` |
| 2026-12 | 端口下沉：`IPromptBuilder`、`ITraceSink`、`TraceEvent`/`TraceEventType` 由 Core 移入 Abstractions，实现类留在 Core 与 Cli | "端口只放抽象层"的约定要求端口与其它端口（`IChatModel`、`ISessionStore`、`IToolRegistry`）同层；此前它们落在实现层，既不符约定，也让范式无关的执行骨架无法在契约层复用 |
| 2026-12 | Core 新增 `AgentBase`（public abstract，成员 protected），`ReActAgent` 改为继承；§5.1 的 P1 改为"注释描述当前职责与约束，不写解释性内容"并新增 P7"解释性内容不进代码注释"，§5.2/§5.4/§5.5/§5.10/§5.13 与 §11 的示例表随之同步 | 为后续扩展其它 Agent 范式提供可复用的执行骨架（任务预算、会话读写、消息装配、结果组装、轨迹发射、钩子通知、重试包装），ReActAgent 只保留范式特有的循环编排；同时收敛注释写法：设计取舍与背景叙述归入设计文档，代码注释只留当前职责与边界。P1 与 P7 是同一件事的两种表述（写法 + 禁令），因此一并改写而非只加 P7 |
| 2026-12 | Abstractions 新增端口 `ISoulProvider` 与领域模型 `AgentSoul`（智能体灵魂：名字 + 一段自由文本）；Core 新增 `Soul` 配置段与人设文件装载；人设由 **Agent 层前置注入**系统提示词，`IPromptBuilder` 签名不变 | 为智能体注入稳定人设，并让"你是谁"与"怎么做事"正交：自定义 `Agent:SystemPrompt` 时人设仍生效。注入点选在 Agent 层而非提示词装饰器，因为人设必须前置（身份先于规则）。人设刻意只保留"名字 + 一段自由文本"、人设文件逐字使用不做解析：固定字段与解析机制既冗余又限制表达力，简单的取舍更符合本项目的定位。设计与取舍见 `docs/AGENT_SOUL_DESIGN.md` |
| 2026-12 | 第 3 章新增实现层项目 `src/ReActAgent.Hosting.Shared`（宿主共用装配库）：`Cli` 与 `Hosting` 共用的能力装配（模型、工具来源、记忆、护栏、轨迹、配置段绑定、子代理）只写一份；`Cli` 与 `Hosting` 退化为"只引用 + 宿主专属逻辑"。**禁止**该包引用 `ReActAgent.HttpApi` | 两个宿主跑的是同一套 Agent 能力，装配却曾各写一份，共 9 块、约 90 行重复，且混用了 `TryAdd`（先者胜）/ `AddSingleton`（后者胜）/ `Replace`（无条件）三种覆盖语义——上一轮"MCP 配了却不生效"的根因正是其中一处顺序漂移。合并后覆盖型注册统一用 `Replace`，容器里只留一个实现。新增共用装配层需要一条独立规则：它**不得**引用 `HttpApi`——`FrameworkReference` 会经项目引用传递到运行时配置，拉进来会让只装了 .NET 运行时（无 ASP.NET Core 运行时）的机器上 `Cli` 直接起不来；HTTP API 是契约层，本就不属"能力装配" |
