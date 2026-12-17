# 系统架构图

本文用 Mermaid 给出当前实现的完整架构视图，与 `docs/ARCHITECTURE.md`（分层理由与数据流说明）配套：
**ARCHITECTURE.md = 为什么这样分层**，**本文 = 系统长什么样**。

图中的类名与文件路径均对应仓库真实代码，未落地的能力不画进图里。

---

## 1. 全景分层图

依赖方向自上而下，`Abstractions` 位于最底层且零第三方依赖。

```mermaid
flowchart TB
    subgraph CLI["ReActAgent.Cli — 演示宿主"]
        Prog["Program<br/>配置装配 / 生命周期"]
        Cmd["CommandLineOptions<br/>命令行解析"]
        CR["ConsoleRenderer<br/>: ITraceSink"]
        CTR["ConsoleTimelineRenderer<br/>轨迹时间轴渲染"]
        CCP["ConsoleConfirmationProvider<br/>: IConfirmationProvider"]
    end

    subgraph HOSTING["ReActAgent.Hosting — 服务宿主"]
        HPROG["Program<br/>进程装配与启动"]
    end

    subgraph HTTPAPI["ReActAgent.HttpApi — HTTP API 层"]
        CHAT["ChatController<br/>POST /chat · POST /chat/stream"]
        HEALTH["HealthController<br/>GET /health"]
        DTOAPI["请求/响应契约<br/>ChatRequestDto / ChatResponseDto"]
        SSF["SseEventFormatter<br/>轨迹/增量 → SSE 帧"]
        STS["SseTraceSink<br/>轨迹回调 → SSE 通道"]
        SWG["Swagger 文档与 UI<br/>默认关闭"]
    end

    subgraph MCP["ReActAgent.Mcp — MCP 适配层（官方 SDK）"]
        MC["McpClient<br/>握手 / 列工具 / 调工具"]
        MCF["SdkMcpClientFactory<br/>: IMcpClientFactory"]
        MTF["SdkMcpTransportFactory<br/>stdio / http / sse / streamable-http"]
        MTR["McpToolRegistry<br/>: IToolRegistry"]
        MT["McpTool<br/>: ITool"]
        MCE["McpContentExtractor<br/>内容块 → 文本观测"]
    end

    subgraph TOOLS["ReActAgent.Tools — 工具层"]
        CRG["CompositeToolRegistry<br/>: IToolRegistry"]
        TR["ToolRegistry<br/>: IToolRegistry"]
        STR["SkillToolRegistry<br/>: IToolRegistry"]
        FSP["FileSystemSkillProvider<br/>: ISkillProvider"]
        LSP["LoadSkillTool<br/>: ITool"]
        TS["./ToolSchemaFactory<br/>JSON Schema 生成"]
        BUILTIN["内置工具<br/>calculator / current_time / read_file<br/>write_file / list_directory / http_request / run_shell"]
        PS["PathSafety / SandboxPathResolver<br/>路径规范化与沙箱校验"]
    end

    subgraph CORE["ReActAgent.Core — 引擎层"]
        AGT["ReActAgent : AgentBase<br/>ReAct 循环编排"]
        AB["AgentBase<br/>预算 / 会话 / 消息装配 / 结果组装"]
        ABLD["AgentBuilder : IAgentBuilder<br/>按协作者组装 Agent"]
        RS["推理策略<br/>NativeToolCallStrategy / TextualReasoningStrategy<br/>ReasoningStrategyFactory 按模式挑选"]
        TSY["终止策略<br/>Composite（FinalAnswer / MaxIterations / ConsecutiveError）"]
        TEX["ToolExecutor : IToolExecutor<br/>执行 + 错误转观测"]
        GUARD["ToolCallGuard<br/>钩子否决 + 人工确认 + 授权"]
        SESS["会话存储实现<br/>InMemory / FileSystem / Summarizing<br/>SessionStoreFactory 按存储方式挑选"]
        TRIM["ContextTrimmer<br/>字符预算裁剪"]
        PROMPT["提示词构建器<br/>ReActPromptBuilder / SkillAwarePromptBuilder"]
        SOUL["人设来源<br/>SoulProvider（人设前置注入）"]
        HOOKS["钩子实现<br/>NoOpAgentHooks / 宿主实现"]
        RETRY["重试策略<br/>ExponentialBackoffRetryPolicy"]
        OBS["可观测：CostEstimator / JsonlTraceSink<br/>TrajectoryProjection / SecretRedactor"]
        RSTS["RequestScopeTraceSink : IRequestTraceSink<br/>转发全局 + 挂载请求级出口"]
        CPORTS["Core 内部端口：IReasoningStrategy / IReasoningStrategyFactory<br/>ITerminationStrategy / IRetryPolicy / IToolExecutor"]
    end

    subgraph OAI["ReActAgent.OpenAI — 协议适配层"]
        CM["OpenAiChatModel<br/>: IChatModel"]
        EM["OpenAiEmbeddingModel<br/>: IEmbeddingModel"]
        MP["OpenAiModelProvider<br/>: IModelProvider"]
        MAP["OpenAiProtocolMapper<br/>领域模型 ⇄ DTO"]
        SSE["SseStreamReader<br/>SSE 事件流解析"]
        DTO["DTO（internal）<br/>ChatCompletionRequest/Response、Delta"]
    end

    subgraph ABS["ReActAgent.Abstractions — 契约层（零第三方依赖）"]
        PORTS["端口：IChatModel / IModelProvider / ITool / IToolRegistry<br/>ISessionStore / IPromptBuilder / ISoulProvider / ISkillProvider<br/>ITraceSink / IAgentHooks / IConfirmationProvider<br/>IToolRiskMetadata / IMessageSummarizer / IEmbeddingModel"]
        MODELS["领域模型：ChatMessage / ChatRequest / ChatResponse<br/>ToolCall / ToolResult / ToolDefinition / AgentStep / AgentSession<br/>AgentResult / AgentSkill / AgentSoul / TraceEvent"]
        EXC["异常体系：ReActException 及子类"]
    end

    CLI --> CORE
    CLI --> TOOLS
    CLI --> MCP
    CLI --> OAI
    HOSTING --> HTTPAPI
    HOSTING --> CORE
    HOSTING --> TOOLS
    HOSTING --> OAI
    HTTPAPI --> CORE
    CORE --> ABS
    TOOLS --> ABS
    MCP --> ABS
    OAI --> ABS
```

