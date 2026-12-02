# 第二轮评审整改计划

> 输入：对 `33e2e9d..HEAD`（17 个提交）的双轴评审结论。
> 评审报告要点：Standards 8 项（3 项硬性违反 + 5 项基线气味）、Spec 7 项。
> 本计划只列**要改什么、怎么改、怎么验证**，不含实现代码。
> 原则沿用上一轮：先修正确性与规范硬伤，再补文档；每步"可编译 + 测试通过"方可进入下一步。

## 0. 任务清单

| 序 | 任务 | 类别 | 估时 | 对应评审项 |
|---|---|---|---|---|
| F1 | `TraceEvent` 新增 `Summary` 字段（仅契约变更，独立提交） | 规范硬伤 | 0.2d | Standards #2 |
| F2 | 摘要正文改用 `Summary`，不再占用 `Observation` | 规范硬伤 | 0.2d | Standards #2 |
| F3 | 审批策略拆出独立的 `ToolApprovalOptions` | 基线气味 | 0.5d | Standards #4 |
| F4 | `ToolCallGuard` / `GuardDecision` 收敛为 `internal` | 基线气味 | 0.2d | Standards #6 |
| F5 | 跨进程锁等待预算可配置 | 规格实现 | 0.3d | Spec #7 |
| F6 | `SessionFileLock` 负责锁文件路径推导 | 规格实现 | 0.2d | Spec #2 |
| F7 | 跨进程用例不再"空跑通过" | 规范硬伤 | 0.5d | Standards #3 / Spec #3 |
| F8 | USAGE 修正：移除未生效的 `Embedding` 配置段，补锁与审批说明 | 文档 | 0.3d | Spec #1 / #6 / Standards #8 |
| F9 | README 补充人工确认与危险操作默认拒绝说明 | 文档 | 0.2d | Spec #4 |
| F10 | 评审发现与处置留痕 | 文档 | 0.2d | 全部 |

## 1. F1 `TraceEvent` 新增 `Summary` 字段

**问题**：会话摘要正文被写进 `TraceEvent.Observation`，而 AGENTS §5.12 规定"观测"专指工具结果回喂。

**改动**
- `src/ReActAgent.Core/Observability/TraceEvent.cs`：新增 `public string? Summary { get; init; }`，文档说明
  "会话摘要正文，仅 `SessionSummary` 事件有值"。

**提交切分**：按 AGENTS §10，公开契约变更单独成一次提交，实现改动放在下一次提交（F2）。

**验收**：编译通过；本提交内不改变任何行为（字段尚无写入方）。

## 2. F2 摘要正文改用 `Summary`

**改动**
- `src/ReActAgent.Core/Sessions/SummarizingSessionStore.cs`：摘要事件改写 `Summary = ...`，不再写 `Observation`。

**验收**：新增/调整单测断言摘要事件走 `Summary` 且 `Observation` 为空；既有轨迹测试全绿。

## 3. F3 审批策略拆出独立的 `ToolApprovalOptions`

**问题**：`ToolExecutor` 与 `ToolCallGuard` 各持有同一份 `ToolExecutionOptions`，配置语义被拆到两个类。

**改动**
- 新增 `src/ReActAgent.Core/Execution/ToolApprovalOptions.cs`：`RequireApproval`（默认 true）、`ApprovalTimeout`。
- `ToolExecutionOptions` 移除 `RequireApproval` / `ApprovalTimeout`，只保留执行期参数
  （`Timeout` / `AllowParallel` / `MaxOutputChars`）。
- `ToolCallGuard` 改持 `ToolApprovalOptions`；`ToolExecutor` 只保留执行期参数。
- 依赖注入：新增 `Configure<ToolApprovalOptions>`，CLI 的 `Approval` 配置段改为绑定该类型。

**验收**：`ToolApprovalOptions` 默认 `RequireApproval=true` 的行为用例保持通过；CLI 配置绑定用例覆盖新段。

## 4. F4 守卫相关类型收敛为 `internal`

**改动**：`ToolCallGuard`、`GuardDecision` 由 `public` 改为 `internal`（仅 Core 内部使用，不属于宿主契约）。

**验收**：编译通过；无外部引用（`grep` 确认）。

## 5. F5 跨进程锁等待预算可配置

**问题**：跨进程等待预算硬编码 40×50ms≈2s，不可配置；持锁方稍慢就会抛存储异常。

