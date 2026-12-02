# Agent Soul（智能体灵魂）—— 设计方案

> 目标：让 ReAct Agent 具备稳定的"人设"，并把系统提示词的构建从"一段拼接文本"升级为"分节、可组合、可回归"的结构。
> 本文档只描述设计，**不含实现代码**；实施步骤见
> [AGENT_SOUL_IMPLEMENTATION_PLAN.md](AGENT_SOUL_IMPLEMENTATION_PLAN.md)。
>
> **状态**：已确认并落地　**基线 commit**：`54810a1`　**关联规范**：[AGENTS.md](../AGENTS.md)
>
> **已确认的决策（2026-12）**：
> - **Q1 默认启用**：内置人设默认生效，`Soul:Enabled=false` 可一键回退；
> - **Q2 内置人设采用严谨措辞**：宁可明说不知道，也不把推测当结论；
> - **Q3 加载人设文件**：**系统级**人设（整个宿主共享），**不做**会话级。
>
> **设计取向：追求简单，不过度设计。** 人设就是**一段自由文本**：
> 有文件就用文件，没有就用内置的；名字单独可配。

---

## 1. 背景与目标

### 1.1 什么是 agent soul

人设是智能体**跨轮次稳定不变**的自我设定，回答"你是谁、你以什么姿态说话"。

它刻意**只有一段文字**，不拆成"身份/性格/语气/准则"等固定字段：

| 设计 | 说明 |
|---|---|
| 名字（`Name`） | 单独一项，随时可换，不必重写正文 |
| 正文（`Text`） | 一段自由文本，写什么就是什么 |

**为什么不做结构化字段**：固定字段既冗余（每段人设都要填满四五个格子），
又限制表达力（用户想写成散文、写成清单、写成一句话都表达不了）。
一段自由文本能覆盖同样的意思，还省掉了"解析/渲染/裁剪优先级"这一整套机制。

**与 skill 的区别（正交，不是替代关系）**：

| 维度 | skill | soul |
|---|---|---|
| 回答的问题 | "这件事应该怎么做" | "你始终是谁" |
| 加载方式 | 渐进式披露（清单 + `load_skill` 按需加载正文） | 常驻系统提示词，全量注入 |
| 粒度 | 任务相关，可随时切换 | **系统级**：整个宿主共享同一份人设 |

### 1.2 现状分析

基线（`54810a1`）的系统提示词构建链路：

```
AgentOptions.SystemPrompt (可空)
        │  非空则直接短路
        ▼
IPromptBuilder.BuildSystemPrompt(tools)
        │
        ├─ ReActPromptBuilder(mode)          ← Core/Prompting，产出主提示词
        └─ SkillAwarePromptBuilder(inner)    ← Core/Prompting，追加"可用技能"清单
        │
        ▼
ReActAgent.BuildInitialMessagesAsync → ChatMessage.System(...) → 消息历史首位
```

**现状问题清单**：

| # | 问题 | 影响 | 本次处理 |
|---|---|---|---|
| P1 | 提示词只有"怎么做事"，没有"你是谁" | 模型输出千篇一律，无法形成产品辨识度 | **新增人设段**（本次核心） |
| P2 | `AgentOptions.SystemPrompt` 一旦配置，**人设与协议说明同时消失** | 自定义提示词后模型可能不再遵守 ReAct 格式 | 人设与基础提示词**正交**，人设始终前置 |
| P3 | 双模式各写一份"工作准则"，措辞已出现漂移 | 维护时容易只改一处 | 抽出共用准则段 |
| P4 | 提示词无小节标题，模型定位信息靠语序猜 | 长提示词下指令权重下降 | 引入小节标题，结构显式 |
| P5 | 工具参数渲染用 `"name": "string?"` 这种伪 schema | 可选性表达不直观 | 改为显式"（可选）"标注，仍保持紧凑 |

> P2 是本次最容易被忽略、也最容易埋坑的一处：**人设必须在 `SystemPrompt` 覆盖时依然生效**，
> 否则用户会得到"配了人设却毫无变化"的静默失败。

### 1.3 目标

| # | 目标 | 验收口径 |
|---|---|---|
| G1 | 系统提示词含人设段（点名 + 正文） | 提示词首段即人设 |
| G2 | 名字默认「小艺」，可配置 | `Soul:Name` 默认值 = 小艺 |
| G3 | 有文件就用文件，**不做任何解析** | 文件内容逐字进入提示词 |
| G4 | 人设与 `AgentOptions.SystemPrompt` 正交 | 自定义系统提示词时人设仍前置 |
| G5 | 未启用人设时行为零差异 | 与基线提示词逐字节相同 |
| G6 | 宿主可自定义人设来源 | `ISoulProvider` 端口可替换 |

### 1.4 非目标