---

## 2. 端口—适配器映射表（谁实现哪个契约）

| 端口（Abstractions） | 适配器实现 | 所在项目 |
|---|---|---|
| `IChatModel` | `OpenAiChatModel` | OpenAI |
| `IModelProvider` | `OpenAiModelProvider`（声明流式 / 原生工具调用能力位） | OpenAI |
| `IEmbeddingModel` | `OpenAiEmbeddingModel` | OpenAI |
| `ITool` | `ToolBase` 派生的 7 个内置工具、`McpTool` | Tools / Mcp |
| `IToolRegistry` | `ToolRegistry` / `SkillToolRegistry` / `McpToolRegistry` / `CompositeToolRegistry` | Tools / Mcp |
| `IToolRiskMetadata` | 全部内置工具 + `McpTool`（决定是否需要人工确认） | Tools / Mcp |
| `ISessionStore` | `InMemorySessionStore` / `FileSystemSessionStore` / `SummarizingSessionStore` | Core |
| `ISessionStoreBackend` | `InMemorySessionStore` / `FileSystemSessionStore`（自述存储方式，供 `SessionStoreFactory` 挑选） | Core |
| `IMessageSummarizer` | `ModelMessageSummarizer` | Core |
| `IPromptBuilder` | `ReActPromptBuilder` / `SkillAwarePromptBuilder` | Core |
| `ISoulProvider` | `SoulProvider`（读 `SOUL.md`） | Core |
| `ISkillProvider` | `FileSystemSkillProvider` / `EmptySkillProvider` | Tools |
| `ITraceSink` | `ConsoleRenderer`（Cli）/ `JsonlTraceSink` / `MemoryTraceSink` / `CompositeTraceSink` / `NullTraceSink` | Cli / Core |
| `IRequestTraceSink` | `RequestScopeTraceSink`（请求作用域，转发全局 + 挂载请求级出口） | Core |
| `IAgentHooks` | `NoOpAgentHooks`（宿主可自实现拦截） | Abstractions |
| `IConfirmationProvider` | `ConsoleConfirmationProvider`（Cli）/ `DenyByDefaultConfirmationProvider`（Core，默认拒绝） | Cli / Core |
| `IToolGrantStore` | `SessionMetadataGrantStore`（复用会话元数据） | Core |
| `IRetryPolicy` | `ExponentialBackoffRetryPolicy` | Core |
| `IReasoningStrategy` | `NativeToolCallStrategy` / `TextualReasoningStrategy` | Core |
| `ITerminationStrategy` | `CompositeTerminationStrategy` + 三个子策略 | Core |
| `IMcpClientFactory` / `IMcpTransportFactory` | `SdkMcpClientFactory` / `SdkMcpTransportFactory` | Mcp |