**改动**
- `SessionOptions` 新增 `LockTimeout`（默认 10 秒），语义明确为"等待其它进程释放会话锁的最长时间"。
- `FileSystemSessionStore` 接收该参数；`SessionFileLock.AcquireAsync` 按预算重试（次数由预算推导，不再硬编码）。

**验收**：单测覆盖"预算耗尽后抛出 `SessionStorageException`"；默认预算下既有并发用例通过。

## 6. F6 `SessionFileLock` 负责锁文件路径推导

**问题**：整改计划 C2 要求守卫负责"锁文件路径"，实际路径拼接仍留在存储实现里。

**改动**：`SessionFileLock` 提供 `GetLockPath(string sessionFilePath)`；存储实现只传会话文件路径。

**验收**：单测断言锁文件与会话文件同目录且命名规则稳定。

## 7. F7 跨进程用例不再"空跑通过"

**问题**：探针工程缺失时用例直接 `return`，不产生断言；`dotnet test tests/ReActAgent.Tests`
不构建探针工程 → 关键保证在多数运行姿势下未被验证（实测：缺失时 33ms 通过，存在时 1s 通过）。

**改动**
- 测试工程增加对 `ReActAgent.SessionProbe` 的 `ProjectReference`（`ReferenceOutputAssembly=false`）：
  探针成为构建依赖，始终被构建。
- 定位器同时查找 `bin/Debug` 与 `bin/Release` 下的探针产物。
- 找不到探针时**显式失败**并给出可执行的提示（构建依赖已保证它存在，缺失即构建问题）。

**验收**：删除探针产物后重跑 → 用例失败并提示原因；正常构建下用例通过且确实起了子进程。

## 8. F8 USAGE 修正

**改动**
- 移除「### Embedding 段」配置表（CLI 从不绑定该段）：改为在「作为库使用」一节说明
  `AddOpenAiEmbeddingModel` 的独立配置类型 `OpenAiEmbeddingOptions`。
- Session 段补充 `LockTimeout` 与"会话删除后锁文件保留"的说明。
- Approval 段补充"默认拒绝"的后果与关闭方式（已有，补一句非交互场景提示）。

**验收**：文档中不再出现 CLI 读取不到的配置项。

## 9. F9 README 补充审批说明

**改动**：README 增加"危险操作需要人工确认"小节：默认拒绝、只读工具不受影响、
非交互终端的处理、关闭方式。

## 10. F10 留痕

- 新增 `docs/REVIEW_ROUND2.md`：本轮评审的发现与逐项处置（含"复核后撤销"的项）。
- 更新 `docs/REMEDIATION_PLAN_REVIEW.md` 的实施状态。

## 10.1 实施状态（2026-12）

| 序 | 任务 | 状态 | 提交 |
|---|---|---|---|
| F1 | `TraceEvent` 新增 `Summary`（契约先行） | ✅ | `feat(core)` |
| F2 | 摘要正文改用 `Summary` | ✅ | `fix(core)` |
| F3 | 审批策略拆出 `ToolApprovalOptions` | ✅ | `refactor(core)` |
| F4 | 守卫类型收敛为 `internal` | ✅ | `refactor(core)` |
| F5+F6 | 锁等待预算可配置 + 锁路径归守卫 | ✅ | `feat(core)` |
| F7 | 跨进程用例不再空跑 | ✅ | `fix(tests)` |
| F8 | USAGE 修正 | ✅ | `docs` |
| F9 | README 补审批说明 | ✅ | `docs` |
| F10 | 留痕 | ✅ | `docs` |

F7 验证：删除探针产物后以 `--no-build` 运行，用例**失败**并提示"未找到跨进程锁探针"；
正常构建下用例通过且耗时约 1 秒（确实启动了子进程），不再是毫秒级空跑。

## 11. 复核后撤销的评审项

| 评审项 | 处置 | 依据 |
|---|---|---|
| Standards #7「`GetOrCreateAsync` 每次读都写盘」 | **撤销** | 复核实现：文件存在且未过期时直接返回，不写盘；只有创建/过期重建时才落盘。评审时的判断有误 |
| Standards #5「协作者打包类型属于投机式泛化」 | **保留现状** | 它解决的是评审中确认的真实问题（构造参数膨胀），成员继续增长时收益会扩大；记录理由而非删除 |
| Standards #1 / Spec #5「提交切分违规」 | **无法回溯** | 相关提交已推送，不能重写历史；本轮起严格执行：公开契约变更单独成提交（F1/F4），实现随后（F2/F3/F6） |
