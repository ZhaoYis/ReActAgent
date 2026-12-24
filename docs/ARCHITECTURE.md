# 架构说明

本文补充 `docs/DEVELOPMENT_PLAN.md` 的设计决策，说明**为什么这样分层**以及**数据如何在层间流动**。

## 1. 分层与依赖

```text
组合根：ReActAgent.Cli ───────┐
         ReActAgent.Hosting ──┼──> ReActAgent.Hosting.Shared
                              └──> ReActAgent.HttpApi（仅 Hosting）

ReActAgent.Hosting.Shared ──> Core / OpenAI / Tools / Mcp / Abstractions
ReActAgent.HttpApi ─────────> Core / Abstractions
Core / OpenAI / Tools / Mcp ─> Abstractions
```

**为什么这样分？**

- `Abstractions` 零第三方依赖，因此任何宿主（Web、控制台、Worker）都能引用它而不被拖入额外依赖。
- `Core` 不知道 HTTP 的存在，因此整个 ReAct 循环可以只用假模型做单元测试——
  仓库里 280+ 个单元测试全部离线运行。
- 协议适配独立成项目，使得"换厂商"不需要碰引擎代码。
- `HttpApi` 只依赖 `Core` 与 `Abstractions`，不引用 `OpenAI` / `Tools`：HTTP 契约与模型协议、
  工具实现彼此独立，换协议或换工具不动接口层。
- `Hosting` 只做装配与启动，不持有端点定义：部署形态可以整体替换，API 契约不受影响。
- `Hosting.Shared` 是两个宿主共用的**能力装配层**：模型、工具来源、记忆、护栏、轨迹与配置段绑定
  只写一份，宿主只提供自己的差异点（命令行覆盖、控制台渲染、人工确认、HTTP 接口）。
  它**不引用** `HttpApi`——`FrameworkReference` 会经项目引用传递到运行时配置，
  拉进来会让只装了 .NET 运行时的机器上 `Cli` 起不来。
- `Tools` 只额外引入 `YamlDotNet`（MIT、零传递依赖）用于解析技能包的 frontmatter；
  `Mcp` 只额外引入官方 MCP C# SDK 的 `ModelContextProtocol.Core`（Apache-2.0），协议细节由 SDK 承担；
  `HttpApi` 只额外引入 `Swashbuckle.AspNetCore`（MIT）生成 OpenAPI 文档与 Swagger UI。

## 2. 端口与适配器

### 会话持久化与上下文

会话存储有两个实现：`InMemorySessionStore`（进程内，默认）与 `FileSystemSessionStore`（落盘，跨进程可续接）。
两者都继承 `SessionStoreBase`，各自声明自己的存储方式（`ISessionStore.Mode`）。`SessionStoreFactory` 按配置挑选生效的存储；智能体、会话级授权记录与命令行都通过该工厂取存储，不直接解析 `ISessionStore`。
两者使用同一套裁剪规则：按**完整回合**丢弃最旧的消息，系统提示词永不裁剪——
按条数硬截断会切出"工具结果找不到对应调用请求"的非法序列。

上下文有界由三层共同保证：`ContextTrimmer` 在请求前按字符预算裁剪；
`SessionStoreBase` 在写入时按 `SummarizeAfterMessages` 把早期对话压缩为摘要（摘要内容写入轨迹以便复核）；
会话文件本身还有体积上限，超限时写入失败而不是静默丢历史。

### Agent 基类与范式扩展

`AgentBase`（`src/ReActAgent.Core/AgentBase.cs`）承载与推理范式无关的执行骨架，
`ReActAgent` 继承它并只实现范式特有部分（推理循环、终止判定、工具执行）。

| 基类提供 | 职责 |
|---|---|
| `ExecuteTaskAsync` | 任务模板：建立时间预算、装配消息、调用范式实现、把预算到期映射为 `AgentTimeoutException` |
| `PrepareScopeAsync` / `CommitSessionAsync` | 会话装载、消息装配与追加提交 |
| `AppendMessage` | 消息追加入口：派生类不直接改动基类持有的集合 |
| `ComposeSystemPrompt` | 人设前置到基础提示词之前 |
| `TrimContext` | 按字符预算裁剪送往模型的视图 |
| `BuildResult` | 组装结果与费用估算 |
| `EmitEvent` / `SafeNotifyAsync` | 轨迹发射与钩子调用（异常不影响主流程） |
| `ExecuteWithRetryAsync` | 可重试故障上重试，失败时记录错误事件并上抛 |

