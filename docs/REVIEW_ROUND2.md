# 第二轮评审报告与处置记录

> 评审对象：`33e2e9d..804cba0`（17 个提交）。
> 评审方式：双轴（Standards / Spec）独立走查。
> 标准来源：`AGENTS.md`、docs/ARCHITECTURE.md、docs/REVIEW_CHECKLIST.md。
> 规格来源：`docs/CURRENT_MUST_HAVE_SCOPE.md`、`docs/IMPLEMENTATION_PLAN_CURRENT_SCOPE.md`、
> `docs/REMEDIATION_PLAN_REVIEW.md`。
> 整改计划与状态：[REMEDIATION_PLAN_REVIEW2.md](REMEDIATION_PLAN_REVIEW2.md)。

## 1. 评审结论摘要

Standards 8 项（3 项硬性违反 + 5 项基线气味），Spec 7 项（4 项缺失/部分 + 1 项越界 + 2 项实现问题）。

## 2. 逐项处置

### Standards

| # | 发现 | 处置 | 证据 |
|---|---|---|---|
| 1 | AGENTS §10「接口签名变更与实现变更分开提交」被违反（`4eefeb8` 等） | **无法回溯**：相关提交已推送，不能重写历史。本轮起严格执行：F1 只提交契约、F2 提交实现；F4 只提交可见性收窄 | `6f841a7` / `76c7005` / `d2c4943` |
| 2 | 「观测」术语被挪用于会话摘要（`TraceEvent.Observation`） | **已修复**：`TraceEvent` 新增 `Summary` 字段，摘要事件改写该字段，`Observation` 保持为空 | `6f841a7` + `76c7005` |
| 3 | 跨进程用例在探针缺失时"空跑通过"（实测 33ms 通过 vs 1s 真正验证） | **已修复**：探针成为测试工程的构建依赖；定位器覆盖 Debug/Release；缺失时显式失败并给出提示 | `f984cd5` |
| 4 | `ToolExecutor` 与 `ToolCallGuard` 各持同一份 `ToolExecutionOptions` | **已修复**：审批策略拆出独立的 `ToolApprovalOptions`，执行器只留执行期参数 | `f2a7bee` |
| 5 | 协作者打包类型属于投机式泛化 | **保留现状**：它解决的是评审确认的真实问题（构造参数膨胀），随协作者增长收益会扩大；记录理由而非删除 | — |
| 6 | `ToolCallGuard`/`GuardDecision` 是 public 但仅内部使用 | **已修复**：收窄为 `internal` | `d2c4943` |
| 7 | 「`GetOrCreateAsync` 每次读都写盘」 | **撤销**：复核实现后确认文件存在且未过期时直接返回、不写盘；评审判断有误 | — |
| 8 | 锁文件残留未文档化 | **已修复**：USAGE 补充说明（含"不随会话删除而移除"的原因） | `ae6ab42` |

### Spec

| # | 发现 | 处置 | 证据 |
|---|---|---|---|
| 1 | USAGE 描述了 CLI 根本不读取的 `Embedding` 配置段 | **已修复**：移除该配置表，改为在「作为库使用」一节说明库级用法 | `ae6ab42` |
| 2 | 整改计划 C2 要求 `SessionFileLock` 负责锁文件路径，实际未下沉 | **已修复**：新增 `SessionFileLock.GetLockPath` | `05999e2` |
| 3 | 跨进程续接的验证不可靠 | **已修复**：同 Standards #3 | `f984cd5` |
| 4 | 审批默认开启带来的行为破坏未在 README 标注 | **已修复**：README 新增"危险操作的人工确认"小节 | `ae6ab42` |
| 5 | 一个提交里混了两件事（`86c4640`） | **无法回溯**：提交已推送；本轮起契约与实现分提交 | — |
| 6 | `OpenAiEmbeddingOptions` 在 CLI 侧无消费方 | **已修复**：文档改为库级用法说明，不再暗示 CLI 支持 | `ae6ab42` |
| 7 | 跨进程等待预算硬编码 2s 且不可配置 | **已修复**：`SessionOptions.LockTimeout`（默认 10s）可配置，预算耗尽抛存储异常 | `05999e2` |

## 3. 本轮新增的验证

| 用例 | 覆盖点 |
|---|---|
| `SessionLockTests.锁文件路径与会话文件同目录且命名规则稳定` | F6 路径推导 |
| `SessionLockTests.等待预算耗尽_抛出存储异常而不是无限等待` | F5 预算 |
| `SummaryTraceTests`（补充断言） | F2 摘要走 `Summary`、`Observation` 为空 |
| `FileSystemSessionStoreCrossProcessTests`（改为显式失败） | F7 不再空跑 |

## 4. 门禁

- `dotnet build`：0 警告 0 错误
- `dotnet test`：468 单测 + 8 集成测试全绿
- `dotnet format --verify-no-changes`：通过
- `scripts/check-coverage.sh`：Abstractions / Core / OpenAI / Tools 全部达标
- `scripts/check-secrets.sh`：未发现疑似密钥