| 项 | 定位 | 原因 |
|---|---|---|
| 会话级 / 多租户人设路由 | **V1 不做**，预留端口 | 需要 `Current(sessionId)` 语义，牵涉会话层改造（破坏性变更） |
| 人设的运行时热更新 | **不做** | 会话内系统消息已固定，中途更换会造成上下文不一致 |
| 结构化人设字段 | **不做** | 见 §1.1：固定字段冗余且限制表达力 |
| 人设正文解析（Markdown/YAML 结构化） | **不做** | 解析即意味着格式约束，与"一段自由文本"冲突 |

---

## 2. 关键设计决策

| # | 议题 | 决策 | 理由 |
|---|---|---|---|
| D1 | 注入位置 | **Agent 层前置注入**（`ReActAgent` 组装），**不做**提示词装饰器 | 人设必须**前置**（身份先于规则），前置语义只能由组装方保证；装饰器只能追加在尾部 |
| D2 | 与 `SystemPrompt` 的关系 | **正交**：最终系统消息 = 人设段 + 空行 + 基础提示词 | 消除 P2 的静默失败；`SystemPrompt` 语义不变（仍是"完全替换基础提示词"） |
| D3 | 避免重复注入 | 只有 Agent 一处注入；`IPromptBuilder` 链**不感知**人设 | 双写必然出现"两段人设"或顺序歧义 |
| D4 | 端口位置 | `ISoulProvider` + `AgentSoul` 放 `Abstractions` | 与 `ISkillProvider`/`AgentSkill` 同构；Abstractions 零第三方依赖 |
| D5 | 实现位置 | 配置装配与文件读取放 `Core/Soul`，片段构建放 `Core/Prompting` | 人设是提示词/Agent 行为，不属于工具层；Core 已有文件系统能力（会话落盘） |
| D6 | 默认是否启用 | **默认启用**内置人设（名字「小艺」），`Soul:Enabled=false` 可一键回退 | 需求明确要求"名字默认叫小艺"；内置人设仅约 200 字符，成本可忽略 |
| D7 | 覆盖语义 | **文件 &gt; 内联描述 &gt; 内置人设**，三者都是"一整段正文"，没有字段级合并 | 简单可预测：只有一段正文，来源只有一个 |
| D8 | 人设文件是否解析 | **不解析**：文件内容逐字作为正文 | 需求明确"直接加载即可"；解析即格式约束 |
| D9 | 端口粒度 | `ISoulProvider.Current()` 无参，返回 `AgentSoul?`（`null` = 不注入） | V1 不做会话路由；无参最简单 |
| D10 | 长度上限 | 正文按 2000 字符截断并标注 | 人设来自配置或外部文件，属外部输入，必须有界；截断即可，不必做优先级裁剪 |
| D11 | 提示词重构幅度 | **保守重构**：抽共用准则 + 加小节标题 + 参数可读性；不改任何既有语义断言 | 提示词文本是行为契约，无谓改写会引入不可见的质量回归 |
| D12 | 人设文件粒度 | **系统级单一文件**（`Soul:Path`） | 需求确认"系统级"；多套人设需要会话级路由（V1 不做） |

---

## 3. 架构总览

```
┌───────────────────────────────────────────────────────────────┐
│  ReActAgent.Cli                                                 │
│    · 绑定 Soul 配置段（Enabled / Name / Path / Description）   │
└───────────────┬───────────────────────────────────────────────┘
                │ IOptions<SoulOptions>
┌───────────────▼───────────────────────────────────────────────┐
│  ReActAgent.Core                                               │
│    Soul/SoulOptions         配置契约                            │
│    Soul/DefaultSoul         内置人设正文（严谨措辞）              │
│    Soul/SoulFileReader      路径解析与读取（不抛异常）             │
│    Soul/SoulProvider        ISoulProvider 实现（装配优先级）      │
│    Prompting/SoulPromptBuilder  人设段构建（builder 模式）         │
│    ReActAgent.BuildInitialMessagesAsync                         │
│        base   = SystemPrompt ?? builder.Build(tools)            │
│        system = 人设段 + "\n\n" + base                          │
└───────────────┬───────────────────────────────────────────────┘
                │ ISoulProvider / AgentSoul
┌───────────────▼───────────────────────────────────────────────┐
│  ReActAgent.Abstractions                                       │
│    Models/AgentSoul   不可变人设值对象（名字 + 一段正文）           │
│    ISoulProvider      人设来源端口                               │
└───────────────────────────────────────────────────────────────┘
```

**数据流（一次任务）**：

```
ISoulProvider.Current() → AgentSoul? → SoulPromptBuilder → 人设段
                                                              │
SystemPrompt ?? IPromptBuilder.BuildSystemPrompt(tools) → 基础提示词 ┤
                                                              ▼
                                          ChatMessage.System(人设段 + "\n\n" + 基础提示词)
```

