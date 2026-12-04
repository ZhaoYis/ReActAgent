# 优化计划（2026-12 第 1 轮）

> 输入：全项目检查（构建 / 测试 / 覆盖率 / 格式 / 文档一致性 / 并发与安全走查）的结论。
> 本计划逐项列出**要改什么、怎么改、怎么验证**，不含实现代码。
> 执行顺序即任务顺序；每完成一项即跑一次相关测试，全部完成后跑全量门禁。

## 0. 任务清单

| 序 | 任务 | 类别 | 涉及文件 | 状态 |
|---|---|---|---|---|
| T1 | `HttpTool` 风险判定与执行默认值对齐 | 行为一致性 | `src/ReActAgent.Tools/BuiltIn/HttpTool.cs` | ✅ |
| T2 | Shell 工具黑名单绕过加固（允许列表模式 + 解释器入口拦截） | 安全 | `ToolOptions.cs`、`ShellTool.cs`、`docs/USAGE.md` | ✅ |
| T3 | 会话存储 `GetOrCreateAsync` 未持锁导致的消息丢失竞态 | 并发正确性 | `FileSystemSessionStore.cs`、`InMemorySessionStore.cs` | ✅ |
| T4 | `ListSessionIdsAsync` 全量读取会话文件 | 效率 | `FileSystemSessionStore.cs`、`SessionFileCodec.cs` | ✅ |
| T5 | 重试事件时长语义澄清 | 文档/可观测 | `src/ReActAgent.Abstractions/Models/TraceEvent.cs` | ✅ |
| T6 | 历史评审记录缺少索引 | 文档 | `docs/DEVELOPMENT_PLAN-STATUS.md` | ✅ |

## 1. T1 — `HttpTool` 风险判定与执行默认值对齐

**问题**：`HttpTool.ExecuteAsync` 把缺省的 `method` 解析为 `GET`（只读），
但 `GetRisk` 在参数里找不到 `method` 时返回 `Mutating`。
模型发 `{"url":"https://example.com"}` 这种纯只读请求时，
仍会触发人工确认弹窗——与"只读工具不受影响"的产品描述不符。

**改动**：`GetRisk` 在 `method` 缺失或为空白时按 `GET`（只读）处理，
与 `ExecuteAsync` 的默认值对齐；只有**参数无法解析为 JSON 对象**时才回落 `Mutating`。

**不变**：安全方向不变——判定不出确切方法时仍按有副作用处理。

**验证**：`ToolRiskTests` 补
「无 method 字段 → ReadOnly」「method 为空串 → ReadOnly」两条；
已有的「POST → Mutating」「非法 JSON → Mutating」保持不变。

## 2. T2 — Shell 工具黑名单绕过加固

**问题**：黑名单只按**命令名**匹配（`ShellTool` 取 `arguments[0]` 的文件名），
因此 `sh -c "rm -rf /"`、`env FOO=1 rm x` 这类**通过解释器/启动器间接调用黑名单命令**的写法可以绕过。
默认黑名单也缺少这类通用入口。

**改动**：

1. `ToolOptions` 新增 `ShellAllowedCommands`（允许列表，默认空）。
   非空时启用**允许列表模式**：只有名单内的命令名可以执行，
   黑名单让位于用户显式授权（名单是用户自己写的，授权范围由用户负责）。
   名单为空时保持原有黑名单语义，两种模式互不干扰。
2. 默认黑名单补充**命令解释器与启动器**这一类通用绕过入口：
   `sh`、`bash`、`zsh`、`dash`、`ksh`、`csh`、`tcsh`、`env`、`xargs`、`eval`、`exec`、
   `nohup`、`setsid`、`sudo`、`doas`、`timeout`、`nice`、`ionice`。
   这些命令作为 agent 的顶层调用几乎无用，拦截它们不影响工具的可用性。
3. `docs/USAGE.md` 明确写出黑名单的**能力边界**：
   黑名单按命令名匹配，参数层面的破坏性用法（`find -delete`、`sed -i`、`python -c`）
   只能靠允许列表模式挡住；需要更强约束时配置 `Tools:ShellAllowedCommands`。

