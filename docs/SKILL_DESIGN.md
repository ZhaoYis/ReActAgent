# Skill 注入与使用 —— 设计方案

> 目标：让 ReAct Agent 具备"装载外部技能包（skill）并按技能说明行动"的能力。
> 本文档只描述设计，**不含实现代码**；实施步骤见
> [SKILL_IMPLEMENTATION_PLAN.md](SKILL_IMPLEMENTATION_PLAN.md)。
>
> **状态**：设计已确认　**基线 commit**：`eae9814`　**确认要点**：D1 渐进式披露、D2 引入 YamlDotNet、D4 保留资源机制设计并预留开关

---

## 1. 背景与目标

### 1.1 什么是 skill

沿用开放 agent-skills 生态的约定：一个 skill 是一个**目录**，其中包含 `SKILL.md`：

```markdown
---
name: browser-automation
description: 浏览器自动化 CLI，用于截图、填表、抓取数据
---

# 浏览器自动化

执行步骤：
1. 打开页面
2. ...
```

- `name`：技能标识，全局唯一。
- `description`：何时该用这个技能，模型据此判断。
- 正文（frontmatter 之后的 Markdown）：技能的具体操作说明。

skill 之间没有依赖关系，可以独立分发、独立装载。

### 1.2 要解决什么

| 能力 | 说明 |
|---|---|
| **注入** | 让模型"知道"有哪些技能可用——把 `name` + `description` 放进系统提示词 |
| **使用** | 模型判断某个技能适用时，能取到该技能的完整说明正文并照此执行 |

### 1.3 非目标与保留项

| 项 | 定位 | 原因 |
|---|---|---|
| skill 动态注册工具 | **不做** | 需要运行时改写工具注册表，风险与复杂度远超本次范围 |
| skill 安装/下载（包管理器） | **不做** | 属于分发问题，与"注入与使用"正交 |
| MCP 侧的 skill 协议 | **不做** | 生态尚未定型 |
| skill 附带资源（`scripts/`、`references/`） | **保留设计 + 预留实现** | 扫描登记、路径校验与读取通道均已实现，由 `Skills:ExposeResources` 控制，默认关闭 |

> **skill 附带资源（`scripts/`、`references/`）**：本次**保留设计并预留实现**——
> 扫描阶段会发现并登记资源清单，读取通道与路径校验逻辑一并实现，
> 但由 `Skills:ExposeResources` 开关控制，**默认关闭**。详见 §6.2。

---

## 2. 关键设计决策

| # | 议题 | 决策 | 理由 |
|---|---|---|---|
| D1 | 注入方式 | **渐进式披露**：只注入 `name` + `description`，正文按需通过 `load_skill` 工具加载 | skill 正文通常数千 token，全量注入会让每轮成本随技能数线性膨胀 |
| D2 | frontmatter 解析 | **引入 `YamlDotNet` 解析完整 YAML**（已确认） | 生态内的 SKILL.md 写法多样（引号、多行、注释），手写解析器会持续踩坑；YamlDotNet 为 MIT 许可、零传递依赖 |
| D3 | 正文回喂方式 | **作为工具观测（tool observation）回喂** | 直接复用现有 ReAct 机制（工具 → 观测 → 下一轮），核心循环零改动 |
| D4 | skill 附带资源 | **保留设计并预留实现**（已确认）：扫描登记 + 路径校验 + 读取通道均实现，由 `Skills:ExposeResources` 控制，**默认关闭** | 避免后续再改一遍契约与工具参数；同时默认关闭保证当期无新增风险 |
| D5 | 运行时选择技能 | 用 `Skills:AllowedSkills` 配置白名单，不加 CLI 参数 | 减少 CLI 表面积；白名单已能表达"本次只启用哪些技能" |
| D6 | 提示词注入方式 | **装饰器**（`SkillAwarePromptBuilder` 包裹默认构建器），不改 `IPromptBuilder` 签名 | 现有实现与测试零破坏，回归风险最低 |
| D7 | 技能能力归属层 | 契约在 `Abstractions`，实现在 `Tools`，提示词注入在 `Core`，装配在 `Cli` | 严格遵守 `Abstractions ← Core/Tools ← Cli` 的单向依赖 |

> D1–D7 已经用户确认。D2 引入的 `YamlDotNet` 是本项目**第一个非 Microsoft 体系的第三方依赖**，
> 其余"不引入第三方依赖"的约定保持不变（协议与 MCP 仍全部手写）。

---

## 3. 架构总览