**装配优先级**（`SoulProvider` 构造期一次性解析，运行期只读）：

```
Enabled = false              → 没有人设
Enabled = true 且 Path 可用   → 文件内容整体作为正文
Enabled = true 且 Path 失效   → 告警后回落到内联描述 / 内置人设
Enabled = true 且有 Description → 内联描述作为正文
Enabled = true 且都没有       → 内置人设（名字取 Soul:Name，缺省「小艺」）
```

---

## 4. 领域模型与端口

### 4.1 `AgentSoul`（`ReActAgent.Abstractions/Models/AgentSoul.cs`）

不可变值对象（`sealed record` + `init`），只有两个字段：

| 字段 | 类型 | 说明 |
|---|---|---|
| `Name` | `string` | 名字；提供 `DefaultName = "小艺"` 常量作为缺省 |
| `Text` | `string` | 人设正文，**一段自由文本**，原样进入提示词 |

### 4.2 `ISoulProvider`（`ReActAgent.Abstractions/ISoulProvider.cs`）

```csharp
AgentSoul? Current();
```

契约（写进 XML Doc）：

| 契约项 | 约定 |
|---|---|
| 返回 `null` | 表示"当前没有人设"，调用方**不得**渲染任何内容（提示词必须与未启用时逐字节相同） |
| 线程安全 | 实现必须允许并发调用 |
| 幂等 | 同一时刻多次调用返回等价结果 |
| 生命周期 | 实现应在启动期构建，运行期只读；返回可变对象视为违约 |

---

## 5. 人设段的形态

### 5.1 渲染结果

```
你是「小艺」。

你是一个严谨、可靠的通用智能助理。

性格严谨、直接、审慎、有条理；表达简洁克制，先给结论再给依据，不夸大，也不铺陈情绪词。

行为准则：
- 先给结论，再给依据；依据不足时明说，不用猜测填补空白。
- ……
```

### 5.2 规则

| 规则 | 说明 |
|---|---|
| R1 | 人设段**始终位于系统提示词最前**（身份先于规则） |
| R2 | 两段结构：点名（"你是「小艺」。"）+ 正文（空则省略） |
| R3 | 名字为空时兜底为 `AgentSoul.DefaultName` |
| R4 | 正文原样使用，超过 2000 字符截断并标注"（已截断）" |
| R5 | 正文里的换行、列表、引号等一律保留——不做任何解析与重排 |

> 内置人设的正文里那句"请始终以「小艺」的身份作答"**不再由框架拼接**：
> 保持人设是模型的行为约束，属于人设内容本身，应由写人设的人决定要不要写。

### 5.3 与主提示词的关系

```
【人设段】            ← Agent 层前置
你是「小艺」。
<正文>

【回复格式】         ← 仅文本模式
【工作准则】         ← ReActPromptBuilder（共用准则 + 模式专属准则）
【可用工具】         ← ReActPromptBuilder
【可用技能】         ← SkillAwarePromptBuilder
```

---

## 6. 配置

新增配置段 `Soul`（`SoulOptions.SectionName = "Soul"`）：

| 键 | 类型 | 默认 | 说明 |
|---|---|---|---|
| `Enabled` | `bool` | `true` | 是否注入人设；`false` 时提示词与改造前逐字节相同 |
| `Name` | `string` | `小艺` | 智能体名字 |
| `Path` | `string` | `""` | 人设文件路径；指向目录时读取 `SOUL.md` |
| `Description` | `string` | `""` | 内联人设正文 |
| `MaxFileBytes` | `int` | `65536` | 人设文件大小上限 |

---

## 7. 人设文件

### 7.1 规则

| 项 | 规则 |
|---|---|
| 内容 | **整体作为人设正文**，逐字进入提示词，不解析、不改写 |
| 格式 | 任意文本；写 Markdown、纯散文、清单都行 |
| 名字 | 文件**不决定**名字，名字始终由 `Soul:Name` 决定 |
| `~` 前缀 | 展开为用户主目录 |
| 目录 | 追加 `SOUL.md` |
| 相对路径 | 按当前工作目录解析 |
| 大小上限 | `Soul:MaxFileBytes`（默认 64 KB），超出拒绝装载 |
| 读取失败 | 记录告警并回落到内联描述或内置人设，**不让宿主启动失败** |
| 信任边界 | 正文属外部输入：渲染时按 2000 字符上限截断 |

### 7.2 示例

`samples/soul/SOUL.md`：

```markdown
你是一个严谨、可靠的通用智能助理。

性格严谨、直接、审慎、有条理；表达简洁克制，先给结论再给依据，不夸大，也不铺陈情绪词。

行为准则：
- 先给结论，再给依据；依据不足时明说，不用猜测填补空白。
- 需要外部信息或需要执行操作时用工具核实，不凭空断言。
```

