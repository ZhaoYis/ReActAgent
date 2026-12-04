# 第四轮评审整改计划

> 输入：对 `6915601...HEAD` 的双轴复审结论。
> 评审报告：[REVIEW_ROUND4.md](REVIEW_ROUND4.md)。
> 本计划只列**要改什么、怎么改、怎么验证**，不含实现代码。

## 0. 任务清单

| 序 | 任务 | 类别 | 对应评审项 |
|---|---|---|---|
| R1 | `AgentBase` XML Doc 漏字修正 | 文档质量 | Std #1 |
| R2 | 消息上下文改为只读暴露 + 基类统一追加入口 | 不可变性 | Std #2、#10 |
| R3 | 基类五个入口补 `CancellationToken ct = default` | 规范 | Std #3 |
| R4 | 生命周期测试用例名与实际调用对齐 | 规范 | Std #4 |
| R5 | `docs/USAGE.md` 扩展示例补 `required Content` | 文档一致性 | Std #5、Spec #7 |
| R6 | `docs/DEVELOPMENT_PLAN.md` 补决策记录并统一项目名 | 规格兑现 | Std #6、Spec #1 |
| R7 | 钩子通知三件套迁入 `AgentBase` | 规格兑现 | Spec #2 |
| R8 | `AGENTS.md` 变更记录如实描述改动范围 | 文档质量 | Spec #3 |
| R9 | 术语统一为"最终答案"并登记术语表 | 规范 | Spec #5 |
| R10 | 架构图 Core 子图只保留实现类 | 文档一致性 | Std #7 |
| R11 | `DEVELOPMENT_PLAN-STATUS.md` §13 补记架构图与本轮修复 | 规格兑现 | Spec #4 |
| R12 | 补消息追加路径的回归测试 | 测试 | Std #2 |

## 1. R1 注释漏字

**问题**：`AgentBase.PrepareScopeAsync` 的 `<summary>` 写"装配本次任务的息"，缺"消"字。

**改动**：`src/ReActAgent.Core/AgentBase.cs` → 补字。

**验收**：`dotnet build` 通过（XML Doc 参与编译）。

## 2. R2 消息上下文只读暴露

**问题**：`AgentRunContext.Messages` 是 `List<ChatMessage>`，`ReActAgent` 直接就地追加，
违反 AGENTS §4.3（对外集合只读暴露）与评审的 Feature Envy 判断。

**改动**
- `src/ReActAgent.Core/AgentBase.cs`
  - `AgentRunContext` 由 `record` 改为 `sealed class`：内部持有 `List<ChatMessage>`，
    对外只暴露 `IReadOnlyList<ChatMessage> Messages`；
  - 新增 `protected void AppendMessage(AgentRunContext scope, ChatMessage message)`：
    消息追加入口归基类所有。
- `src/ReActAgent.Core/ReActAgent.cs`
  - 循环内四处 `messages.Add(...)` 改为 `AppendMessage(scope, ...)`；
  - `AppendObservations` 的入参由 `List<ChatMessage>` 改为 `AgentRunContext`。

**约束**：追加仍落在同一个内部列表上，`CommitSessionAsync` 的 `AppendedFrom` 切分语义不变。

**验收**
- 既有会话相关用例全绿（消息追加顺序、切分点不变）；
- 新增用例：含工具调用的执行会把助手消息与观测消息一并提交进会话。

## 3. R3 取消令牌默认值

**改动**：`AgentBase` 的 `ExecuteTaskAsync`、`PrepareScopeAsync`、`CommitSessionAsync`、
`SafeNotifyAsync`、`ExecuteWithRetryAsync` 的 `CancellationToken ct` 补 `= default`。

**验收**：`dotnet build` 通过。

## 4. R4 用例命名

**改动**：`tests/ReActAgent.Tests/Core/AgentLifecycleTests.cs`
`RunAsync_正常收敛_结果携带用量轮次会话与费用` → `ResumeAsync_正常收敛_结果携带用量轮次会话与费用`
（该用例实际调用 `ResumeAsync`）。

## 5. R5 USAGE 示例

**改动**：`docs/USAGE.md` §9.1 示例
`Task.FromResult(new AgentResult())` → `Task.FromResult(new AgentResult { Content = "示例答案" })`；
示例中的派生类签名同步为新的基类契约。

