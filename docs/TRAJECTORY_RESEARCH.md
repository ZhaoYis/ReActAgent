---
description: "DeepSeek Harness 轨迹实现调研与本项目轨迹升级方案。"
kind: "reference"
---

# 轨迹（Trajectory）调研与升级方案

本文分两部分：上半部分是对 [`deepseek-ai/deepseek-harness`](https://github.com/deepseek-ai/deepseek-harness)
（简称 DSH）轨迹实现的调研结论，下半部分是本项目（ReActAgent-Demo）的现状差距与升级方案。

任务分解与执行顺序见 [`TRAJECTORY_IMPLEMENTATION_PLAN.md`](./TRAJECTORY_IMPLEMENTATION_PLAN.md)。

---

## 一、DSH 轨迹实现调研

### 1. 总体架构：事件溯源 + 纯投影

DSH 的轨迹**不是**直接写日志，而是分两层：

```
Agent 循环  ──append──▶  规范会话事件日志（Session Log，append-only）
                          │  JSONL 物理格式 + zstd + 版本迁移链
                          ▼
                     投影层（session-projection）
                          ▼
                     Trajectory 视图（只读投影，不改会话状态）
```

关键事实（`packages/core/session/src/types.ts`、`packages/core/session/src/known-event-types.ts`）：

- 事件信封固定为 `{ type, seq, time, data }`，`seq` 连续单调，`data` 是无损 JSON。
- 事件类型是一份**封闭词表**（`KNOWN_SESSION_EVENT_TYPES`，当前 80 余种）。读路径遇到词表外类型时，
  要求该事件带 `ignorable: true` 标记才允许跳过——显式的"可忽略"兼容机制，而不是靠事件名注册。
- 消息历史是由事件日志**派生**出来的，日志本身才是事实来源。

### 2. 记录了哪些信息

| 域 | 事件类型 | 记录内容 |
|---|---|---|
| 轮次/步骤 | `turn/start`、`turn/end`、`step/start`、`step/end` | 轮次号、步骤号、结束原因（completed/aborted/blocked/error/max-tokens/interrupted/forked，结构化） |
| 消息面 | `user/message`、`developer/message`、`system/message`、`assistant/message` | 逐块内容、来源、surface 操作（append / replace 区间）、关联的 `sourceEventSeqs` |
| 助手 | `assistant/message` | `usage`（token 计量**与输出同事件**）、`stream`（带时间戳的流片段数组）、`interrupted` 标记 |
| 失败助手 | `assistant/attempt` | 未提交到消息面的失败/重试/取消尝试，保留原始流 |
| 工具 | `tool/call`、`tool/result` | `callId` 配对；**原始未解析的 arguments 字符串**；结果消息 + 结构化 `error {name, code, reason}` + 工具私有 `meta` |
| 请求 | `request/header`、`request/context` | 完整请求头快照（log-only）、路由元数据 |
| 重试 | `llm/retry`、`llm/retry-started` | 重试事实与上次错误 |
| 生命周期 | `compaction/*`、`approval/*`、`subagent/*`、`hook/*`、`job/*`、`team/*` | 压缩、审批、子代理、钩子、任务、团队事件 |
| 日志自身 | `session-log-deepseek/delivery-accepted` | 增量上传水位 |

值得借鉴的设计决策：

1. `tool/call` 与 `tool/result` 通过 `callId` 显式配对，不靠数组下标猜。
2. 错误被拆成**结构化身份**（`name`/`code`）与**面向用户的 reason**，后者不进模型上下文。
3. token 计量与助手输出绑定在同一个事件，避免"输出丢了但 token 记上了"。
4. `assistant/attempt` 单独记录"没进入消息面的失败尝试"——重试历史不污染对话历史，却可回看。
5. 未知事件用 `ignorable` 标记向前兼容。
6. 崩溃后按"未闭合轮次"合成 `interrupted` 关闭事件，保留崩溃前的记录。

### 3. 轨迹视图（`packages/client/ui-trajectory/`）

Trajectory 是**纯投影**：自己从共享会话窗口组装记录，不读也不改 Chat 快照。

- 记录种类（`TrajectoryCellKind`）：`system | user | context | compacted | message | tool | subtool`。
- 每条记录的字段（`trajectory-record.ts`）：
  - 身份：`index`（#N）、`sourceSeq`、`recordId`、`callId`、`toolName`
  - 文本：`text` / `previewMarkdown`；检查器里的 `inputDetail`、`outputDetail`、`thinkingDetail`、`schemaDetail`
  - 计时：`timeSeconds`（自身耗时）、`startedAt`（Unix 毫秒）
  - 计量：`input`、`cacheRead`、`cacheWrite`、`output`、`think` 五个 token 桶
  - 状态：`isError`、`result` 摘要
- 助手指标（`AssistantMetricDetail`）：步骤起点 / 首 token 时间 / 完成时间 / 是否有用量 / 输出 token，
  用于算 **TTFT** 与**解码时长**。
- 工具树：`tool/ptc-dispatch` 支持父子调用折叠（带环检测与深度上限）。
- 时间概览：把记录投影到真实时间轴，可缩放、平移、拖选区间；助手时间条区分 TTFT 与解码段。
- 工程性：虚拟化行、搜索索引（覆盖折叠的子调用）、代码检查器。
- **诚实性约束**：进行中的记录只显示开始标记，**不虚构耗时**；未加载的历史不推测。

### 4. 持久化工程（`packages/session/session-persistence-jsonl/`）

JSONL + zstd；写入批处理与检查点策略；`SESSION_FORMAT_VERSION = 4`，带相邻版本迁移链
（header-only 迁移 + 流式 body 迁移）。

---

## 二、本项目现状与差距

| 维度 | 现状 | 差距 |
|---|---|---|
| 记录模型 | `AgentStep` 一个 record 承载全部阶段 | 无事件类型词表、无时间戳、无错误分类、无 `callId` 配对 |
| 计时 | `AgentStep.Elapsed` **定义了但从未赋值** | 工具耗时、模型耗时、TTFT 全缺 |
| 计量 | `TokenUsage` 只有 prompt/completion/total | 无 cache read/write、无 reasoning token |
| 重试 | 策略层内部重试，不进轨迹 | 重试事实不可见，无法区分"一次慢"与"重试三次" |
| JSONL 落盘 | 每个流式 delta 一行 JSON | 无序号/时间戳/类型，无法按事件回放 |
| 控制台 | `思考/行动/观测/结论` 四行文本 | 无耗时、无 token、无失败原因、无轮次边界、无时间轴 |
| 终止原因 | 内部有 `TerminationReason`，不落轨迹 | 轨迹无法回答"为什么停" |

---

## 三、升级方案

### 3.1 总体设计

采用"**事件 + 步骤双通道**"：

- **步骤通道**（既有 `ITraceSink.OnStep`）：继续承载 `AgentStep`，只做**向后兼容的字段补全**
  （时间戳、耗时、TTFT、用量、错误身份、截断标记、终止原因）。第三方自定义 sink 不受影响。
- **事件通道**（新增 `ITraceSink.OnEvent`）：承载步骤无法表达的**跨阶段事实**——
  轮次边界、模型调用跨度（含首字延迟）、工具调用/结果配对、重试尝试、结构化错误。
  以 C# 默认接口方法实现，未实现该方法的 sink 仍可编译。

两者共同构成**全链路轨迹**：JSONL 落盘是统一事件流（带 `seq`、`timestamp`、`type`），
控制台在步骤通道之上叠加**时间轴概览**（TTFT 与解码分段）。

### 3.2 记录字段新增清单

`AgentStep`（全部为带默认值的 `init` 属性 ⇒ 源码与二进制兼容）：

| 字段 | 含义 |
|---|---|
| `StartedAt` / `CompletedAt` | 阶段起止的墙钟时间（UTC） |
| `Duration` | 阶段自身耗时 |
| `TimeToFirstToken` | 模型首字延迟；非流式或未知时为 `null`（不虚构） |
| `Usage` | 本次模型调用的 token 用量 |
| `ToolCallId` | 工具调用标识，用于调用与结果配对 |
| `ErrorName` / `ErrorReason` | 结构化错误身份与面向用户的说明 |
| `IsTruncated` / `OutputLength` | 输出是否被截断及其原始长度 |
| `TerminationReason` | 循环终止原因 |

`ToolResult`：`Duration`、`ErrorName`、`IsTruncated`、`OutputLength`。
`TokenUsage`：`CacheReadTokens`、`CacheWriteTokens`、`ReasoningTokens`。

### 3.3 事件模型

`TraceEvent`（`ReActAgent.Core.Observability`）字段：
`Type`、`Timestamp`、`Iteration`、`Name`、`ToolCallId`、`ArgumentsJson`、`Observation`、
`Thought`、`FinalAnswer`、`Delta`、`ErrorName`、`ErrorReason`、`IsError`、
`DurationMs`、`TimeToFirstTokenMs`、`Usage`、`IsTruncated`、`OutputLength`、`TerminationReason`。

事件类型：`TurnStart`、`TurnEnd`、`ModelCall`、`ModelRetry`、`ToolCall`、`ToolResult`、
`ContentDelta`、`Error`、`Step`。

JSONL 行格式（`schemaVersion = 1`，允许新增字段）：

```json
{"schemaVersion":1,"seq":7,"timestamp":"2026-01-01T00:00:00.000+00:00","type":"tool.result","iteration":0,"name":"read_file","toolCallId":"call_1","durationMs":5.2,"isError":false,"observation":"..."}
{"schemaVersion":1,"seq":8,"timestamp":"2026-01-01T00:00:00.000+00:00","type":"session.summary","name":"s1","summary":"...","estimatedCost":0.0123}
```

### 3.4 控制台时间轴

- 每步实时输出耗时、失败原因与 token 增量。
- 任务结束后输出**时间轴概览**：把模型调用与工具执行按真实时间投影到 ASCII 泳道，
  模型调用区分"等待首字"（`░`）与"解码"（`█`）两段，失败用 `▒` 标记，
  下方给出逐条图例（起止时刻、耗时、首字延迟）。
- 没有数据的阶段显示为"—"，**不虚构耗时**（与 DSH 一致）。

### 3.5 安全约束

- 密钥只从环境变量读取；轨迹写入前统一做脱敏（`sk-`、`Bearer `、常见 key 形态）。
- 工具输出与模型回复按 `AgentOptions.MaxToolOutputChars` 截断，并记录 `IsTruncated` 与原始长度。
- 轨迹是旁路能力：单个输出目标失败不影响 Agent 主流程。

---

## 四、风险登记

| # | 风险 | 缓解 |
|---|---|---|
| R1 | 公共契约变更 | 只用带默认值的 `init` 属性；接口签名变更与实现变更分开提交 |
| R2 | JSONL 体积与 IO 放大 | 内容增量默认不落盘（`IncludeContentDeltas=false`）、事件级截断 |
| R3 | 敏感信息泄漏 | `RedactSecrets` 脱敏 + 截断 + 异常消息不含密钥 |
| R4 | 并行工具调用顺序错乱 | 时间戳 + `callId` 定位；控制台按时间而非回调顺序呈现 |
| R5 | 时钟依赖 | 计时用 `Stopwatch` 单调时钟，仅落盘时间戳用墙钟 |
| R6 | 轨迹拖慢主循环 | 保持"失败不抛"契约；序列化在 sink 侧完成 |
| R7 | 既有测试与消费者破坏 | JSONL 只新增字段不改旧字段名；既有断言同步更新 |
| R8 | 截断导致不可复现 | 同时记录 `OutputLength` 与 `IsTruncated` |
| R9 | 两个 sink 展示不一致 | 展示截断与记录截断各自独立配置，文档写清 |
| R10 | 重试导致内容重复 | 保持"已吐增量后不重试"的既有约束 |
| R11 | 时间轴数据缺失 | 缺失显示"—"，不虚构 |
| R12 | 文档脱节 | 同步 `docs/ARCHITECTURE.md`、`docs/USAGE.md`、`docs/DEVELOPMENT_PLAN-STATUS.md` |
