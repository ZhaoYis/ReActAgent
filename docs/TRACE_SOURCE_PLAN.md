# 轨迹来源标注实施方案

> 范围：第五轮整改留下的唯一未决项——**子代理的轨迹不落盘**。
> 计划：[REMEDIATION_PLAN_REVIEW5.md](REMEDIATION_PLAN_REVIEW5.md) 第 15 节的遗留项。
>
> 本文件只列**要改什么、怎么改、怎么验证**，不含实现代码。

---

## 1. 背景与问题

多 Agent 编排落地后，主代理可以委派任务给子代理。但子代理的轨迹是**完全不可见**的：

- CLI 的 `CreateSubAgent` 构造子代理时**没有传轨迹输出目标**，子代理的步骤与事件落进 `NullTraceSink`；
- 主代理的轨迹里只有一条 `delegate_to_agent` 工具调用，和它的观测（子代理的最终答案）。

排查时因此看不到：子代理调了哪些工具、模型重试了几次、耗时分布在哪里、
子代理自己的 token 用了多少。委派恰恰是成本最容易失控的地方。

**更根本的问题**：即使把子代理的事件接进同一条流，也无法区分归属——
`TraceEvent` 与 `AgentStep` 都没有"这条记录是谁产生的"这个字段。
主代理和子代理各自可能产生 `call_1` 这个工具调用标识，记录混在一起后无法配对。

### 1.1 目标

1. 子代理的轨迹与主代理进入**同一条流**，并可按执行体区分；
2. 现有行为**零回归**：未配置子代理时，控制台与轨迹文件的形态与现在完全一致；
3. 契约变更**可回滚**：新增字段为可选，旧数据与旧消费方不受影响。

### 1.2 非目标

- 不做多级嵌套代理的路径表达（委派只允许一层，见下）——一层不需要路径；
- 不做按执行体分流到不同文件/不同 OTLP 资源（那需要改 sink 的拓扑语义，收益不足）；
- 不改 `ITraceSink` 接口签名（见 §3.2 的取舍）。

---

## 2. 方案选型

| 候选 | 做法 | 结论 |
|---|---|---|
| A. 给轨迹模型加来源字段 | `TraceEvent` / `AgentStep` 各加一个可选的 `AgentName` | ✅ **采纳** |
| B. 给现有字段塞前缀 | 把代理名拼进 `TraceEvent.Name` | ❌ `Name` 语义是"主体名（工具名/模型名）"，前缀会污染既有消费方的取值 |
| C. 子代理写独立文件 | 子代理用独立的 `ITraceSink` 实现，落到另一个 JSONL | ❌ 时间线被割裂，跨代理的耗时对比做不了；且宿主要多维护一套文件句柄 |
| D. 扩展 `ITraceSink.OnContentDelta` 带上来源 | 改接口签名 | ❌ 公开接口的破坏性变更，收益只覆盖"流式增量"这一条非归属通道 |

### 2.1 采纳 A 的理由

- `AgentStep` 已有先例：`AgentStep_新增轨迹字段_默认为空且不影响既有构造` 证明"加可选字段"是这个仓库的既定做法；
- 记录在**产生处**打标，而不是在 sink 里打标——这样无论事件流向哪个 sink，归属都不会丢；
- `AgentStep` 与 `TraceEvent` 是 `sealed record` + `init` 属性，加可选属性向后兼容。

### 2.2 委派只有一层

子代理的工具集合不含委派与转交工具（避免互相委派导致成本无界），
因此**来源标注只需一级**，不需要 `parent/child` 路径。这是一个重要的简化。

---

## 3. 契约变更

### 3.1 Abstractions：两个模型各加一个字段

```csharp
// src/ReActAgent.Abstractions/Models/TraceEvent.cs
/// <summary>
/// 获取产生该记录的执行体名称（主代理、子代理名等）。
/// </summary>
/// <remarks>
/// 未归属时为 <see langword="null"/>：主代理默认不命名，
/// 这样既有轨迹文件的形态不变。
/// </remarks>
public string? AgentName { get; init; }
```

```csharp
// src/ReActAgent.Abstractions/Models/AgentStep.cs
public string? AgentName { get; init; }
```

**兼容性**：

| 维度 | 影响 |
|---|---|
| 源码兼容 | 新属性可选，既有构造调用不受影响 |
| 二进制兼容 | 既有已编译消费方不引用新成员，不受影响 |
| 记录相等性 | `AgentName` 参与相等判定；既有测试若比较整个记录需同步 |
| JSONL 格式版本 | **不升级**：`CurrentSchemaVersion` 的策略是"字段只增不改时无需升级" |

### 3.2 不改 `ITraceSink` 接口

`OnContentDelta(string delta)` 没有承载元数据的通道。结论是**内容增量不参与归属**：