```
┌─────────────────────────────────────────────────────────────┐
│  ReActAgent.Cli                                               │
│    · 绑定 Skills 配置段                                       │
│    · 组装 CompositeToolRegistry（内置 + 技能 + MCP）          │
│    · 用 SkillAwarePromptBuilder 替换默认提示词构建器            │
├─────────────────────────────────────────────────────────────┤
│  ReActAgent.Core                                              │
│    · SkillAwarePromptBuilder（装饰器）：追加"可用技能"段       │
│    · 只依赖 Abstractions 的 ISkillProvider 端口                 │
├─────────────────────────────────────────────────────────────┤
│  ReActAgent.Tools                                             │
│    · FileSystemSkillProvider：扫描目录、解析 frontmatter       │
│    · LoadSkillTool：按名称返回技能正文                        │
│    · SkillToolRegistry：把 load_skill 包装成 IToolRegistry      │
│    · SkillOptions：Enabled / Directories / AllowedSkills / 上限 │
├─────────────────────────────────────────────────────────────┤
│  ReActAgent.Abstractions                                      │
│    · AgentSkill（领域模型）                                    │
│    · ISkillProvider（端口）                                    │
└─────────────────────────────────────────────────────────────┘
```

**核心循环的接入点**：`load_skill` 只是一个普通工具。模型调用它 → `ToolExecutor` 执行 →
正文作为 `role=tool` 观测回喂 → 模型按正文继续下一轮行动。
**`ReActAgent` 主循环不需要任何改动。**

---

## 4. 契约设计

### 4.1 `AgentSkill`（Abstractions/Models/AgentSkill.cs）

不可变值对象，`sealed record` + `init`：

| 成员 | 类型 | 语义 |
|---|---|---|
| `Name` | `string`（required） | 技能标识，`snake_case`；唯一 |
| `Description` | `string`（required） | 何时使用；为空表示不进入提示词清单 |
| `Body` | `string`（required） | 正文（Markdown），已按上限截断 |
| `SourcePath` | `string?` | 来源文件路径，仅用于诊断与日志，**不进入提示词** |
| `Resources` | `IReadOnlyList<string>` | 附带资源的**相对路径**清单；为空表示没有资源 |

### 4.2 `ISkillProvider`（Abstractions）

```csharp
public interface ISkillProvider
{
    IReadOnlyList<AgentSkill> List();
    AgentSkill? Find(string name);
}
```

**契约**：
- `List()` 返回只读快照，顺序稳定（按目录扫描顺序 + 名称）。
- `Find(name)` 按名称查找，**大小写不敏感**；未找到返回 `null`（不抛异常）。
- 实现必须线程安全（进程级单例）。
- 扫描结果在实例生命周期内不变（启动时扫描一次并缓存）。

### 4.3 `SkillOptions`（Tools/Skills）

对应配置文件的 `Skills` 段：

| 键 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `false` | **总开关，默认关闭**；关闭时不注册 `load_skill`，提示词不变 |
| `Directories` | `[]` | 扫描目录列表；每个目录的**直接子目录**含 `SKILL.md` 即为一个技能 |
| `AllowedSkills` | `[]` | 技能名白名单；为空表示全部启用 |
| `MaxSkills` | `50` | 最多启用的技能数，超出截断并告警 |
| `MaxBodyChars` | `8000` | 单个技能正文的字符上限，超出截断 |
| `ExposeResources` | `false` | 是否开放技能附带资源（`scripts/`、`references/`）的读取；默认关闭 |
| `MaxResourcesPerSkill` | `20` | 单个技能最多登记的资源文件数 |

### 4.4 `load_skill` 工具（Tools/Skills）

| 项 | 内容 |
|---|---|
| 名称 | `load_skill` |
| 参数 | `name`（string，必填）——**只接受技能名，不接受任何路径** |
| 行为 | 按名称查找 → 返回正文；未找到 → 抛 `ToolExecutionException` → 由执行器转成错误观测回喂模型 |
| 截断 | 正文超过 `MaxBodyChars` 时截断并标注原始长度 |

返回文本形态：

```
# 技能：browser-automation
浏览器自动化 CLI，用于截图、填表、抓取数据

<正文>
```

### 4.5 技能附带资源（预留，默认关闭）

技能目录中除 `SKILL.md` 外的文件视为**附带资源**（如 `scripts/`、`references/`）。

| 项 | 设计 |
|---|---|
| 登记 | 扫描阶段记录每个技能的资源清单（相对路径），存入 `AgentSkill.Resources` |
| 开放 | `Skills:ExposeResources=true` 时，`load_skill` 可额外传入 `resource`（相对路径）读取单个资源；默认 `false` 时该参数一律报错 |
| 安全 | 资源路径必须是相对路径；规范化后必须位于技能目录内；拒绝 `..` 穿越与符号链接逃逸；单文件大小上限沿用 `MaxBodyChars` 语义 |
| 容量 | 每个技能最多登记 `MaxResourcesPerSkill` 个资源，超出截断并告警 |