启用方式：

```jsonc
{
  "Soul": {
    "Enabled": true,
    "Name": "小艺",
    "Path": "./samples/soul/SOUL.md"
  }
}
```

---

## 8. 装配

| 位置 | 变更 |
|---|---|
| `Core/Extensions/ServiceCollectionExtensions.cs` | `AddOptions<SoulOptions>()`；`TryAddSingleton<ISoulProvider>(SoulProvider)`；把 soul 传进 `AgentCollaborators` |
| `Core/AgentCollaborators.cs` | 新增可选成员 `Souls`（`ISoulProvider?`），避免 `ReActAgent` 构造参数继续膨胀 |
| `Core/ReActAgent.cs` | `BuildInitialMessagesAsync` 中按 D2 组合；`AgentCollaborators` 为 `null` 时行为不变 |
| `Cli/Program.cs` | 绑定 `Soul` 配置段（`services.Configure<SoulOptions>(...)`） |
| `Cli/appsettings.json` | 增加 `Soul` 段默认值 |

> `AddReActAgent` 的公开签名**不新增参数**：`SoulOptions` 与其它选项类型一样走 `services.Configure<T>(...)`。

---

## 9. 与既有机制的关系

| 既有机制 | 关系 | 说明 |
|---|---|---|
| `AgentOptions.SystemPrompt` | **正交** | 仍是"完全替换基础提示词"；人设独立前置，不受其影响 |
| `IPromptBuilder` 链 | **不感知** | `ReActPromptBuilder`、`SkillAwarePromptBuilder` 不因人设改动签名 |
| 文本/原生双模式 | 一致 | 人设段对两种模式完全相同，不引入模式分支 |
| 会话记忆 | 沿用现状 | 会话里已存在的系统消息优先沿用 → **改了人设配置后旧会话仍用旧人设**（已知限制 K1） |
| 上下文裁剪 | 无需改动 | 系统消息整体豁免，人设随系统消息保留 |

---

## 10. 安全与风险

| 风险 | 等级 | 缓解 |
|---|---|---|
| 人设正文来自配置/外部文件，属不可信输入 | 中 | 正文按 2000 字符截断；不注入任何可执行内容 |
| 人设过长挤占上下文、削弱指令权重 | 中 | 长度上限；内置人设约 200 字符 |
| 人设与工具准则冲突导致模型不调用工具 | 中 | 人设前置、准则紧随其后；工具准则是独立小节 |
| 默认启用改变了所有既有提示词 | 低 | 内置人设简短；`Enabled=false` 一键回退；单测守护"无人设时逐字节相同" |
| 宿主自定义 `IPromptBuilder` 时人设仍被注入 | 低 | 这是 D2 的有意行为；不想要时实现 `ISoulProvider` 返回 `null` 或 `Soul:Enabled=false` |

---

## 11. 测试与验收

| 层级 | 用例要点 |
|---|---|
| 构建器 | 点名 + 正文两段输出；正文为空不产生空段；名字为空兜底「小艺」；超长截断并标注；正文原样保留换行 |
| 来源 | `Enabled=false` → `null`；空配置 → 内置人设；名字生效；内联描述生效；**文件内容逐字作为正文**；目录 → `SOUL.md`；文件缺失/超限 → 回落 |
| Agent 层 | 系统消息以人设开头；`SystemPrompt` 非空时人设仍前置；**无人设时与基线逐字节相同**；会话复用系统消息时人设不重复叠加 |
| 提示词 | 优化后既有不变量仍成立；共用准则各只出现一次 |
| 装配 | 默认注册可解析 `ISoulProvider`；`Soul:Enabled=false` 时返回 `null`；宿主自定义实现优先 |

**验收命令**：

```bash
dotnet build                                   # 零警告
dotnet test                                    # 全绿
dotnet format --verify-no-changes              # 通过
bash scripts/check-coverage.sh                 # Core/OpenAI/Tools ≥ 80%
bash scripts/check-secrets.sh                  # 无密钥
```

---

## 12. 已知限制与后续扩展

| # | 项 | 说明 | 计划 |
|---|---|---|---|
| K1 | 会话内换人设不生效 | 会话已保存的系统消息优先沿用（现状语义） | 后续：新增会话重置入口 |
| K2 | 会话级/多租户人设 | `Current()` 无参，无法按会话路由 | 后续：端口演进为 `Current(string? sessionId)`，属破坏性变更，需单独提交 |
| K3 | 轨迹中的人设标注 | 目前只能从系统消息反推 | 后续：轨迹事件增加人设摘要字段 |
| K4 | CLI 交互模式展示名字 | 交互提示符仍是 `> ` | 后续：需产品确认 |