扩展新范式时继承 `AgentBase`，在其 `RunAsync` / `ResumeAsync` 中调用 `ExecuteTaskAsync`，
范式特有逻辑放在传入的执行委托里。

### 危险操作的门禁

工具调用在真正执行前要过两道门：`ToolCallGuard` 先问宿主钩子（`IAgentHooks`）是否否决，
再按工具自报的风险等级决定是否需要人工确认（`IConfirmationProvider`）。
未声明风险等级的工具按有副作用处理；没有确认器时一律拒绝；
会话内已授权的工具（`IToolGrantStore`）跳过重复确认。



| 端口（Abstractions） | 适配器 | 说明 |
|---|---|---|
| `IChatModel` | `OpenAiChatModel` | 屏蔽协议差异 |
| `IModelProvider` | `OpenAiModelProvider` | 声明是否支持原生工具调用，并按调用画像创建模型客户端 |
| `ITool` | 内置工具 / `McpTool` | 工具统一抽象 |
| `IToolRegistry` | `ToolRegistry` / `McpToolRegistry` / `CompositeToolRegistry` | 工具来源可组合 |
| `ISessionStore` | `InMemorySessionStore` / `FileSystemSessionStore` | 会话持久化；由 `ISessionStoreFactory` 按配置挑选 |
| `ISessionStoreFactory` | `SessionStoreFactory` | 按 `SessionOptions.Storage` 从候选实现中取出存储 |
| `ISkillProvider` | `FileSystemSkillProvider` / `EmptySkillProvider` | 技能来源 |
| `ITraceSink` | `ConsoleRenderer`(Cli) / `JsonlTraceSink` / `MemoryTraceSink` / `CompositeTraceSink` | 轨迹输出 |
| `IRequestTraceSink` | `RequestScopeTraceSink` | 请求级轨迹出口：全局轨迹之上再挂一个只对本次请求有效的出口 |

### MCP 适配层

MCP 协议由官方 SDK（`ModelContextProtocol.Core` 2.4.0）实现，本项目只保留适配层：

| 组件 | 职责 |
|---|---|
| `IMcpClientFactory` / `SdkMcpClientFactory` | 客户端创建入口；公开可插拔，宿主可接管创建过程 |
| `SdkMcpTransportFactory` | 把 `McpServerOptions` 映射为 SDK 传输：`StdioClientTransport` / `HttpClientTransport`（自动探测、SSE 回退、会话恢复、附加头、OAuth） |
| `McpTransportMode` | 传输方式枚举，取代散落各处的字符串分支 |
| `McpClient` | 封装 SDK 客户端：握手、列工具、调工具；把 SDK 异常映射为 `McpException` |
| `McpContentExtractor` | 把 SDK 的多态内容块（文本/图片/音频/嵌入资源）转换为文本观测 |
| `McpToolRegistry : IToolRegistry` | 把远端工具映射为 `ITool`，与内置工具在 Agent 侧完全等价 |

设计约束：SDK 类型不越过 `ReActAgent.Mcp` 的边界（对外只暴露 `McpClient` 与
`IMcpClientFactory`）；参数一律以 `JsonElement` 承载，避免 JSON→CLR 对象→JSON
往返造成数值精度丢失；地址只允许 `http`/`https`，非法配置转为 `McpException`
以便逐服务器降级。

### 轨迹的双通道模型

轨迹由两条并行通道组成，职责不同：

| 通道 | 接口 | 内容 | 消费方 |
|---|---|---|---|
| 步骤通道 | `ITraceSink.OnStep` | 阶段视图：思考、行动、观测、结论 | 人读的实时输出 |
| 事件通道 | `ITraceSink.OnEvent` | 链路视图：轮次边界、模型调用跨度、工具调用配对、重试、结构化错误 | 落盘、时间轴、离线分析 |

事件通道用 C# 默认接口方法扩展，未实现该方法的输出目标仍可编译并正常工作。

