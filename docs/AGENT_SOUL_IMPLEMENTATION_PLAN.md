# Agent Soul（智能体灵魂）—— 实施任务计划

> 依据 [AGENT_SOUL_DESIGN.md](AGENT_SOUL_DESIGN.md) 拆解的可执行任务清单。
> **状态**：✅ 已全部执行完毕　**基线 commit**：`54810a1`
>
> 已确认的设计决策（详见设计文档 §2）：
> - **D1/D3 注入位置**：人设由 **Agent 层前置注入**，`IPromptBuilder` 链不感知，零重复注入；
> - **D2 正交性**：人设与 `AgentOptions.SystemPrompt` 正交，自定义系统提示词时人设仍生效；
> - **D4/D5 分层**：契约在 `Abstractions`，实现与构建在 `Core`，装配在 `Cli`；
> - **D6 默认启用**：内置人设默认生效（名字「小艺」），`Soul:Enabled=false` 可一键回退；
> - **D7/D8 覆盖语义**：文件 &gt; 内联描述 &gt; 内置人设；**文件逐字使用，不做解析**；
> - **D9 形态**：人设就是"名字 + 一段自由文本"，不设固定字段。
>
> 约定沿用 AGENTS.md：
> - 一次提交只做一件事；接口签名变更与实现变更分开提交；
> - 每个新功能必须有对应单测；断言用 FluentAssertions；
> - 每个任务结束须满足：`dotnet build` 零警告、`dotnet test` 全绿、`dotnet format --verify-no-changes` 通过。

---

## 0. 总览

| 阶段 | 主题 | 任务数 | 产出提交 | 预估 |
|---|---|---|---|---|
| T1 | 契约层（Abstractions） | 2 | 1 | 0.25d |
| T2 | 人设装配与片段构建（Core） | 5 | 1 | 0.5d |
| T3 | Agent 层注入（Core） | 4 | 1 | 0.5d |
| T4 | 系统提示词结构优化（Core） | 4 | 1 | 0.5d |
| T5 | 装配与配置（Cli） | 4 | 1 | 0.25d |
| T6 | 端到端验证 | 2 | 1 | 0.25d |
| T7 | 文档 | 5 | 1 | 0.25d |
| T8 | 顺带修复（CLI 推理模式取值） | 2 | 1 | 0.25d |
| | | **28** | **8** | **2.75d** |

**总计 8 个提交**，每个提交独立可编译、可测试、可回滚。

> V1.1 扩展（会话级人设、轨迹标注、CLI 展示名字）见 §9，**不计入本次范围**。

---

## 1. T1 契约层（Abstractions）

> 目标：定义人设的值对象与来源端口。纯新增，不触碰任何现有代码，零回归风险。

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T1.1 | 新增 `AgentSoul` 模型（`sealed record` + `init`）：**只有 `Name` 与 `Text` 两个字段**；`Name` 提供 `DefaultName = "小艺"` 常量；补齐 XML Doc（语义、形态取舍、不可变性、信任等级） | `src/ReActAgent.Abstractions/Models/AgentSoul.cs` | ✅ |
| T1.2 | 新增 `ISoulProvider` 端口：`AgentSoul? Current()`；XML Doc 写明契约（返回 `null` = 不注入、线程安全、幂等、生命周期） | `src/ReActAgent.Abstractions/ISoulProvider.cs` | ✅ |

**验证**：`dotnet build` 零警告；`Abstractions` 无新增第三方依赖。

**提交**：`feat(abstractions): 新增智能体灵魂模型与灵魂来源端口`

---

## 2. T2 人设装配与片段构建（Core）

> 目标：把配置与人设文件装配成人设，并把人设构建成提示词片段。全部为纯逻辑，可直接单测。

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T2.1 | 新增 `SoulOptions`（配置段 `Soul`）：`Enabled`（默认 `true`）、`Name`（默认 `AgentSoul.DefaultName`）、`Path`、`Description`、`MaxFileBytes` | `src/ReActAgent.Core/Soul/SoulOptions.cs` | ✅ |
| T2.2 | 新增 `DefaultSoul`（internal static）：内置人设正文（严谨措辞）与 `Create(name)` | `src/ReActAgent.Core/Soul/DefaultSoul.cs` | ✅ |
| T2.3 | 新增 `SoulFileReader`（internal static）：路径解析（`~` 展开、目录追加 `SOUL.md`、相对路径）、大小上限、读取失败返回原因；**不抛异常** | `src/ReActAgent.Core/Soul/SoulFileReader.cs` | ✅ |
| T2.4 | 新增 `SoulProvider`（`ISoulProvider` 实现）：装配优先级 文件 > 内联描述 > 内置人设；**文件内容逐字作为正文，不解析**；文件失效时告警并回落 | `src/ReActAgent.Core/Soul/SoulProvider.cs` | ✅ |
| T2.5 | 新增 `SoulPromptBuilder`（**builder 模式**）：`WithIdentity(name)` 点名 + `WithDescription(text)` 正文，`Build()` 输出两段；正文超 2000 字符截断并标注 | `src/ReActAgent.Core/Prompting/SoulPromptBuilder.cs` | ✅ |
| T2.6 | 单测：`SoulPromptBuilderTests`、`SoulProviderTests` | `tests/ReActAgent.Tests/Core/` | ✅ |

