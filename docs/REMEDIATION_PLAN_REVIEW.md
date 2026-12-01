# 评审整改实施计划（对应 456e991..6a87d98 的评审结论）

> 输入：对 `origin/dev..HEAD`（10 个提交）做的双轴评审结论。
> Spec 来源：[CURRENT_MUST_HAVE_SCOPE.md](CURRENT_MUST_HAVE_SCOPE.md)、
> [IMPLEMENTATION_PLAN_CURRENT_SCOPE.md](IMPLEMENTATION_PLAN_CURRENT_SCOPE.md)。
> 标准来源：AGENTS.md（§3 分层、§4 编码、§5 注释、§8 安全、§9 测试、§10 提交）、docs/ARCHITECTURE.md。
> 本计划只列**要改什么、怎么改、怎么验证**，不含实现代码。

## 0. 整改顺序与原则

| 序 | 主题 | 类别 | 估时 |
|---|---|---|---|
| C1 | 嵌入模型独立配置，消除与聊天模型的配置串味 | 正确性 | 0.5d |
| C2 | 会话文件锁不再随释放删除（跨进程互斥竞态）+ 真跨进程用例 | 正确性 | 1d |
| C3 | 摘要写入轨迹、支持"摘要与原文并存"、成本写入轨迹与结果 | 规格补齐 | 1d |
| C4 | 审批默认开启、非交互环境明确提示 | 规格补齐 | 0.5d |
| C5 | 存储语义一致（回合感知的条数裁剪）+ 会话文件权限收紧 | 一致性/安全 | 0.5d |
| C6 | 结构整理：抽取守卫、统一异常通知、共享回合切分、协作者分组 | 规范整理 | 1d |
| C7 | 文档与规范同步（AGENTS §12、ARCHITECTURE、USAGE、规格文档） | 文档 | 0.5d |

原则：先修正确性，再补规格，最后整理结构；每一步"可编译 + 测试通过"方可进入下一步。

---

## 1. C1 嵌入模型独立配置

**问题**：`AddOpenAiEmbeddingModel` 再次 `Configure` 同一份 `OpenAiOptions`，
后注册者覆盖 `Model`，导致聊天模型被改成嵌入模型（已实测：`Options.Model == "embedding-model"`）。

**改动**
- 新增 `src/ReActAgent.OpenAI/OpenAiEmbeddingOptions.cs`：独立配置段 `Embedding`
  （`BaseUrl` / `ApiKey` / `Model` / `TimeoutSeconds` / `Organization` / `ExtraHeaders`）。
- `OpenAiEmbeddingModel` 改用 `OpenAiEmbeddingOptions`。
- `AddOpenAiEmbeddingModel(Action<OpenAiEmbeddingOptions>?)` 绑定独立配置，不再触碰 `OpenAiOptions`。
- CLI：绑定 `Embedding` 段（默认不注册该服务，配置项仅供显式启用时使用）。

**验收**：新增单测——同时调用 `AddOpenAiChatModel` 与 `AddOpenAiEmbeddingModel` 后，
`IOptions<OpenAiOptions>.Value.Model` 仍为聊天模型名。

---

## 2. C2 会话文件锁不再随释放删除

**问题**：锁文件使用 `FileOptions.DeleteOnClose`，A 进程释放即删除锁文件，
B 进程随后 `OpenOrCreate` 建出**另一个**锁文件 → 两进程各自持锁，跨进程互斥失效，
违反 `ISessionStore` 的"同一 sessionId 读改写原子"契约。

**改动**
- `FileSystemSessionStore`：锁文件不再 `DeleteOnClose`（锁文件常驻，大小为零字节级）。
- 抽出 `src/ReActAgent.Core/Sessions/SessionFileLock.cs`：负责锁文件路径、加锁重试与释放。
- 新增 `tests/ReActAgent.SessionProbe/`（控制台工程，无项目引用）：
  以 `FileShare.None` 打开指定锁文件并保持 N 毫秒，用于制造跨进程竞争。
- 新增跨进程用例：父进程先写出会话 → 启动子进程持有锁 → 父进程 `UpdateAsync` 必须**阻塞等待**
  而不是失败或并发进入 → 断言耗时与结果正确。

**验收**：跨进程用例稳定通过；同进程并发用例仍通过；锁文件在会话删除后保留（体积可忽略）。

---

## 3. C3 轨迹补齐（摘要与成本）

**问题**：规格要求"摘要内容同步进轨迹""轨迹与 `AgentResult` 携带估算费用"，两项都缺失。

**改动**
- `TraceEventType` 新增 `SessionSummary = 9`；`TraceEvent` 新增 `EstimatedCost`（decimal?）。
- `SummarizingSessionStore`：注入可选 `ITraceSink`，产出摘要时发出 `SessionSummary` 事件
  （含会话标识、被压缩消息数与摘要正文，摘要正文走 `SecretRedactor`）。
- `SessionOptions` 新增 `KeepOriginalMessages`（默认 false）：
  为 true 时"摘要与原文并存"（摘要消息 + 原始早期消息同时保留）。
- `AgentStep` 新增 `EstimatedCost`；`ReActAgent` 在最终答案步骤与 `TurnEnd` 事件中带上成本。

**验收**：单测断言摘要事件被发出、并存选项生效、成本出现在结果/步骤/事件三处。

---

## 4. C4 审批默认开启与提示