事件经 `TrajectoryProjection` 投影成 `TrajectorySegment`（时间线片段），
再由宿主（当前为 CLI）渲染成时间轴。投影是纯函数，不依赖时间、不修改输入。

### 请求级轨迹出口

全局 `ITraceSink` 跨请求共享，无法承载“只对本次请求才有意义”的出口——SSE 通道就是典型：
它随请求创建、随请求结束，若写进全局轨迹，多个请求的事件会互相串台。

`IRequestTraceSink`（实现 `RequestScopeTraceSink`）按请求作用域存在，承担两件事：

- **转发到全局出口**：全局轨迹照常收到事件与增量，不因引入请求级出口而丢数据；
- **挂载一个请求级出口**：宿主在请求开始时 `Attach`，结束时 `Detach`，挂载是转发不是替换。

智能体绑定该出口后，`IAgent` 必须是请求作用域对象：单例会把作用域对象捕获在根容器里。
`AgentBase` 的轨迹取值为“请求级出口优先，全局出口兜底”，两者同时存在时不会重复写入。

组合工具注册表与工具执行器同样是请求作用域对象。单例拿不到请求作用域的出口。
内置工具、技能工具与 MCP 来源保持单例——作用域可以依赖单例，反之不行。

重试与会话摘要原先由单例协作者写入全局轨迹，请求级出口同样看不到它们。
两者因此也改为请求作用域对象，并绑定本次请求的出口：重试策略、会话存储工厂、
候选会话存储、会话级授权记录、工具调用判定器。
会话内容与文件锁条带仍是单例——会话内容跨请求保留；存储实例本身是请求作用域对象，摘要事件写入本次请求的轨迹出口。
每一种候选存储都登记为 `ISessionStore`，工厂按 `SessionStorageMode` 挑选。生效的存储不另外登记：再登记会让工厂枚举到自己。使用方解析 `ISessionStoreFactory` 并调用 `Create()`。新增存储只需实现 `ISessionStore`、声明存储方式并登记，不必改工厂。

### 服务注册的口径

**先注册者胜出.** 端口一律用 `TryAdd` 登记，宿主自行注册的实现优先；
宿主未注册时，装配层登记的增强实现先于引擎层的默认实现落位。
每个端口最终只有一个描述符——不留“最后一个描述符胜出”这种隐式规则。

**同一端口在不同宿主下作用域可能不同.** 判断“是否捕获作用域对象”之前，
必须先确认走的是哪条装配路径：

| 端口 | 仅装 `ReActAgent.Tools`（如 Eval） | 装 `ReActAgent.Hosting.Shared`（Cli、Hosting） |
|---|---|---|
| `IToolRegistry` | 单例 `ToolRegistry` | 请求作用域 `CompositeToolRegistry` |

`IToolExecutor` 在两种宿主下都是请求作用域，依赖单例注册表是合法的。

**CLI 只有一个作用域.** `Cli/Program.cs` 在构建容器后立即 `CreateScope()`，
整个交互会话共用这一个作用域：`IAgent`、`IToolExecutor`、`CompositeToolRegistry`
在进程存活期内各一份。
交互式多轮之间复用同一个智能体实例，`ConsoleRenderer.Reset()` 为此存在。

**进程级状态.** 内存会话存储、文件会话存储、后台任务登记表在进程存活期内持有数据，
均有上限或过期清理；进程重启即丢，与 `SessionOptions.Storage` 的取值相关。

### 多执行体的轨迹归属

多个执行体的记录进入同一条流时，归属由记录自带：
`TraceEvent` 与 `AgentStep` 各有一个可选的 `AgentName`，
由 `AgentOptions.AgentName` 决定，在 `AgentBase` 的统一发出口打标。

- **在产生处打标，而不是在 sink 里包一层**：后者只要某条装配路径漏包一层，归属就静默丢失；
- **配对键是（执行体名称，工具调用标识）**：各执行体各自可能产生 `call_1`，只按调用标识配对会串台；
- **控制台的流式缓冲与轮次状态按执行体分桶**：否则一个执行体的收尾会清掉另一个的流式缓冲，
  答案会被重复打印；
