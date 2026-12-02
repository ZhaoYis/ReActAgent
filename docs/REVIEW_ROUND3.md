# 第三轮评审报告与处置记录

> 评审对象：`804cba0..88630fc`（8 个提交）。
> 标准来源：`AGENTS.md`、docs/ARCHITECTURE.md、docs/TRAJECTORY_RESEARCH.md。
> 规格来源：`docs/REMEDIATION_PLAN_REVIEW2.md`、`docs/CURRENT_MUST_HAVE_SCOPE.md`。
> 整改计划与状态：[REMEDIATION_PLAN_REVIEW3.md](REMEDIATION_PLAN_REVIEW3.md)。

## 1. 评审结论摘要

Standards 8 项（1 项真实缺陷 + 2 项规范违反 + 5 项基线气味），Spec 2 项
（均为"摘要与成本未真正进入可复核的轨迹文件"这一事实从规格角度的陈述）。

## 2. 逐项处置

### Standards

| # | 发现 | 处置 | 证据 |
|---|---|---|---|
| 1 | `JsonlTraceSink` 丢弃 `Summary`/`EstimatedCost`，且未映射 `SessionSummary` → 摘要事件在 JSONL 里退化为 `type:"unknown"` | **已修复**：补类型映射与两个字段，并加回归测试 | `b44da04` |
| 2 | 新增测试方法名缺少方法名前缀（AGENTS §9） | **已修复**：两个用例补前缀 | `8335949` |
| 3 | 提交切分违规 | **本轮未再发生**：契约与实现分提交 | — |
| 4 | `AddReActAgent` 的配置委托涨到 6 个 | **已修复**：只保留一个委托，其余走 `services.Configure<T>` | `516891d` |
| 5 | 锁预算换算的 int 溢出边界 | **已修复**：用 long 计算并钳制上限 | `8335949` |
| 6 | CLI 写死 `"Approval:RequireApproval"` 字面量 | **已修复**：审批配置只绑定一次，提示与容器读同一份 | `516891d` |
| 7 | 破坏性变更缺迁移指引 | **已修复**：USAGE 新增「迁移提示」小节（旧写法 → 新写法对照表） | `docs` |
| 8 | `appsettings.json` 的 `Session` 段缺 `LockTimeout` | **已修复**：显式列出 | `516891d` |

### Spec

| # | 发现 | 处置 |
|---|---|---|
| 1 | M1-a「摘要内容同步进轨迹可复核」在文件轨迹上未兑现 | **已修复**：摘要正文与事件类型进入 JSONL，附回归测试 |
| 2 | M2-d「轨迹与 `AgentResult` 携带估算费用」在文件轨迹上未兑现 | **已修复**：`estimatedCost` 进入 JSONL |
| 3 | 整改计划 F1–F10 的完成情况 | 全部达成 ✓ |
| 4 | 越界检查 | 本轮 7 个提交全部落在整改计划条目内 ✓ |
| 5 | `LockTimeout` 未进配置清单 | **已修复**：同 Standards #8 |

## 3. 本轮新增的验证

| 用例 | 覆盖点 |
|---|---|
| `JsonlTraceSinkTests.写入摘要事件_类型与摘要正文都进入轨迹文件` | G1：类型映射 + `summary` + `estimatedCost` |
| `SessionLockBudgetTests.AcquireAsync_预算极大_不会因整数溢出而立即失败` | G3：溢出钳制 |
| `ServiceCollectionExtensionsTests.AddReActAgent_宿主用Configure覆盖会话容量/审批开关_选项按配置生效` | G5：新的配置入口 |
| `ServiceCollectionExtensionsTests.AddReActAgent_未覆盖时审批默认开启` | 默认值不被误改 |

## 4. 门禁

- `dotnet build`：0 警告 0 错误
- `dotnet test`：473 单测 + 8 集成测试全绿
- `dotnet format --verify-no-changes`：通过
- `scripts/check-coverage.sh`、`scripts/check-secrets.sh`：通过