**问题**：规格要求"默认配置下危险操作被拒"，实际 `RequireApproval` 默认 false，
危险工具默认直接执行；且非交互环境被拒时控制台没有任何解释。

**改动**
- `ToolExecutionOptions.RequireApproval` 默认改为 `true`（库级默认即"危险操作需确认"）。
- CLI `appsettings.json` 显式写 `Approval:RequireApproval=true`（可显式改回 false 恢复旧行为）。
- CLI：启用审批但 stdin 被重定向时，在启动时打印一次明确说明
  （危险工具将被拒绝，需在交互式终端运行或显式关闭审批）。
- 拒绝时错误观测文本补充原因（无确认器 / 非交互环境 / 超时）。

**验收**：单测断言默认配置下危险工具被拒；只读工具不受影响；CLI 提示存在。

---

## 5. C5 存储语义一致与文件权限

**问题**：`InMemorySessionStore` 按条数截断且**不保 tool 配对**（既有缺陷），
`FileSystemSessionStore` 不截断 → 同会话在两种后端下语义不同。

**改动**
- `ContextTrimmer` 增加按条数裁剪 `TrimToCount`，与按字符裁剪共用同一套"回合切分"实现。
- 两种存储统一使用回合感知的裁剪：截断只丢完整回合，系统提示词保留。
- `FileSystemSessionStore` 增加 `MaxMessagesPerSession` 参数。
- 会话文件与目录权限收紧：Unix 下目录 `0700`、文件 `0600`（Windows 忽略）。

**验收**：单测断言裁剪后 tool 消息必有对应调用请求；两种存储裁剪结果一致。

---

## 6. C6 结构整理

**问题（基线气味）**：构造参数膨胀、重复的异常通知骨架、两处"回合边界"实现重复、
`ToolExecutor` 职责发散。

**改动**
- 抽出 `Core/Execution/ToolCallGuard.cs`：集中处理钩子放行、人工确认与会话授权判定，
  `ToolExecutor` 回到"解析—执行—截断—通知"。
- `ReActAgent` 的三个 `Notify*Async` 统一为一个 `SafeNotifyAsync(Func<Task>, string)`。
- `ContextTrimmer` 暴露回合切分结果，`SummarizingSessionStore` 复用它（消除重复实现）。
- 构造参数分组：`ToolExecutor` 与 `ReActAgent` 的可选协作者收进
  `ToolExecutionCollaborators` / `AgentCollaborators` 两个记录（DI 走新构造）。
- 同步更新受影响的测试与 `TestAgentFactory`。

**验收**：全量测试通过；构造参数数量下降；无重复的回合切分实现。

---

## 7. C7 文档与规范同步

- `AGENTS.md` §12 扩展点索引补 6 个新挂载点；§5.10 补"风险等级影响审批"的注释要求。
- `docs/ARCHITECTURE.md` 补新组件（文件会话存储、裁剪与摘要、钩子、审批、授权、成本估算）。
- `docs/USAGE.md` 更新审批默认值与新增配置项（`Session:KeepOriginalMessages`、`Embedding` 段）。
- `docs/CURRENT_MUST_HAVE_SCOPE.md` 记录"审批开关位于 `Approval` 段而非 `ToolOptions`"的分层理由
  （Tools 层不得引用 Core，见 AGENTS.md §3）。
- `docs/DEVELOPMENT_PLAN-STATUS.md` 追加本轮整改记录。

---

## 8. 实施状态（2026-12）

| 序 | 主题 | 状态 | 提交 |
|---|---|---|---|
| C1 | 嵌入模型独立配置 | ✅ 已完成 | `fix(openai)` |
| C2 | 会话文件锁不再随释放删除 + 真跨进程用例 | ✅ 已完成 | `fix(core)` |
| C3 | 摘要与成本进入轨迹 | ✅ 已完成 | `feat(core)` |
| C4 | 审批默认开启与明确提示 | ✅ 已完成 | `feat(core)` |
| C5 | 存储语义一致 + 文件权限收紧 | ✅ 已完成（含额外发现并修复裁剪缺陷） | `fix(core)` |
| C6 | 结构整理（守卫拆分、协作者分组、通知去重、回合切分复用） | ✅ 已完成 | `refactor(core)` |
| C7 | 文档与规范同步 | ✅ 已完成 | `docs` |

C5 执行过程中发现并修复了一个更严重的既有缺陷：`ContextTrimmer` 用两元素数组表示回合区间，
裁剪时只删掉每个回合的首尾消息，会切出"工具结果找不到对应调用请求"的非法序列；
原有测试只校验了配对的一个方向，因此没能发现。已补强为双向校验。

## 9. 无法通过代码整改的评审项（记录为已知偏离）

| 评审项 | 处置 |
|---|---|
| AGENTS §10「接口签名变更与实现变更分开提交」 | 已发生的提交无法回溯拆分；本轮起对新增端口严格遵守（端口提交先行） |
| M2-b「钩子可改写」 | 保持 v1 只观察+拒绝：改写消息会破坏 tool 配对，属有意取舍，已在规格文档记录 |
| M2-c「复用 `ToolOptions` 开关」 | 开关保留在 Core 的 `ToolExecutionOptions`（`Approval` 配置段）：Tools 层不得引用 Core（AGENTS.md §3），无法反向复用 |
| `REACT_SESSION_DIR` 环境变量入口 | 以配置项 `Session:StoragePath` 为准，不额外引入环境变量（避免两套来源） |