---

## 3. 装配图（CLI 启动时一次性完成）

```mermaid
flowchart LR
    CFG["appsettings.json<br/>+ 环境变量<br/>OPENAI_API_KEY / BASE_URL / MODEL"]
    CMD["命令行参数<br/>--mode / --model / --no-stream / --list-tools"]

    CFG --> BIND["IConfiguration 绑定各配置段"]
    CMD --> BIND

    BIND --> OAI["AddOpenAiChatModel<br/>IChatModel + IModelProvider"]
    BIND --> TL["AddBuiltInTools<br/>ToolRegistry"]
    BIND --> SK["AddSkills<br/>ISkillProvider + SkillToolRegistry"]
    BIND --> CORE["AddReActAgent<br/>Agent + 策略 + 终止 + 执行器 + 会话 + 轨迹"]
    BIND --> MCPCFG["AddMcp<br/>McpOptions"]

    MCPCFG --> MCPR["CreateMcpRegistryAsync<br/>McpToolRegistry（容器外建立连接）"]
    TL --> COMP
    SK --> COMP
    MCPR --> COMP["CompositeToolRegistry<br/>内置 → 技能 → MCP（前者优先）"]
    CORE --> AGENT["IAgent（请求作用域）<br/>ReActAgent"]
    COMP --> AGENT
    OAI --> AGENT
    AGENT --> RUN["单轮执行 / 交互式循环"]
```

**装配要点**

- MCP 注册表在 `BuildServiceProvider` **之前**建立：工具发现需要真实连接，而容器解析是同步的。
- 配置来源优先级：`appsettings.json` → `appsettings.{Env}.json` → 环境变量 → 命令行覆盖。
- 所有可选能力用 `TryAddSingleton` 注册，宿主自建实现优先，缺省实现兜底。

---

## 4. ReAct 主循环时序图

```mermaid
sequenceDiagram
    autonumber
    participant U as 用户/宿主
    participant A as ReActAgent
    participant B as AgentBase
    participant S as IReasoningStrategy
    participant M as IChatModel
    participant T as ToolExecutor
    participant G as ToolCallGuard
    participant R as IToolRegistry
    participant X as ISessionStore
    participant K as ITraceSink

    U->>A: RunAsync / ResumeAsync(input)
    A->>B: ExecuteTaskAsync(scope, delegate)
    B->>B: 建立时间预算（TaskTimeout）
    B->>X: GetOrCreateAsync(sessionId)
    B->>B: ComposeSystemPrompt()：人设 + 基础提示词
    B->>B: 装配 messages = [system, 历史, user]
    B->>K: OnEvent(TurnStart)

    loop iteration < MaxIterations
        A->>A: TrimContext(messages) 按字符预算裁剪
        A->>S: NextStepAsync(context)
        alt 流式
            S->>M: StreamAsync(request)
            M-->>S: ChatResponseChunk 增量
            S->>S: ToolCallAccumulator 按 index 聚合 arguments
        else 非流式
            S->>M: CompleteAsync(request)
            M-->>S: ChatResponse（含 tool_calls）
        end
        M-->>A: ReasoningStep（Action / FinalAnswer / Unknown）
        A->>A: 统计 token，构造 AgentStep，OnEvent(ModelCall)

        alt FinalAnswer
            A->>A: 终止策略判定 → final_answer
            A->>K: OnEvent(TurnEnd) / OnBeforeTermination
            A->>B: 组装 AgentResult（内容、步骤、用量、费用估算）
            B->>X: CommitSessionAsync
            B-->>U: AgentResult
        else Unknown（协议解析失败）
            A->>A: 回填格式纠正提示（不终止）
        else Action（工具调用）
            A->>T: ExecuteAsync(toolCalls, sessionId)
            par 同轮多工具并行
                T->>R: Resolve(name)
                T->>G: EvaluateAsync(tool, call) 钩子否决 / 人工确认 / 会话授权
                G-->>T: 允许 / 拒绝
                T->>R: tool.ExecuteAsync(call, 超时令牌)
                R-->>T: ToolResult
            end
            T-->>A: ToolResult 列表（失败也返回，不抛异常）
            A->>A: 失败转错误观测（role=tool 回填），累计连续错误数
            A->>A: 终止策略判定（超限 / 连续错误）
        end
    end

    A-->>U: 抛出 MaxIterationsExceeded / AgentTimeout / ModelInvocation
```