> 本次只实现"登记 + 受控读取 + 默认关闭"，不自动执行资源中的脚本。

---

## 5. 技能发现流程

```
Directories（逐个）
  └─ 展开 ~ → 规范化绝对路径
       ├─ 不存在 / 不是目录 → 告警并跳过
       └─ 枚举直接子目录
            └─ 子目录含 SKILL.md？
                 ├─ 否 → 跳过
                 ├─ 是 → 读取（文件大小上限 1 MB）
                 │        ├─ 解析 frontmatter
                 │        │    ├─ name 缺失 → 用目录名兜底
                 │        │    ├─ description 缺失 → 告警并跳过（模型无从判断何时使用）
                 │        │    ├─ 解析失败 → 告警并跳过（不影响其它技能）
                 │        │    └─ 未知键（如 allowed-tools）→ 忽略
                 │        └─ 正文按 MaxBodyChars 截断
                 └─ 产出 AgentSkill
  └─ 按名称去重（大小写不敏感，先到先得，后到告警）
  └─ 应用 AllowedSkills 白名单（为空则全留）
  └─ 应用 MaxSkills 上限（超出截断并告警）
```

### 5.1 frontmatter 解析

使用 `YamlDotNet` 解析 frontmatter（完整 YAML 子集）：

```yaml
---
name: my-skill
description: 一句话说明
---
```

规则：
- 文件以 `---` 开头（允许 UTF-8 BOM）；第二个独立的 `---` 行结束 frontmatter。
- frontmatter 整体作为一个 YAML 文档解析；解析失败 → 告警并跳过该技能。
- 只取 `name` 与 `description` 两个键；`name` 缺失 → 用目录名兜底；`description` 缺失或为空 → 告警并跳过（模型无从判断何时使用）。
- 未知键（如 `allowed-tools`）→ 忽略。
- YAML 支持多行字符串（`>` / `|`）、引号包裹、注释——这正是引入 `YamlDotNet` 的原因。

### 5.2 资源登记

扫描技能目录时，除 `SKILL.md` 外的文件登记为附带资源：

- 只登记**相对路径**，按需惰性登记（不在扫描阶段读取内容）；
- 递归深度不超过 3 层，单技能最多登记 `MaxResourcesPerSkill` 个，超出截断并告警；
- 符号链接一律不登记（避免把目录外的目标登记进来）。

---

## 6. 提示词注入

`SkillAwarePromptBuilder` 是 `IPromptBuilder` 的装饰器：

```
<默认提示词（原生模式或文本模式）>

可用技能：
1. browser-automation —— 浏览器自动化 CLI，用于截图、填表、抓取数据
2. code-review —— 按规范与需求双轴审查代码变更
（需要某个技能的完整说明时，调用 load_skill 工具并传入技能名。）
```

**回归约束**：
- 没有可用技能时，返回值与默认构建器**逐字节相同**（有单测守护）。
- 装饰器不改变 `IPromptBuilder` 接口签名，`ReActAgent` 主循环零改动。

### 6.1 装配方式

`Cli` 在 `AddReActAgent` 之后用 `services.Replace(...)` 替换 `IPromptBuilder`：

```csharp
services.Replace(ServiceDescriptor.Singleton<IPromptBuilder>(sp =>
{
    var skillOptions = sp.GetRequiredService<IOptions<SkillOptions>>().Value;
    var inner = new ReActPromptBuilder(sp.GetRequiredService<IOptions<AgentOptions>>().Value.Mode);
    return skillOptions.Enabled
        ? new SkillAwarePromptBuilder(inner, sp.GetRequiredService<ISkillProvider>())
        : inner;
}));
```

- 显式构造内部构建器，避免装饰器自引用；
- `Enabled=false` 时返回默认构建器，行为与现在完全一致。

---

## 7. 安全设计

| 风险 | 设计上的防线 |
|---|---|
| 任意文件读取 | `load_skill` **只接受技能名**；名称只能命中启动时扫描到的技能，工具不接受任何路径参数 |
| 目录越界 | 只扫描 `Directories` 显式配置的目录；每个目录内的 `SKILL.md` 必须位于该目录内（规范化 + 真实路径校验，拒绝符号链接逃逸） |
| 提示词注入 | skill 正文是不可信输入：`Enabled` 默认关闭；正文长度上限；frontmatter 只取白名单键；文档明确"skill 等同于可执行代码" |
| 上下文膨胀 | 只注入元数据；`MaxSkills` 与 `MaxBodyChars` 双上限 |
| 工具选择精度 | `Enabled=false` 时**不注册** `load_skill`；工具描述写明触发条件 |
| 重复加载 | 提示词中告知"已加载过请直接执行"；由 `Agent:MaxIterations` 兜底。**不做进程级短路状态**——工具是进程单例，短路状态会跨任务串味 |
| 名称冲突 | 技能名去重并告警；技能与工具是**独立命名空间**（`load_skill` 是唯一新增工具名） |
| 附带资源越权 | 资源读取仅在 `ExposeResources=true` 时可用；必须是相对路径；规范化后须在技能目录内；拒绝符号链接；默认关闭 |

