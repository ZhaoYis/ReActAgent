---
description: "轨迹全链路升级的任务实施计划：任务分解、验收标准、风险与执行顺序。"
kind: "plan"
---

# 轨迹升级实施计划

对应调研与方案见 [`TRAJECTORY_RESEARCH.md`](./TRAJECTORY_RESEARCH.md)。

## 目标

把 Agent 运行时的轨迹从"四行文本 + 无结构 JSONL"升级为**全链路事件轨迹**：

1. 记录补全：时间戳、耗时、TTFT、token 用量、结构化错误、截断标记、终止原因。
2. 事件化：新增 `TraceEvent` 事件通道，承载轮次边界、模型调用跨度、工具调用配对、重试事实。
3. 落盘：JSONL 统一为带 `seq`/`timestamp`/`type` 的事件流，支持脱敏与截断。
4. 呈现：控制台在步骤输出之上叠加**时间轴概览**（TTFT 与解码分段）。

## 约束

- **向后兼容**：所有新增字段均为带默认值的 `init` 属性；`ITraceSink` 新增方法使用默认接口方法。
- **规范遵守**：公共成员 XML 文档齐全；无 `#pragma warning disable`；测试用 FluentAssertions。
- **零网络**：单元测试不访问外网。
- **一次提交一件事**：接口签名变更与实现变更分开提交。

## 任务清单

| 编号 | 提交信息 | 范围 | 验收 | 状态 |
|---|---|---|---|---|
| T0 | `docs(trajectory): 保存 DeepSeek Harness 轨迹调研与实施计划` | 两份文档 | 文档可读、含任务清单与风险表 | ✅ |
| T1 | `feat(abstractions): 扩展轨迹领域的计时、用量与错误字段` | `AgentStep`/`ToolResult`/`TokenUsage` | 编译零警告；字段默认值保持既有行为 | ✅ |
| T2 | `feat(openai): 映射缓存与推理 token 用量` | OpenAI DTO + 协议映射 | 解析 `prompt_tokens_details`/`completion_tokens_details`；缺省为 0 | ✅ |
| T3 | `feat(core): 工具执行记录耗时与错误分类` | `ToolExecutor` | 耗时与错误身份回填；截断标记与原始长度 | ✅ |
| T4 | `feat(core): 推理策略记录首字延迟与模型耗时` | 两个推理策略 + `ReasoningStep` | 流式记录首字延迟；非流式不虚构 | ✅ |
| T5 | `feat(core): 引入轨迹事件模型与事件级输出接口` | `TraceEvent`/`ITraceSink`/三个 sink | 默认接口方法保证旧实现可编译 | ✅ |
| T6 | `feat(core): 智能体主循环记录轮次、耗时、用量与终止原因` | `ReActAgent` | 步骤字段补全；事件按序发射 | ✅ |
| T7 | `feat(core): 轨迹落盘统一为带序号与时间戳的事件流` | `TracingOptions`/`JsonlTraceSink` | 事件流格式、脱敏、截断、内容增量开关 | ✅ |
| T8 | `feat(core): 模型重试与失败原因进入轨迹` | `ExponentialBackoffRetryPolicy` | 重试事件与错误身份可查 | ✅ |
| T9 | `feat(cli): 控制台轨迹呈现耗时、失败原因与 token 汇总` | `ConsoleRenderer` | 实时输出含耗时/失败/用量 | ✅ |
| T10 | `feat(core): 轨迹投影生成时间线片段` | `TrajectoryProjection` | 由事件投影出可渲染的时间线片段 | ✅ |
| T11 | `feat(cli): 控制台输出轨迹时间轴概览` | 时间轴渲染 + `Program` 装配 + 配置 | 时间轴按真实时间绘制，缺失数据显示"—" | ✅ |
| T12 | `docs(trajectory): 同步架构、使用与进度文档` | `ARCHITECTURE`/`USAGE`/`STATUS` | 与实现一致 | ✅ |

## 执行顺序与依赖

```
T0 → T1 → T2 → T3 → T4 → T5 → T6 → T7 → T8 → T9 → T10 → T11 → T12
```

- T5 必须先于 T6：主循环要发射事件，先要有事件模型与接口。
- T10 必须先于 T11：时间轴渲染消费投影结果。
- T7 依赖 T5 的事件模型与 T6 填充的字段。

## 每步门禁

1. `dotnet build` 零警告。
2. `dotnet test` 全绿（新增测试必须覆盖本次行为）。
3. `dotnet format --verify-no-changes` 通过。
4. 提交信息符合 Conventional Commits，scope 取项目名。

## 验收场景（最终手工验证）

| 场景 | 预期 | 状态 |
|---|---|---|
| 单轮问答 | 控制台出现思考/行动/观测/结论 + 耗时；结尾输出时间轴与 token 汇总 | ✅ |
| 工具失败 | 观测行显示失败原因与错误身份；时间轴中该段标记为失败 | ✅ |
| 模型重试 | 轨迹出现重试事件；时间轴显示重试等待段 | ✅ |
| JSONL 落盘 | 每行含 `seq`/`timestamp`/`type`；内容增量默认不落盘；密钥形态被脱敏 | ✅ |
| 长输出 | 观测被截断且记录 `IsTruncated` 与原始长度 | ✅ |

> 验证方式：单元测试（341 项）覆盖上述场景的判定逻辑；
> 时间轴的实际渲染效果通过固定宽度渲染快照人工核对。

## 风险与对策

见 [`TRAJECTORY_RESEARCH.md` 第四节](./TRAJECTORY_RESEARCH.md#四风险登记)。
任务执行期间若出现与该表不符的新风险，先记录再处置，不在本次改动中扩大范围。