- 它是"人读实时"的瞬时通道，本来就没有结构化用途；
- 落盘默认关闭（`Tracing:IncludeContentDeltas=false`）；
- 真要归属，只能改接口签名——为一条非结构化通道付破坏性变更的代价不值得。

**代价与处置**：子代理的流式增量会与主代理的增量进入同一条控制台流。
这会带来一个真实缺陷（见 §4.3），必须一并修掉。

---

## 4. 分层落点

### 4.1 Core：身份与打标

| 改动 | 位置 | 说明 |
|---|---|---|
| 新增 `AgentOptions.AgentName` | `src/ReActAgent.Core/AgentOptions.cs` | 本 Agent 的执行体名称；`null` = 未命名 |
| `Clone()` 复制该字段 | 同上 | 与既有字段一致，避免子代理继承错名字 |
| `AgentBase.EmitEvent` 打标 | `src/ReActAgent.Core/AgentBase.cs` | 已有 `AgentName` 不覆盖（尊重调用方显式指定） |
| 新增 `AgentBase.EmitStep` | 同上 | 步骤与事件走**同一个**发出口，避免两处打标逻辑漂移 |
| `ReActAgent` 四处 `Trace.OnStep` 改用 `EmitStep` | `src/ReActAgent.Core/ReActAgent.cs` | 4 个调用点：推理 / 行动 / 观测 / 最终答案 |

**为什么在 Agent 侧打标而不是 sink 侧**：sink 侧打标要求每个 sink 都记得自己的名字，
一旦某条装配路径漏包一层，归属就静默丢失——这正是本轮 R7（配置漏继承）踩过的坑。
在产生处打标，"忘记"就不可能发生。

### 4.2 Core：投影的配对键必须改

`TrajectoryProjection.Project` 用 `TraceEvent.ToolCallId` 配对工具调用与结果：

```csharp
private static readonly Dictionary<string, int> pendingTools = ...;  // 现状
```

主代理与子代理都可能产生 `call_1`（模型给的名字，或 `ToolCallAccumulator` 的
`call_{index}` 兜底）。两者进入同一条流后，**配对会跨代理串台**：
主代理的调用会配上子代理的结果。

**改动**：配对键改为 `(AgentName, ToolCallId)`。

```csharp
private static readonly Dictionary<(string? Agent, string ToolCallId), int> pendingTools = ...;
```

同时 `TrajectorySegment` 增加 `AgentName`，让时间轴能标出来源。

### 4.3 Cli：控制台渲染器必须能同时服务多个代理

这是本方案**风险最高**的一处。`ConsoleRenderer` 目前假设"整条流只有一个代理"：

| 现状 | 多代理下的后果 | 修法 |
|---|---|---|
| `_streamed` / `_hasStreamedContent` 是单份状态 | 子代理的最终答案步骤会清掉主代理的流式缓冲 → **主代理的最终答案被重复打印** | 活动流保持单一，改为**只有比对成功才消费**——别人的收尾步骤无权清空流主人的缓冲（见 §6.2） |
| `_lastIteration` 是单个整数 | 主代理第 1 轮与子代理第 1 轮被当成同一轮 → 轮次分隔线错乱 | 按代理名分桶 |
| 行首没有来源标识 | 子代理的"行动/观测"与主代理混排，无法分辨 | 有来源名时加 `[名字]` 前缀 |

**改动位置**：`src/ReActAgent.Cli/ConsoleRenderer.cs`。

> **实施后的修正**：流式缓冲最初按代理名分了桶，但内容增量通道没有执行体标识
> （§3.2 已确定不改 `ITraceSink` 签名），增量无法归桶——“写”与“读”对不上，
> 去重因此恒不成立。增量不分桶，改为"活动流唯一 + 消费规则"。

### 4.4 Cli：子代理接线

`src/ReActAgent.Cli/Program.cs` 的 `CreateSubAgent`：

1. `options.AgentName = config.Name`（子代理名，来自 `SubAgents` 配置）；
2. 传入与主代理**同一个** `ITraceSink`（容器里的复合 sink）；
3. 不再传 `NullTraceSink`。

**注意**：容器里的 `ITraceSink` 是 `CompositeTraceSink(ConsoleRenderer, JsonlTraceSink)`。
子代理共享它之后，子代理的步骤会进控制台——这是 §4.3 存在的原因，也是本方案想要的效果
（子代理的工作过程应该可见）。

### 4.5 落盘与导出

| 改动 | 位置 | 说明 |
|---|---|---|
| 写 `agentName` 字段 | `src/ReActAgent.Core/Observability/JsonlTraceSink.cs` | `OnStep` 与 `OnEvent` 两处；空值不写（与既有字段一致） |
| 加 `agent_name` 属性 | `src/ReActAgent.OpenTelemetry/OtlpEventMapper.cs` | 键名用下划线分隔，与同一映射器里其余属性（`tool_call_id`、`duration_ms` 等）风格一致 |
| SSE 自动携带 | `src/ReActAgent.HttpApi/Sse/SseEventFormatter.cs` | 整个 `TraceEvent` 被序列化，**无需改代码**，补一条用例即可 |