**关键不变量**

1. 主循环里**没有** `if (mode == ...)`：模式差异全部封装在 `IReasoningStrategy` 实现内。
2. 工具失败**不抛异常**，一律转成 `ToolResult(IsError=true)` 回喂模型，让模型自我纠正。
3. 流式下工具参数必须**按 index 聚合完整后**才执行，不允许解析半截 JSON。
4. 只有 `FinalAnswer` 与终止策略命中才收敛；其余情况继续下一轮。

---

## 5. 推理策略内部结构（双模式）

```mermaid
flowchart TB
    subgraph NAT["NativeToolCallStrategy"]
        N1["调用模型"] --> N2{"响应含 tool_calls?"}
        N2 -- 是 --> N3["Action：ToolCall 列表<br/>ArgumentsJson 保留原始 JSON"]
        N2 -- 否 --> N4["FinalAnswer：content 文本"]
    end

    subgraph TXT["TextualReasoningStrategy"]
        T1["调用模型"] --> T2["TextualScanner 切分段落"]
        T2 --> T3["ThoughtParser<br/>容错：大小写 / 空行 / ```json 包裹"]
        T3 --> T4["ActionParser<br/>Action Input 支持 JSON / 纯文本 / 数字"]
        T4 --> T5["FinalAnswerParser"]
        T5 --> T6{"解析出?"}
        T6 -- 行动 --> T7["Action"]
        T6 -- 答案 --> T8["FinalAnswer"]
        T6 -- 都不像 --> T9["Unknown → 回填格式纠正提示"]
    end

    NAT --> SAME["统一出口：ReasoningStep<br/>Kind = Action / FinalAnswer / Unknown"]
    TXT --> SAME
```

两种模式对 Agent 暴露**完全相同的语义**：推理步骤只有 `Action`（工具调用集合）与 `FinalAnswer`（文本）两种终态。新增第三种推理方式只需实现 `IReasoningStrategy`、声明自己的 `Mode`，并在容器里登记为 `IReasoningStrategy`；`ReasoningStrategyFactory` 按模式从中挑选。

---

## 6. 工具执行与安全门禁

```mermaid
flowchart TB
    CALL["模型请求 tool_call"] --> RES{"注册表解析"}
    RES -- 不存在 --> E1["ToolResult(IsError, tool_not_found)<br/>回喂模型，不中断"]
    RES -- 存在 --> HOOK["IAgentHooks.OnBeforeToolCallAsync"]
    HOOK -- 返回 false --> E2["ToolResult(IsError, tool_denied_by_hook)"]
    HOOK -- 放行 --> RISK{"IToolRiskMetadata.GetRisk"}
    RISK -- ReadOnly --> EXEC
    RISK -- Mutating / Dangerous --> CONF{"IConfirmationProvider"}
    RISK -- 未声明风险 --> CONF
    CONF -- 已获会话授权<br/>IToolGrantStore --> EXEC
    CONF -- 需要确认且用户同意 --> EXEC
    CONF -- 拒绝 / 无确认器 --> E3["ToolResult(IsError, tool_denied_by_approval)"]
    EXEC["tool.ExecuteAsync(call, 超时令牌)"] --> TRUNC["按 MaxToolOutputChars 截断<br/>记录原始长度"]
    TRUNC --> AFTER["IAgentHooks.OnAfterToolCallAsync"]
    AFTER --> OK["ToolResult(IsError=false)"]
    EXEC -- 超时 --> E4["tool_timeout"]
    EXEC -- ToolExecutionException --> E5["tool_failed"]
    EXEC -- 其它异常 --> E6["tool_unexpected"]