---

## 8. 兼容性与回归保障

| 约束 | 保障方式 |
|---|---|
| `Skills.Enabled=false`（默认）时行为不变 | 提示词逐字节相同的单测；工具集合不含 `load_skill` |
| 不改任何已有公共接口 | `IPromptBuilder` / `ITool` / `IToolRegistry` / `AgentOptions` 均不动 |
| 依赖影响最小 | 仅新增 `YamlDotNet`（MIT、零传递依赖）到 Tools 项目；协议与 MCP 仍全部手写 |
| 不违反分层 | 新增依赖方向只有 `Core → Abstractions`、`Tools → Abstractions` |
| 覆盖率门禁不劣化 | 新增代码必须有对应单测，门禁阈值不变 |

---

## 9. 配置形态

```jsonc
{
  "Skills": {
    "Enabled": false,
    "Directories": ["./.skills", "~/.agents/skills"],
    "AllowedSkills": [],
    "MaxSkills": 50,
    "MaxBodyChars": 8000,
    "ExposeResources": false,
    "MaxResourcesPerSkill": 20
  }
}
```

---

## 10. 变更文件总览

### 10.1 新增

| 文件 | 职责 |
|---|---|
| `src/ReActAgent.Abstractions/Models/AgentSkill.cs` | 技能领域模型 |
| `src/ReActAgent.Abstractions/ISkillProvider.cs` | 技能提供方端口 |
| `src/ReActAgent.Tools/Skills/SkillOptions.cs` | 技能配置 |
| `src/ReActAgent.Tools/Skills/SkillFrontmatterParser.cs`（internal） | frontmatter 解析（YamlDotNet） |
| `src/ReActAgent.Tools/Skills/FileSystemSkillProvider.cs` | 目录扫描与技能产出 |
| `src/ReActAgent.Tools/Skills/LoadSkillTool.cs` | `load_skill` 工具 |
| `src/ReActAgent.Tools/Skills/SkillToolRegistry.cs` | 技能工具注册表 |
| `src/ReActAgent.Core/Prompting/SkillAwarePromptBuilder.cs` | 提示词装饰器 |
| `samples/skills/demo-skill/SKILL.md` | 示例技能（供手工验证） |

### 10.2 修改

| 文件 | 改动 |
|---|---|
| `src/ReActAgent.Tools/Extensions/ServiceCollectionExtensions.cs` | 新增 `AddSkills()` 扩展 |
| `src/ReActAgent.Cli/Program.cs` | 绑定配置、组合注册表、替换提示词构建器 |
| `src/ReActAgent.Cli/appsettings.json` | 新增 `Skills` 段（默认关闭） |
| `docs/USAGE.md` | 配置项、用法、安全警告 |
| `README.md` | 特性表补充 |
| `docs/DEVELOPMENT_PLAN-STATUS.md` | 进度记录 |

### 10.3 明确不改动

`IPromptBuilder`、`ITool`、`IToolRegistry`、`AgentOptions`、`ReActAgent`、`ToolExecutor`、
`OpenAiProtocolMapper`（skill 正文走普通消息通道，协议层无感）。

### 10.4 依赖变更

| 文件 | 改动 |
|---|---|
| `Directory.Packages.props` | 新增 `YamlDotNet` 版本声明（18.1.0，MIT，零传递依赖） |
| `src/ReActAgent.Tools/ReActAgent.Tools.csproj` | 引用 `YamlDotNet` 包 |

---

## 11. 验收标准

| # | 标准 | 验证方式 |
|---|---|---|
| 1 | `Skills.Enabled=false` 时，系统提示词与改造前**逐字节相同** | 单测断言 |
| 2 | 启用后，提示词含技能清单；`load_skill` 能返回正文 | 单测 + 手工验证 |
| 3 | 未知技能名 → 错误观测而非异常中断 | 单测 |
| 4 | 非法 frontmatter / 缺 `description` / 重名 / 超上限 / 目录不存在 → 跳过并告警，不影响其它技能 | 单测 |
| 5 | 符号链接逃逸被拒绝 | 单测 |
| 6 | 正文超长被截断并标注 | 单测 |
| 7 | `dotnet build` 零警告、`dotnet test` 全绿、覆盖率门禁全绿 | 门禁脚本 |
| 8 | 无新增第三方依赖 | `Directory.Packages.props` 无变更 |
