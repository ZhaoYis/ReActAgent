# 第四轮评审报告与处置记录

> 评审对象：`6915601...HEAD`（19 个提交，含架构图与 Agent 基类抽取系列）。
> 标准来源：`AGENTS.md`、`REVIEW.md`、`docs/ARCHITECTURE.md`、`docs/DEVELOPMENT_PLAN.md`。
> 规格来源：`AGENTS.md` 规范变更记录（2026-12 两条）、`docs/DEVELOPMENT_PLAN-STATUS.md` §13、
> `docs/ARCHITECTURE.md` §2「Agent 基类与范式扩展」。
> 整改计划与状态：[REMEDIATION_PLAN_REVIEW4.md](REMEDIATION_PLAN_REVIEW4.md)。

## 1. 评审结论摘要

Standards 11 项（硬性违规 7、基线气味 4）；Spec 8 项（缺失 3、越界 3、实现不当 2）。

两条轴各自最重的问题：

- Standards：`docs/ARCHITECTURE_DIAGRAM.md` 把已下沉到 Abstractions 的端口仍画在 Core 层，
  与同文件 PORTS 节点及实际文件位置矛盾（F1 文档撒谎）。
- Spec：`docs/USAGE.md` 的扩展示例 `new AgentResult()` 缺 `required Content`，示例代码无法编译。

## 2. 逐项处置

### Standards

| # | 发现 | 处置 | 证据 |
|---|---|---|---|
| 1 | `AgentBase.PrepareScopeAsync` 的 XML Doc 漏字（"装配本次任务的息"） | **已修复**：补为"消息" | `R1` |
| 2 | `AgentRunContext.Messages` 暴露可变 `List<ChatMessage>`，`ReActAgent` 就地追加 | **已修复**：对外只读暴露 + 基类统一追加入口 | `R2`、`R6` |
| 3 | 基类 protected 方法的 `CancellationToken ct` 缺 `= default` | **已修复**：五个入口补默认值 | `R3` |
| 4 | `AgentLifecycleTests` 用例名写 `RunAsync_` 但实际调用 `ResumeAsync` | **已修复**：改名 | `R7` |
| 5 | `docs/USAGE.md` 示例 `new AgentResult()` 缺 `required Content` | **已修复**：补 `Content` 并对齐新 API | `R8` |
| 6 | `AGENTS.md` 改了 §3/§5/§12/§13，`docs/DEVELOPMENT_PLAN.md` 未同步 | **已修复**：补决策记录并统一项目名 | `R9` |
| 7 | 架构图 Core 子图仍列 `IPromptBuilder`/`ITraceSink`/`IAgentHooks`/`ISessionStore` | **已修复**：Core 子图只保留实现类 | `R13` |
| 8 | `AgentBase` 职责聚合、预留范式扩展点 | **不修**：规格明确要求该扩展点（§13.1 落地内容表 + ARCHITECTURE.md §2），仓库规范优先于基线气味 | — |
| 9 | `TrimContext`/`EmitEvent`/`SafeNotifyAsync` 属薄转发 | **不修**：这三个是 ARCHITECTURE.md §2 规定的基类扩展点，删掉即违反规格 | — |
| 10 | `ReActAgent` 直接改写基类持有的 `scope.Messages` | **已修复**：改为经基类 `AppendMessage` 追加（与 #2 同批） | `R2`、`R6` |
| 11 | `TraceEventType.ContentDelta` 为预留成员 | **不修**：该成员早于本轮存在，本轮只做文件搬迁；且注释已说明"实际轨迹里不会出现" | — |

### Spec

| # | 发现 | 处置 |
|---|---|---|
| 1 | `DEVELOPMENT_PLAN.md` 无端口下沉与 Agent 基类的记载 | **已修复**：新增决策小节 |
| 2 | 钩子通知三件套仍留在 `ReActAgent`，未完全归入基类 | **已修复**：迁入 `AgentBase` |
| 3 | `AGENTS.md` 变更记录只写"新增 P7"，实际重写了 P1 与多个小节 | **已修复**：变更记录如实描述改动范围 |
| 4 | 架构图、README/AGENTS 索引、标题改名超出 §13.1 落地内容表 | **已处理**：架构图是本轮明确交付物，改为在 §13 落地内容表中补记，使规格与实现一致 |
| 5 | `IAgent` 用"最终内容"、`ReActAgent` 用"最终答案"，违反 P6 术语统一 | **已修复**：统一为"最终答案"，并在 AGENTS.md §5.12 术语表补该词 |
| 6 | `ILogger<ReActAgent>` 改为基类 `ILogger`，声称日志类别变化 | **已核实不改**：DI 解析的是 `ILogger<ReActAgent>` 实例，类别仍是 `ReActAgent.Core.ReActAgent`；静态类型不影响实例类别 |
| 7 | `docs/USAGE.md` 示例缺 `required Content` | **已修复**：同 Standards #5 |
| 8 | 工作区把 `ComposeSystemPrompt`/`MergeSession`/`CreateTimeBudget` 降为 private 并引入尾随空白 | **已修复**：恢复 protected、清理空白与成员顺序（该状态已随 `1262996` 进入 HEAD） |

## 3. 门禁

- `dotnet build`：0 警告 0 错误
- `dotnet test --filter "Category!=Integration"`：523 用例全绿（原 522 + 新增 1 条消息追加路径回归用例）
- `dotnet format --verify-no-changes` 与 `dotnet format analyzers --verify-no-changes`：通过
- `scripts/check-coverage.sh`：全部达标（Core 87.01%、OpenAI 84.09%、Tools 85.96%）
- `scripts/check-secrets.sh`：未发现疑似密钥