- **内容增量不参与归属**：增量通道没有执行体标识，改 `ITraceSink` 签名的代价高于收益。

计时一律使用单调时钟（`Stopwatch`），墙钟时间只用于落盘时间戳与跨进程对齐；
测不到的指标（如非流式调用的首字延迟）留空而不是估算。

**关键点：主循环里没有 `if (mode == ...)`。**
模式差异被封装在 `IReasoningStrategy` 的两个实现里，
新增第三种推理方式只需实现该接口并注册，主循环零改动。

## 3. ReAct 循环的数据流

```
用户输入
  │
  ├─ messages = [system(提示词), ...会话历史, user(输入)]
  │
  └─ for iteration < MaxIterations:
        │
        ├─ IReasoningStrategy.NextStepAsync(context)
        │    ├─ NativeToolCall：调用模型 → 有 tool_calls ? Action : FinalAnswer
        │    └─ Textual：        调用模型 → 解析 Thought/Action/Final Answer
        │
        ├─ FinalAnswer → 追加 assistant 消息 → 返回 AgentResult
        │
        ├─ Unknown（协议解析失败）→ 回填格式纠正提示 → 继续
        │
        └─ Action
             ├─ ToolExecutor 并发执行（同轮多工具并行）
             ├─ 异常/超时/不存在 → ToolResult(IsError=true)  ← 不中断
             └─ 结果以 role=tool 消息回填
```

### 3.1 为什么错误要变成观测

工具失败时抛异常会直接终止 Agent，模型也就失去了自我纠正的机会。
把错误包装成"错误观测"回喂，模型能读到错误原因并调整参数重试——
这正是 ReAct 范式的自我纠正机制，也是本实现与"脚本化工作流"的关键区别。

### 3.2 流式下的 tool_call 聚合

OpenAI 流式协议会把一次工具调用拆成多个分片：

```
delta.tool_calls[] 按 index 聚合成同一次调用：
  id            → 首个分片携带，后续分片为 null
  function.name → 首个分片携带
  function.arguments → 多个分片增量拼接（不是覆盖！）
```

`ToolCallAccumulator` 负责这件事。**参数未聚合完整就执行工具会拿到半截 JSON**，
这是流式 ReAct 最容易出错的地方，因此单独抽出并配套了专门的单元测试。

### 3.3 重试的边界

| 层 | 是否重试 | 原因 |
|---|---|---|
| HTTP 调用 | 否 | `OpenAiChatModel` 只负责把故障转成 `ModelInvocationException` |
| 模型调用 | 是 | `ExponentialBackoffRetryPolicy` 只对 429/5xx/网络故障重试 |

**一旦已经向调用方吐出过内容增量，就不再重试**——
重试会让同一段文本被渲染两次，比直接失败更难理解。

### 3.4 技能的渐进式披露

技能是一份写给模型的操作说明（`SKILL.md`）。它采用**渐进式披露**：

```
系统提示词：只放技能的 name + description（几十个字）
     ↓ 模型判断某个技能适用
load_skill(name) → 工具观测返回技能正文（数千 token）
     ↓
模型按正文行动
```

这样做的原因是：一次性把全部技能正文塞进系统提示词，会让每轮上下文随技能数线性膨胀，
而多数任务只会用到一两个技能。

**为什么技能能力不需要改主循环**：`load_skill` 就是一个普通工具，
"读取说明"走的是"工具 → 观测 → 下一轮"的既有通路。

### 3.5 人设的注入位置

人设（"你是谁"）与技能（"这件事怎么做"）是两件事。
人设在系统提示词的**最前面**，因此它的注入位置是刻意选择的：

```
ISoulProvider.Current() → AgentSoul?（装载时已按上限截断）→ 人设段
                                                             │
SystemPrompt ?? IPromptBuilder.BuildSystemPrompt(tools) → 基础提示词 ┤
                                                             ▼
                                   ChatMessage.System(人设段 + "\n\n" + 基础提示词)
```

三个关键取舍：