**验证**：来源装配与片段构建均为确定性逻辑 → 同样输入必然同样输出；无第三方依赖。

**提交**：`feat(core): 新增灵魂配置、来源实现与提示词构建器`

---

## 3. T3 Agent 层注入（Core）

> 目标：把人设接到系统提示词的最前面，并保证与 `SystemPrompt` 正交（D2）、不重复注入（D3）。

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T3.1 | `AgentCollaborators` 增加可选成员 `Souls`（`ISoulProvider?`），保持既有构造调用兼容 | `src/ReActAgent.Core/AgentCollaborators.cs` | ✅ |
| T3.2 | `ReActAgent`：新增 `_souls` 字段；`BuildInitialMessagesAsync` 改为 `base = SystemPrompt ?? builder.Build(tools)`，再经 `ComposeSystemPrompt(base)` 前置人设段（由 `SoulPromptBuilder` 构建）；无人设时**原样返回 base** | `src/ReActAgent.Core/ReActAgent.cs` | ✅ |
| T3.3 | DI：`AddReActAgent` 内 `AddOptions<SoulOptions>()`；`TryAddSingleton<ISoulProvider>(SoulProvider)`；`IAgent` 注册处把 `ISoulProvider` 传入 `AgentCollaborators` | `src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs` | ✅ |
| T3.4 | 单测（`SoulInjectionTests`）：系统消息以人设开头；`SystemPrompt` 非空时人设仍前置；**无人设时与基线逐字节相同（回归守护）**；会话复用系统消息时人设不重复叠加；`TestAgentFactory` 增加可选 `souls` 参数 | `tests/ReActAgent.Tests/Core/SoulInjectionTests.cs`、`tests/ReActAgent.Tests/Fakes/TestAgentFactory.cs` | ✅ |

**提交**：`feat(core): 系统提示词前置注入智能体灵魂`

---

## 4. T4 系统提示词结构优化（Core）

> 目标：解决设计文档 §1.2 的 P3/P4/P5，同时**不改变任何既有语义**。

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T4.1 | 抽出双模式共用准则（不凭空猜测 / 信息足够直接给答案 / 工具报错先读错误信息再重试），消除两个分支中的重复措辞 | `src/ReActAgent.Core/Prompting/ReActPromptBuilder.cs` | ✅ |
| T4.2 | 引入显式小节标题（`【工作准则】`/`【回复格式】`），两种模式的段落顺序统一（回复格式 → 工作准则 → 可用工具） | 同上 | ✅ |
| T4.3 | 工具参数渲染可读性：`"name": "string?"` 伪 schema 改为 `"name": "string（可选）"`，仍保持单行紧凑 | 同上 | ✅ |
| T4.4 | 单测更新（`PromptBuilderTests`）：既有不变量全部保留；新增"共用准则各只出现一次""两种模式都含工作准则小节""可选参数显式标注" | `tests/ReActAgent.Tests/Core/PromptBuilderTests.cs` | ✅ |

**提交**：`refactor(core): 整理系统提示词结构并消除双模式重复规则`

---

## 5. T5 装配与配置（Cli）

> 目标：让宿主通过配置启用/调整人设。

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T5.1 | `Program.cs` 绑定 `Soul` 配置段：`services.Configure<SoulOptions>(...)`（与 `SessionOptions`/`PricingOptions` 同款写法，不动 `AddReActAgent` 签名） | `src/ReActAgent.Cli/Program.cs` | ✅ |
| T5.2 | `appsettings.json` 增加 `Soul` 段默认值（`Enabled: true`、`Name: "小艺"`、`Path: ""`） | `src/ReActAgent.Cli/appsettings.json` | ✅ |
| T5.3 | 新增示例人设文件（与内置人设同内容，便于对照与二次编辑） | `samples/soul/SOUL.md` | ✅ |
| T5.4 | 单测（`ServiceCollectionExtensionsTests` 增补）：默认容器可解析 `ISoulProvider`；`Soul:Enabled=false` 时返回 `null`；宿主自定义实现优先；装配出的智能体系统提示词含人设 | `tests/ReActAgent.Tests/Core/ServiceCollectionExtensionsTests.cs` | ✅ |

**提交**：`feat(cli): 接入灵魂配置段`

---

