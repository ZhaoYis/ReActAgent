# 第三轮评审整改计划

> 输入：对 `804cba0..88630fc`（8 个提交）的双轴复审结论。
> 评审报告：Standards 8 项（最重：`JsonlTraceSink` 丢弃新增字段、摘要事件退化为 `type:"unknown"`）、
> Spec 2 项（最重：摘要与成本未真正进入可复核的轨迹文件）。
> 本计划只列**要改什么、怎么改、怎么验证**，不含实现代码。

## 0. 任务清单

| 序 | 任务 | 类别 | 估时 | 对应评审项 |
|---|---|---|---|---|
| G1 | `JsonlTraceSink` 贯通摘要与成本字段 + 事件类型映射 | 规格兑现 | 0.5d | Std #1 / Spec #1、#2 |
| G2 | 测试方法名补方法名前缀 | 规范 | 0.1d | Std #2 |
| G3 | `SessionFileLock` 预算换算溢出钳制 | 边界缺陷 | 0.2d | Std #5 |
| G4 | 审批配置单一来源（CLI 不再写死段名字面量） | 气味 | 0.2d | Std #6 |
| G5 | `AddReActAgent` 配置委托归组（只保留一个入口，其余走 `services.Configure<T>`） | 气味 | 0.5d | Std #4 |
| G6 | `appsettings.json` 的 `Session` 段补 `LockTimeout` | 一致性 | 0.1d | Std #8 / Spec #5 |
| G7 | 迁移指引与配置来源说明（USAGE / REVIEW_ROUND3） | 文档 | 0.3d | Std #7 |

## 1. G1 轨迹文件贯通摘要与成本

**问题**：`JsonlTraceSink` 的载荷是手工白名单，`TraceEvent.Summary` / `EstimatedCost` 未被写入；
`EventTypeName` 也缺少 `SessionSummary` 分支 → 摘要事件在 JSONL 里退化为 `{"type":"unknown"}`。

**改动**
- `src/ReActAgent.Core/Observability/JsonlTraceSink.cs`
  - `EventTypeName` 补 `TraceEventType.SessionSummary => "session.summary"`；
  - 事件载荷补 `summary`（文本）与 `estimatedCost`（数值）两个字段。
- 文档：`docs/USAGE.md` 的 JSONL 字段说明补这两项；`docs/TRAJECTORY_RESEARCH.md` 的格式示例同步。

**验收**
- 新增单测：写入一条摘要事件 → JSONL 行含 `"type":"session.summary"` 与 `"summary":"…"`；
- 新增单测：写入带 `EstimatedCost` 的事件 → JSONL 行含 `"estimatedCost"`；
- 既有 JSONL 测试全绿（字段只增不改，不升 `schemaVersion`）。

## 2. G2 测试方法命名

**改动**：`SessionLockTests` 的两个方法补方法名前缀：
- `锁文件路径与会话文件同目录且命名规则稳定` → `GetLockPath_锁文件与会话文件同目录_命名规则稳定`
- `等待预算耗尽_抛出存储异常而不是无限等待` → `AcquireAsync_等待预算耗尽_抛出存储异常`

**验收**：命名符合 AGENTS §9「方法名_场景_预期」。

## 3. G3 预算换算溢出钳制

**改动**：`SessionFileLock` 用 `long` 计算重试次数并钳制上限（避免 `timeout` 极大时 int 溢出为负导致立即失败）。

**验收**：新增单测——极大预算（> 24 天）不触发溢出，行为仍为"按预算等待"。

## 4. G4 审批配置单一来源

**改动**：CLI 先把 `Approval` 段绑定到 `ToolApprovalOptions` 实例，
后续的提示判断与容器配置**都读这一份**，不再出现字面量 `"Approval:RequireApproval"`。

**验收**：单测/静态检查确认 CLI 中不再出现该字面量；行为不变（非交互提示仍打印）。

## 5. G5 `AddReActAgent` 配置委托归组

**问题**：6 个配置委托参数 → 每新增一个配置类型就要改公开签名。

**改动**
- `AddReActAgent` 只保留 `Action<AgentOptions>? configure` 一个委托；
- 其余选项类型（`SessionOptions` / `AgentHooksOptions` / `ToolExecutionOptions` / `PricingOptions` /
  `ToolApprovalOptions`）由宿主用 `services.Configure<T>(...)` 配置，Core 只提供默认值与必要的跨选项映射；
- CLI 改为 `services.Configure<T>(...)` 形式；
- 更新 `ServiceCollectionExtensionsTests` 中使用 `configureSessions:` 的用例。

**验收**：DI 用例全绿；新增用例覆盖"宿主用 `Configure<T>` 覆盖 SessionOptions 生效"。

**破坏性变更说明**：移除 `configureSessions` 等委托属公开签名变更，提交信息与 USAGE 需给出迁移写法。

## 6. G6 `appsettings.json` 补 `LockTimeout`

**改动**：`Session` 段显式列出 `"LockTimeout": "00:00:10"`（与其它 Session 项一致）。

## 7. G7 迁移指引与留痕

- `docs/USAGE.md`：
  - 配置来源说明改为"Agent 段经 `AddReActAgent` 传入，其余段用 `services.Configure<T>`"；
  - 增加一行迁移提示：`ToolExecutionOptions.RequireApproval` / `ApprovalTimeout` 已迁至 `ToolApprovalOptions`。
- 新增 `docs/REVIEW_ROUND3.md`：本轮评审发现与逐项处置。
- `docs/DEVELOPMENT_PLAN-STATUS.md`：新增 M15 里程碑。

## 7.1 实施状态（2026-12）

| 序 | 任务 | 状态 | 提交 |
|---|---|---|---|
| G1 | 轨迹文件贯通摘要与成本 | ✅ | `fix(core)` |
| G2 | 测试方法命名规范 | ✅ | `fix(core)` |
| G3 | 锁预算溢出钳制 | ✅ | `fix(core)` |
| G4+G5 | 审批单一来源 + 装配入口参数归组 | ✅ | `refactor(core)` |
| G6 | `appsettings.json` 补 `LockTimeout` | ✅ | `refactor(core)` |
| G7 | 迁移指引与留痕 | ✅ | `docs` |

## 8. 复核后撤销/保留

| 评审项 | 处置 | 依据 |
|---|---|---|
| Std #3（提交切分违规） | **已修复** | 本轮 F1/F2 严格执行"契约先行、实现随后" |
| Std #7（破坏性变更缺迁移指引） | 本轮 G7 补齐 | — |
| Std #8 / Spec #5（`LockTimeout` 未进配置清单） | 本轮 G6 补齐 | — |