| 取舍 | 选择 | 理由 |
|---|---|---|
| 注入位置 | **Agent 层**（`ReActAgent`），不做提示词装饰器 | 人设必须**前置**（身份先于规则）；装饰器只能在尾部追加 |
| 与 `Agent:SystemPrompt` 的关系 | **正交**：自定义基础提示词时人设仍生效 | 否则会出现"配了人设却毫无变化"的静默失败 |
| 与 `IPromptBuilder` 的关系 | 构建器**不感知**人设，签名零变更 | 单一注入点，杜绝"两段人设"或顺序歧义 |

人设只有"名字 + 一段自由文本"两项，来源优先级为：人设文件 > 内联描述 > 内置人设；
文件内容逐字使用，不做解析。未启用时提示词与引入人设之前逐字节相同。

## 4. 双模式对照

| 维度 | NativeToolCall | Textual |
|---|---|---|
| 工具传递 | 协议的 `tools` 字段 | 写进系统提示词 |
| Action 来源 | `tool_calls` 数组 | 文本正则解析 |
| Observation 回填 | `role=tool` + `tool_call_id` | 追加 `Observation:` 到上下文 |
| 并行调用 | 协议原生支持 | 需自行拆分 |
| 参数可靠性 | 高（结构化） | 依赖容错解析 |

文本模式的解析器必须容忍脏输出：大小写、多余空行、```json``` 代码块包裹、
JSON/纯文本/数字三种 `Action Input`、单条回复多个 `Action:`。

## 5. 安全边界

| 风险 | 防线 |
|---|---|
| 路径穿越 | 先 `Path.GetFullPath` 规范化再校验前缀；解析符号链接链后二次校验 |
| 网络越权 | 域名白名单 + 仅 http/https + 方法白名单 + 超时 + 响应截断 |
| 命令注入 | Shell 默认关闭 + 命令黑名单 + 拆分参数数组直接启动（不过 shell） |
| 密钥泄漏 | 只走环境变量；不写入日志/轨迹/异常信息；提交前用 `scripts/check-secrets.sh` 扫描 |
| 上下文膨胀 | 工具输出按 `MaxToolOutputChars` 截断；技能只注入元数据、正文按需加载；请求前按"完整回合"裁剪历史，必要时滚动摘要 |
| 危险操作被模型擅自执行 | 工具自报风险等级（`IToolRiskMetadata`）；有副作用的工具执行前需人工确认（`IConfirmationProvider`），默认拒绝；确认可按会话授权 |
| 会话落盘泄漏 | 会话文件名由标识摘要派生；Unix 下目录 `0700`、文件 `0600`；密钥只走环境变量 |
| 技能提示词注入 | 技能默认关闭；只从显式目录加载；清单为符号链接即拒绝；`load_skill` 只接受技能名不接受路径 |

## 6. 扩展点

| 需求 | 做法 |
|---|---|
| 新模型协议 | 新建 `src/ReActAgent.<Vendor>/`，实现 `IChatModel` + `IModelProvider` |
| 新工具来源 | 实现 `IToolRegistry`，用 `CompositeToolRegistry` 合并 |
| 新推理方式 | 实现 `IReasoningStrategy` 并声明自己的 `Mode`，在容器里登记为 `IReasoningStrategy`；`ReasoningStrategyFactory` 据此挑选 |
| 新 Agent 范式 | 继承 `AgentBase`，在其 `RunAsync` / `ResumeAsync` 中调用 `ExecuteTaskAsync` |
| 新终止条件 | 实现 `ITerminationStrategy`，加入 `CompositeTerminationStrategy` |
| 持久化会话 | 实现 `ISessionStore` 并声明 `SessionStorageMode`，登记为 `ISessionStore`；已有候选保持登记，`SessionStoreFactory` 按配置挑选，使用方通过工厂取存储 |
| 新技能来源 | 实现 `ISkillProvider`，替换 `FileSystemSkillProvider` |
| 外部观测平台 | 实现 `ITraceSink`，如 Langfuse / OpenTelemetry |
| 流程拦截与审批 | 实现 `IAgentHooks`（观察/拒绝）与 `IConfirmationProvider`（人工确认），在 `ToolCallGuard` 处生效 |
| 会话压缩 | 实现 `IMessageSummarizer`，由 `SessionStoreBase` 在写入时按 `SummarizeAfterMessages` 调用 |
| 向量化 | 实现 `IEmbeddingModel`（只做"文本→向量"，不含检索） |