## 6. R6 DEVELOPMENT_PLAN 同步

**改动**：`docs/DEVELOPMENT_PLAN.md`
- 头部项目名 `ReActAgent-Demo` → `ReActAgent`，目录树根同步；
- §0 决策基线补两行：端口下沉（`IPromptBuilder`/`ITraceSink`/`TraceEvent` 归 Abstractions）、
  Agent 基类（`AgentBase` public abstract，成员 protected）；
- §2 目录树补 `AgentBase.cs` 与 Abstractions 的新增端口文件。

## 7. R7 钩子通知迁入基类

**问题**：规格要求 `ReActAgent` 只保留范式特有部分，钩子通知仍在子类。

**改动**：`AgentBase` 新增三个 protected 方法
（`NotifyReasoningCompletedAsync` / `NotifyTerminationAsync` / `NotifyFinalAnswerAsync`），
内部用 `Hooks` + `SafeNotifyAsync`；`ReActAgent` 删除同名私有方法并改调基类版本。

**验收**：既有钩子用例（`AgentHooksTests`）全绿。

## 8. R8/R9 规范记录与术语

**改动**
- `AGENTS.md` §5.12 术语表补"最终答案"行；
- `AGENTS.md` 规范变更记录 2026-12 条目改写为如实描述：改写 P1、新增 P7、
  同步 §5.2/§5.4/§5.5/§5.10/§5.13 与 §11；
- `src/ReActAgent.Abstractions/IAgent.cs`、`Models/AgentResult.cs`、
  `src/ReActAgent.Core/AgentBase.cs` 的"最终内容"改为"最终答案"。

## 9. R10 架构图分层

**改动**：`docs/ARCHITECTURE_DIAGRAM.md` 第 1 节 Core 子图：
`IPromptBuilder`/`ITraceSink`/`IAgentHooks`/`ISessionStore` 换成对应实现类，
端口统一由 Abstractions 子图的 PORTS 节点承载。

**验收**：图中每个端口只出现在 Abstractions 层；实现类只出现在其实现项目层。

## 10. R11/R12 进度与测试

- `docs/DEVELOPMENT_PLAN-STATUS.md` §13.1 落地内容表补"架构图"行，§13.2 补本轮修复摘要；
- `tests/ReActAgent.Tests/Core/AgentLifecycleTests.cs` 补消息追加路径回归用例。

## 11. 提交切分

一次提交只做一件事：

1. `fix(core)` 注释漏字；
2. `refactor(core)` 消息上下文只读化 + 钩子通知入基类 + 取消令牌默认值；
3. `test(core)` 用例命名修正与回归用例；
4. `docs` 示例修正、架构图分层、DEVELOPMENT_PLAN 与 AGENTS 同步。

## 12. 实施状态（2026-12）

全部 12 项任务已完成，提交切分如下：

| 提交 | 内容 |
|---|---|
| `b9e447a` | R1、R2、R3、R7（代码侧：注释漏字、消息只读化与追加入口、取消令牌默认值、钩子通知入基类） |
| `1dbf5f2` | R9 的代码侧：术语统一为"最终答案" |
| `77189eb` | R4、R12（用例命名修正 + 消息追加路径回归用例） |
| `3e36c9f` | R6、R8、R11（DEVELOPMENT_PLAN 决策、AGENTS 变更记录与术语表、进度留痕） |
| `736266f` | R5、R10（USAGE 示例修正、架构图按实现层画节点） |
| `25a8179` | 评审报告与本整改计划 |

门禁实测：`dotnet build` 0 警告 0 错误；`dotnet test --filter "Category!=Integration"` 523 用例全绿；
`dotnet format --verify-no-changes` 与 `dotnet format analyzers --verify-no-changes` 通过；
`scripts/check-coverage.sh` 全部达标（Core 87.01%）；`scripts/check-secrets.sh` 未发现疑似密钥。

## 13. 门禁

- `dotnet build`：0 警告 0 错误
- `dotnet test --filter "Category!=Integration"`：全绿
- `dotnet format --verify-no-changes`：通过
- `scripts/check-coverage.sh`、`scripts/check-secrets.sh`：通过