### 4.6 HTTP API 层

`HttpApiAgentFactory` 每个请求创建一个 Agent，走的是 `IOptions<AgentOptions>`。
托管场景下主代理的名字由配置 `Agent:AgentName` 决定；托管侧未接子代理，本轮不涉及。

---

## 5. 风险与边界

| 风险 | 后果 | 处置 |
|---|---|---|
| 主代理与子代理的工具调用标识相同 | 时间轴配对串台 | §4.2 配对键加代理名 |
| 控制台状态被多代理共享 | 最终答案重复打印、轮次错乱 | §4.3 状态按代理分桶 |
| 旧消费方读到新字段 | 严格 JSON 结构断言失败 | 字段可选且空值不写；既有测试全绿即证明 |
| 落盘文件体积增长 | 子代理的步骤与事件都进文件 | 事件通道本来就逐条落盘，增量与子代理的调用次数成正比；必要时用 `Tracing:MaxEventChars` 控制 |
| 记录相等性变化 | 比较整个 `TraceEvent` 的测试可能失败 | 逐条跑全量测试确认 |

**已知限制（写入文档）**：

1. 内容增量不参与归属——子代理的流式文本没有代理标识；
2. 归属只有一级——委派不允许嵌套，因此不需要路径表达；
3. 子代理的 token 用量出现在主代理的轨迹里，但**不计入**主代理的 `AgentResult.Usage`
   （子代理是独立会话、独立用量统计）。

---

## 6. 任务分解

> 每项一个提交；契约变更与实现变更**分开提交**（AGENTS.md §10）。

| 序 | 任务 | 类别 | 改动文件 | 验收 |
|---|---|---|---|---|
| T1 | 契约扩展：`TraceEvent.AgentName`、`AgentStep.AgentName` | 契约 | `src/ReActAgent.Abstractions/Models/TraceEvent.cs`、`AgentStep.cs` | ✅ 构建通过；既有模型测试全绿 |
| T2 | 身份来源：`AgentOptions.AgentName` + `Clone()` 复制 | 契约 | `src/ReActAgent.Core/AgentOptions.cs` | ✅ `AgentOptionsTests` 的反射式用例自动覆盖新字段 |
| T3 | Agent 侧打标：`EmitStep` + `EmitEvent` 打标 + 四处调用点改造 | 实现 | `src/ReActAgent.Core/AgentBase.cs`、`ReActAgent.cs` | ✅ 带名字的 Agent 产出的步骤与事件都带 `AgentName` |
| T4 | 投影配对键改为 `(AgentName, ToolCallId)` | 实现 | `src/ReActAgent.Core/Observability/TrajectoryProjection.cs`、`TrajectorySegment.cs` | ✅ 两个代理用了同一个调用标识时配对不串台 |
| T5 | 控制台渲染器多代理化：状态分桶 + 来源前缀 | 实现 | `src/ReActAgent.Cli/ConsoleRenderer.cs` | ✅ 子代理步骤带前缀；子代理的最终答案不导致主代理答案重复打印 |
| T6 | 子代理接线：命名 + 共享轨迹 sink | 实现 | `src/ReActAgent.Cli/Program.cs`、`src/ReActAgent.Core/Observability/FilteringTraceSink.cs` | ✅ 委派后子代理的模型调用事件出现在轨迹中且带子代理名 |
| T7 | 落盘与导出携带来源 | 实现 | `JsonlTraceSink.cs`、`OtlpEventMapper.cs`、`SseEventFormatter.cs`（测试） | ✅ JSONL 有 `agentName`；OTLP 有 `agent_name` |
| T8 | 文档同步 | 文档 | `AGENTS.md`（变更记录）、`docs/USAGE.md`、`docs/ARCHITECTURE.md`、`docs/DEVELOPMENT_PLAN-STATUS.md` | ✅ 纯文档 |
| T9 | 全量回归与门禁 | 门禁 | — | ✅ 见 §7 |

### 6.2 实施中的四处偏离