```

**各内置工具的风险与约束**

| 工具 | 风险 | 副作用 | 关键约束 |
|---|---|---|---|
| `calculator` | ReadOnly | 无 | 表达式求值器，不执行任意代码 |
| `current_time` | ReadOnly | 无 | 仅读系统时钟 |
| `read_file` | ReadOnly | 读文件 | 路径规范化后须落在 `SandboxRoot` 内，拒绝 `..` 与符号链接逃逸 |
| `list_directory` | ReadOnly | 读目录 | 同上，路径必须规范化 |
| `write_file` | Mutating | 写文件 | 沙箱内；超 `MaxFileSizeBytes` 拒绝 |
| `http_request` | Mutating | 发起网络请求 | 域名须在 `AllowedHosts` 白名单；仅 `http`/`https`；方法默认仅 GET/HEAD；响应体截断 |
| `run_shell` | Dangerous | 执行进程 | **默认关闭**；需 `EnableShellTool=true`；命令黑名单；强制超时；禁止交互式命令 |
| `mcp__{server}__{tool}` | 未声明 → 按 Mutating 处理 | 视远端工具 | 远端工具命名加服务器前缀避免冲突；未实现 `IToolRiskMetadata`，按有副作用处理 |

---

## 7. MCP 接入架构

```mermaid
flowchart LR
    subgraph HOST["宿主（Cli）"]
        CFG["McpOptions.Servers[]"]
        FAC["IMcpClientFactory"]
    end

    subgraph ADAPT["ReActAgent.Mcp 适配层"]
        TF["IMcpTransportFactory<br/>SdkMcpTransportFactory"]
        CL["McpClient<br/>握手 / tools/list / tools/call"]
        CE["McpContentExtractor<br/>文本/图片/音频/嵌入资源 → 文本"]
        REG["McpToolRegistry : IToolRegistry"]
        TOOL["McpTool : ITool<br/>Name = mcp__{server}__{tool}"]
    end

    subgraph SDK["官方 SDK（Apache-2.0）"]
        SCT["StdioClientTransport"]
        HCT["HttpClientTransport<br/>AutoDetect / Sse / StreamableHttp"]
    end

    SERVER["MCP 服务器<br/>stdio 进程 / HTTP 端点"]

    CFG --> FAC --> TF
    TF --> SCT & HCT
    SCT & HCT --> SERVER
    SERVER <--> CL
    CL --> CE --> REG
    REG --> TOOL
    TOOL -.->|"对 Agent 与内置工具完全等价"| AGENT["Agent 工具视图"]
```

**约束**

- SDK 类型不越过 `ReActAgent.Mcp` 边界：对外只暴露 `McpClient` 与 `IMcpClientFactory`。
- 参数一律以 `JsonElement` 承载，避免 JSON→CLR→JSON 往返造成数值精度丢失。
- 地址只允许 `http`/`https`，非法配置转为 `McpException`。
- 单个服务器不可用只告警并降级，**不中断**主流程。

---

## 8. 会话、上下文与人设

```mermaid
flowchart TB
    REQ["用户输入"] --> LOAD["ISessionStore.GetOrCreateAsync"]
    LOAD --> PICK["SessionStoreFactory.Create(SessionStorageMode)<br/>按存储方式挑选候选"]
    PICK --> INM["InMemorySessionStore（默认，进程内）"]
    PICK --> FS["FileSystemSessionStore（落盘，文件锁 + 体积上限）"]
    LOAD --> SUM["SummarizingSessionStore（装饰器）"]
    SUM --> SUMR["ModelMessageSummarizer<br/>IMessageSummarizer"]
    SUM --> SUME["OnEvent(SessionSummary) 摘要入轨迹"]

    LOAD --> MSG["消息装配：[system, 历史…, user]"]
    SOUL["ISoulProvider → SoulProvider（SOUL.md）"] --> MSG
    PROMPT["IPromptBuilder（ReActPromptBuilder / SkillAwarePromptBuilder）"] --> MSG
    SKILL["ISkillProvider（技能清单注入提示词）"] --> PROMPT

    MSG --> TRIM["ContextTrimmer<br/>按字符预算整回合裁剪，系统提示词永不裁剪"]
    TRIM --> MODEL["模型请求"]
    MSG --> SAVE["CommitSessionAsync → SaveAsync"]