## 6. T6 端到端验证

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T6.1 | 用桩服务（本地 HTTP）跑通 CLI，核对真实请求里的系统提示词：① 默认内置人设；② `Soul:Enabled=false` 无人设；③ `Soul:Path` 走文件；④ `Soul:Name` 覆盖名字；⑤ 文本模式同样前置 | — | ✅ |
| T6.2 | 回归：`dotnet build` 零警告；`dotnet test` 全绿；`dotnet format --verify-no-changes`；`bash scripts/check-coverage.sh`；`bash scripts/check-secrets.sh` | — | ✅ |

**提交**：`test(core): 补充灵魂注入的端到端回归用例`

---

## 7. T7 文档

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T7.1 | `docs/USAGE.md`：新增 `Soul` 段配置说明 + 第 6 章"智能体灵魂"（含人设文件规则、覆盖语义、已知限制），后续章节顺延 | `docs/USAGE.md` | ✅ |
| T7.2 | `docs/ARCHITECTURE.md`：新增 §3.5"人设的注入位置"，写明三个关键取舍 | `docs/ARCHITECTURE.md` | ✅ |
| T7.3 | `AGENTS.md`：§12 扩展点索引补"新的智能体灵魂"；§规范变更记录追加本次变更行 | `AGENTS.md` | ✅ |
| T7.4 | `docs/AGENT_SOUL_DESIGN.md`：按已确认决策定稿 | `docs/AGENT_SOUL_DESIGN.md` | ✅ |
| T7.5 | `docs/DEVELOPMENT_PLAN-STATUS.md`：同步进度与已知限制 | `docs/DEVELOPMENT_PLAN-STATUS.md` | ✅ |

**提交**：`docs: 补充智能体灵魂的配置说明与架构留痕`

---

## 8. T8 顺带修复：CLI 推理模式取值

> 在 T6.1 端到端验证时发现：`--mode native`（帮助信息与 USAGE.md 中都写明的取值）
> 会因枚举成员名为 `NativeToolCall` 而解析失败并抛异常。属既有缺陷，与本次功能无关，
> 但直接阻断文档所述的用法，故单独一个提交修复。

| ID | 任务 | 产出 | 状态 |
|---|---|---|---|
| T8.1 | 新增 `CommandLineOptions.TryParseMode`：显式映射 `native`/`nativetoolcall`/`textual`/`auto`；`Program.cs` 改用该方法 | `src/ReActAgent.Cli/CommandLineOptions.cs`、`src/ReActAgent.Cli/Program.cs` | ✅ |
| T8.2 | 单测：各合法取值解析正确、非法取值解析失败、参数解析写入模式字段 | `tests/ReActAgent.Tests/Cli/CommandLineOptionsTests.cs` | ✅ |

**提交**：`fix(cli): 修正推理模式参数的取值映射`

---

## 9. 风险与回滚

| 风险 | 触发信号 | 处置 |
|---|---|---|
| 默认人设削弱工具调用准确率 | 集成测试中模型不再调用工具 | `Soul:Enabled=false` 立即回退；再评估内置人设措辞 |
| 提示词重构影响既有质量 | 集成用例回归 | T4 单独成提交，可单独回滚 |
| 人设与 `SystemPrompt` 语义混淆 | 用户反馈"配了没生效" | USAGE.md 第 6 章明确写清正交关系与来源优先级 |
| 会话内换人设不生效 | 用户反馈"改了配置还是旧人设" | 已知限制 K1；后续补会话重置入口 |

**回滚粒度**：T1–T8 各自独立提交，可逐个 `git revert`；`Soul:Enabled=false` 为运行时一键回退。

---

## 10. V1.1 扩展（后续，本次不做）

| ID | 主题 | 要点 | 预估 |
|---|---|---|---|
| E1 | 会话级人设 | `ISoulProvider` 演进为 `Current(string? sessionId)`（**破坏性变更，单独提交**）；CLI 增加 `/soul <名称>` 指令切换 | 0.5d |
| E2 | 轨迹标注 | 轨迹事件增加人设摘要字段，便于排查"这次任务用的是哪个人设" | 0.25d |
| E3 | CLI 交互模式展示名字 | 交互提示符由 `> ` 改为 `小艺 > `；需产品确认（设计文档 K4） | 0.25d |

---

## 11. 验收清单（提交前自检）

- [x] `dotnet build` 零警告（含 CS1591 XML 文档缺失）
- [x] `dotnet test` 全绿，新增用例覆盖构建器/来源/注入/装配四层
- [x] `dotnet format --verify-no-changes` 通过
- [x] `bash scripts/check-coverage.sh` 覆盖率达标
- [x] `bash scripts/check-secrets.sh` 未发现疑似密钥
- [x] 无人设时系统提示词与基线逐字节相同（回归守护用例在册）
- [x] 新增 TODO/FIXME 均带责任人与 issue 链接（本次未新增）
- [x] `docs/DEVELOPMENT_PLAN-STATUS.md` 已同步