| 偏离 | 原因 |
|---|---|
| 新增 `FilteringTraceSink`（计划外） | 内容增量通道没有执行体标识。子代理的增量若转发，会让主代理的“流式内容与最终答案去重”判定失真，主代理的答案被重复打印。用通道过滤装饰器在装配层解决，不改 `ITraceSink` 接口 |
| `ConsoleRenderer` 补上互斥锁（计划外） | `ITraceSink` 的契约要求实现允许并发调用，原实现未满足；多代理共用渲染器后并发调用更有可能发生 |
| OTLP 属性键名用 `agent_name` 而非 `agent.name`（计划外） | 同一映射器里其余九个键全是下划线风格（`iteration` / `name` / `tool_call_id` / `duration_ms` / `error_name` / `termination_reason` / `prompt_tokens` / `completion_tokens` / `total_tokens`）。用点号分隔会让这一个属性成为唯一的例外，属性字典风格分裂。OTLP 属性键允许下划线 |
| 控制台的流式缓冲不分桶（§4.3 的修正） | 内容增量通道没有执行体标识，增量无法归桶：按代理名分桶只对**轮次序号**可行。改为“活动流唯一 + 消费规则”——只有最终答案与活动流文本相等时才消费它，相等即判定已流式输出过；不等则完整打印且不动活动流。子代理的收尾步骤因此无权清空流主人的缓冲，§4.3 想要的保护照样成立 |

### 6.1 关键用例清单

| 用例 | 位置 | 断言 |
|---|---|---|
| `TraceEvent_新增来源字段_默认为空且不影响既有构造` | `tests/.../Domain/ModelTests.cs` | 新字段默认 null |
| `AgentBase_配置了代理名_步骤与事件都带来源` | `tests/.../Core/` | 打标生效 |
| `AgentBase_未配置代理名_不写来源字段` | 同上 | 未命名时保持原样 |
| `投影_两个代理用了同一个调用标识_配对不串台` | `tests/.../Core/TrajectoryProjectionTests.cs` | 各自的调用与结果配对正确 |
| `控制台_子代理步骤_带来源前缀` | `tests/.../Cli/ConsoleRendererTests.cs` | 行首含 `[名字]` |
| `控制台_子代理给出最终答案_主代理答案不重复打印` | 同上 | 去重判定不消费他人的活动流 |
| `委派_子代理的模型调用进入轨迹_带子代理名` | `tests/.../Core/SubAgentTests.cs` | 事件存在且归属正确 |
| `JSONL_写入来源字段` | `tests/.../Core/JsonlTraceSinkTests.cs` | 载荷含 `agentName` |
| `OTLP_映射来源属性` | `tests/.../OpenTelemetry/OtlpTraceSinkTests.cs` | 属性含 `agent_name` |

---

## 7. 门禁

每项任务完成后执行：

```bash
dotnet build                            # 0 警告 0 错误
dotnet test                             # 全绿
dotnet format --verify-no-changes       # 格式合规
bash scripts/check-coverage.sh          # 覆盖率达标
bash scripts/check-secrets.sh           # 无密钥
```

全部完成后额外执行：

```bash
dotnet test                             # 连跑 5 次无失败（多代理改动触及控制台状态）
```

---

## 8. 实施顺序

```
T1 契约扩展 ──┬─▶ T2 身份来源 ──▶ T3 Agent 打标 ──▶ T4 投影配对
              │                                      │
              └──────────────────────────────────────┴─▶ T6 子代理接线
                                                              │
                                        T5 控制台多代理化 ◀───┘
                                                              │
                                        T7 落盘与导出 ◀─────┘
                                                              │
                                        T8 文档同步 ◀───────┘
```

T1 必须最先做（后续全部依赖新字段）；T4 必须在 T3 之后（依赖事件被打标）；
T5 必须在 T6 之前（控制台要先能正确渲染多代理，接线才有意义）。

---

## 9. 提交划分

| 提交 | 内容 |
|---|---|
| `feat(abstractions): 轨迹记录增加执行体名称` | T1 |
| `feat(core): 运行参数增加代理名并在轨迹上打标` | T2 + T3 |
| `fix(core): 轨迹投影按代理名配对工具调用` | T4 |
| `fix(cli): 控制台渲染器支持多代理并存` | T5 |
| `feat(cli): 子代理接入共享轨迹并标注来源` | T6 |
| `feat(observability): 落盘与导出携带执行体名称` | T7 |
| `docs: 记录轨迹来源标注的契约与边界` | T8 |

---

## 10. 待确认

| 项 | 说明 | 默认处置 |
|---|---|---|
| 主代理是否默认命名 | 主代理不命名（`AgentName=null`）时，控制台与既有轨迹文件形态完全不变 | 默认不命名；需要时用 `Agent:AgentName` 显式命名 |
| 子代理名冲突 | 两个子代理同名时来源标识无法区分 | 沿用现有约束：`SubAgentRegistry` 已拒绝重名 |
| 命名空间前缀 | 是否需要 `main/researcher` 这样的层级路径 | 不需要（委派只有一层） |
| 导出侧资源属性 | 是否把代理名放进 OTLP 的 `resource` 而不是 span `attribute` | 放 attribute：同一个后端可能同时承载多个代理，资源级归不了位 |