```

- 裁剪按**完整回合**丢弃最旧消息，避免切出"工具结果找不到对应调用请求"的非法序列。
- 会话文件有体积上限，超限时写入失败而不是静默丢历史。

---

## 9. 可观测性：轨迹双通道

```mermaid
flowchart LR
    AGENT["Agent 内部事件"] --> STEP["步骤通道<br/>ITraceSink.OnStep(AgentStep)"]
    AGENT --> EVT["事件通道<br/>ITraceSink.OnEvent(TraceEvent)"]
    AGENT --> DELTA["内容增量<br/>OnContentDelta(string)"]

    AGENT --> RQ["请求级出口<br/>RequestScopeTraceSink"]
    SUB["子代理事件<br/>（不带内容增量）"] --> RQ
    RQ --> GLOBAL["全局出口<br/>CompositeTraceSink"]
    RQ --> ATT["挂载的请求级出口<br/>SseTraceSink"]

    STEP --> HUMAN["人读实时输出<br/>ConsoleRenderer"]
    EVT --> JSONL["落盘<br/>JsonlTraceSink（schema v1）"]
    EVT --> MEM["内存<br/>MemoryTraceSink"]
    EVT --> PROJ["TrajectoryProjection<br/>纯函数投影"]
    PROJ --> SEG["TrajectorySegment[]"]
    SEG --> TL["时间轴渲染<br/>ConsoleTimelineRenderer"]
    EVT --> RED["SecretRedactor<br/>密钥脱敏"]
```

| 通道 | 内容 | 消费方 |
|---|---|---|
| 步骤通道 | 阶段视图：思考、行动、观测、结论、错误 | 人读的实时输出 |
| 事件通道 | 链路视图：轮次边界、模型调用跨度、工具调用配对、重试、结构化错误 | 落盘、时间轴、离线分析 |
| 请求级出口 | 在全局轨迹之上挂一个只对本次请求有效的出口 | SSE 推送（内容增量、轨迹事件） |

事件类型词表（`TraceEventType`）：`TurnStart` / `TurnEnd` / `ModelCall` / `ModelRetry` / `ToolCall` / `ToolResult` / `ContentDelta` / `Error` / `SessionSummary`。计时一律用单调时钟（`Stopwatch`），测不到的指标（如非流式首字延迟）留空而不是估算。

---

## 10. 扩展点挂载图

```mermaid
flowchart TB
    E1["新模型协议"] --> P1["新建 src/ReActAgent.&lt;Vendor&gt;<br/>实现 IChatModel + IModelProvider"]
    E2["新工具"] --> P2["src/ReActAgent.Tools/BuiltIn/<br/>实现 ITool (+ IToolRiskMetadata)"]
    E3["新工具来源"] --> P3["实现 IToolRegistry<br/>与内置工具组合成 CompositeToolRegistry"]
    E4["新推理方式"] --> P4["实现 IReasoningStrategy<br/>主循环零改动"]
    E5["新终止条件"] --> P5["实现 ITerminationStrategy<br/>挂到 CompositeTerminationStrategy"]
    E6["新会话存储"] --> P6["实现 ISessionStoreBackend 并声明存储方式"]
    E7["新轨迹输出"] --> P7["实现 ITraceSink"]
    E8["新提示词"] --> P8["实现 IPromptBuilder"]
    E9["新技能来源"] --> P9["实现 ISkillProvider"]
    E10["新人设"] --> P10["实现 ISoulProvider"]
    E11["新危险操作审批"] --> P11["实现 IConfirmationProvider + IToolRiskMetadata"]
    E12["新上下文压缩"] --> P12["实现 IMessageSummarizer"]
    E13["新 Agent 范式"] --> P13["继承 AgentBase"]
    E14["新 MCP 传输"] --> P14["在 SdkMcpTransportFactory 映射 SDK IClientTransport"]
    E15["新生命周期拦截"] --> P15["实现 IAgentHooks"]
    E16["新授权粒度"] --> P16["实现 IToolGrantStore"]
```

---

## 11. 关键数据流一览（一张表收尾）

| 关注点 | 承载类型 | 位置 |
|---|---|---|
| 对话消息 | `ChatMessage`（不可变 record） | Abstractions/Models |
| 推理产出 | `ReasoningStep`（Action / FinalAnswer / Unknown） | Core/Reasoning |
| 工具请求与结果 | `ToolCall` / `ToolResult` / `ToolDefinition` | Abstractions/Models |
| 轨迹步骤与事件 | `AgentStep` / `TraceEvent` | Abstractions/Models |
| 会话状态 | `AgentSession` / `AgentResult` | Abstractions/Models |
| 终止判定 | `TerminationDecision` / `TerminationReason` | Core/Termination |
| 错误身份 | `ErrorName`（tool_not_found / tool_timeout / tool_failed / tool_unexpected / tool_denied_by_hook / tool_denied_by_approval） | Core/Execution |

---

**维护约定**：本图与源码同源。改动分层、端口或主流程时，必须同步更新本文件；
图与代码不一致时以代码为准，但视为文档缺陷。