**不变**：`Tools:EnableShellTool` 默认仍为 `false`；
`run_shell` 的风险等级仍是 `Dangerous`，仍然每次都要人工确认。

**验证**：`ShellToolTests` 补

- `sh -c "rm -rf /"` → 拒绝（黑名单）
- `env FOO=1 rm x` → 拒绝（黑名单）
- 允许列表模式：`ShellAllowedCommands=["ls"]` 时 `cat` 被拒
- 允许列表模式：`ShellAllowedCommands=["ls","sh"]` 时 `sh` 放行（允许列表优先于黑名单）

## 3. T3 — 会话存储 `GetOrCreateAsync` 未持锁

**问题**：`GetOrCreateAsync` 在会话不存在时**直接写盘/写字典，且不持锁**。
与持锁的 `UpdateAsync` 并发时，创建写入可能落在更新写入之后，
把刚写入的消息覆盖成空会话——整段历史丢失。
跨进程续接正是文件存储的卖点，这个竞态必须消除。

**改动**：

1. `FileSystemSessionStore.GetOrCreateAsync`：`File.Exists` 为假时，
   先取会话锁，再**二次检查**文件是否已被其它进程创建，被创建则改走读取路径，
   只有确实不存在才写盘。
2. `InMemorySessionStore.GetOrCreateAsync`：在会话级锁内做
   "查 → 没有则建 → 写"，避免与 `UpdateAsync` 互相覆盖。

**验证**：新增回归用例——先写失败测试（并发 `GetOrCreateAsync` 与 `UpdateAsync`，
断言更新写入的消息未丢失），确认在修复前失败、修复后通过。

## 4. T4 — `ListSessionIdsAsync` 全量读取会话文件

**问题**：列举会话时把每个会话文件**完整读进内存**再解析出 `sessionId`。
按默认配置（1000 个会话 × 单文件上限 5 MB），一次 `/sessions` 最坏读 5 GB。

**改动**：`SessionFileCodec` 增加基于 `Utf8JsonReader` 的增量读取，
只解析出文件头部的 `sessionId` 字段即停止；前缀未命中时回落到整文件读取，
保证列举结果与现在完全一致。

**验证**：

- 现有 `ListSessionIdsAsync_返回全部会话标识` 保持通过。
- 新增用例：会话文件体积很大时，列举只读取文件头部
  （用"读完前缀即抛异常"的流验证不会被整文件读取）。

## 5. T5 — 重试事件时长语义澄清

**结论**：不构成缺陷。`TraceEvent.DurationMs` 的文档是"该事件覆盖的时长"，
对 `ModelRetry` 事件而言就是退避等待时长，时间轴把它画成 ◆ 条是自洽且有信息量的。

**改动**：在 `TraceEventType.ModelRetry` 的成员注释里写明
"`DurationMs` 表示退避等待时长，不是本次模型调用的耗时"，消除歧义。

**验证**：无需新增用例（纯注释变更）。

## 6. T6 — 历史评审记录缺少索引

**问题**：`docs/` 下有 7 份历史评审/整改记录
（`REVIEW_ROUND2/3/4.md`、`REMEDIATION_PLAN_REVIEW{,2,3,4}.md`），
都被 `DEVELOPMENT_PLAN-STATUS.md` 引用为整改审计轨迹，但没有任何索引，
读者只能靠全文搜索找到它们。

**改动**：在 `docs/DEVELOPMENT_PLAN-STATUS.md` 增加"历史评审记录"索引小节，
逐份列出文件与用途。**文件本身保留原位**——移动会打断既有链接，
而它们是整改过程的审计证据，不属于"不再需要的内容"。

**验证**：无需新增用例（纯文档变更）。

## 7. 门禁

全部任务完成后执行：

```bash
dotnet build                # 0 警告 0 错误
dotnet test                 # 全绿（含集成测试自动跳过）
dotnet format --verify-no-changes
bash scripts/check-coverage.sh
bash scripts/check-secrets.sh
```
