# Skill 注入与使用 —— 实施任务计划

> 依据 [SKILL_DESIGN.md](SKILL_DESIGN.md) 拆解的可执行任务清单。
> **状态**：✅ 已全部执行完毕　**基线 commit**：`eae9814`
>
> 已确认的设计决策：
> - **D1 渐进式披露**：只注入 `name` + `description`，正文按需通过 `load_skill` 加载；
> - **D2 引入 YAML 依赖**：使用 `YamlDotNet` 解析 frontmatter（MIT、零传递依赖）；
> - **D4 保留资源机制**：扫描登记 + 受控读取均实现，由 `Skills:ExposeResources` 控制，**默认关闭**。
>
> 约定沿用 AGENTS.md：
> - 一次提交只做一件事；接口签名变更与实现变更分开提交（本设计无公共接口变更，风险低）；
> - 每个缺陷/新功能必须有对应单测；
> - 每个任务结束须满足：`dotnet build` 零警告、`dotnet test` 全绿、`dotnet format --verify-no-changes` 通过。

---

## 0. 总览

| 阶段 | 主题 | 任务数 | 产出提交 | 预估 |
|---|---|---|---|---|
| T1 | 契约层（Abstractions） | 2 | 1 | 0.25d |
| T2 | frontmatter 解析（Tools） | 2 | 1 | 0.25d |
| T3 | 技能发现（Tools） | 3 | 1 | 0.5d |
| T4 | load_skill 工具（Tools） | 3 | 1 | 0.5d |
| T5 | 提示词注入（Core） | 2 | 1 | 0.5d |
| T6 | 装配与配置（Tools + Cli） | 4 | 1 | 0.5d |
| T7 | 端到端验证 | 2 | 1 | 0.25d |
| T8 | 文档 | 3 | 1 | 0.25d |
| | | **21** | **8** | **3.0d** |

**总计 8 个提交**，每个提交独立可编译、可测试、可回滚。

---

## 1. 任务分解

### T1 契约层（Abstractions）

> 目标：定义技能模型与端口。纯新增，不触碰任何现有代码，零回归风险。

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T1.1 | 新增 `AgentSkill` 模型（`sealed record` + `init`，字段 `Name`/`Description`/`Body`/`SourcePath?`），补齐 XML Doc | `src/ReActAgent.Abstractions/Models/AgentSkill.cs` | — |
| T1.2 | 新增 `ISkillProvider` 端口（`List()` / `Find(name)`），在 XML Doc 中写明线程安全、大小写不敏感、未找到返回 null 而非抛异常的契约 | `src/ReActAgent.Abstractions/ISkillProvider.cs` | — |

**验证**：`dotnet build` 零警告；`Abstractions` 覆盖率不下降（新增类型由 T3/T4 的测试间接覆盖）。

**提交**：`feat(abstractions): 新增技能模型与技能提供方端口`

---

### T2 frontmatter 解析器（Tools）

> 目标：把 `SKILL.md` 的 YAML frontmatter 解析出来（使用 YamlDotNet）。

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T2.1 | 引入 `YamlDotNet` 依赖：`Directory.Packages.props` 增加版本声明，Tools 项目引用；确认零传递依赖与 MIT 许可 | `Directory.Packages.props`、`src/ReActAgent.Tools/ReActAgent.Tools.csproj` | — |
| T2.2 | 实现 `SkillFrontmatterParser`（internal static）：定位 `---` 包围的 frontmatter，用 YamlDotNet 解析为字典，取 `name`/`description`，返回正文；解析失败返回"无效"结果而**不抛异常** | `src/ReActAgent.Tools/Skills/SkillFrontmatterParser.cs` | T2.1 |
| T2.3 | 单测：正常解析、带引号的值、多行值（`>`/`\|`）、缺 frontmatter、空 frontmatter、非法 YAML、未知键被忽略、BOM 处理、CRLF 换行 | `tests/ReActAgent.Tests/Tools/SkillFrontmatterParserTests.cs` | T2.2 |

**验证**：解析失败一律返回"无效"结果而**不抛异常**（由调用方决定跳过）。

**提交**：`feat(tools): 引入YamlDotNet并实现技能frontmatter解析器`

---

### T3 技能发现（Tools）

> 目标：从配置目录扫描出技能清单。

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T3.1 | 实现 `FileSystemSkillProvider`：展开 `~`、规范化路径、校验目录存在、枚举直接子目录、读取 `SKILL.md`（大小上限 1 MB）、调用解析器、**登记附带资源相对路径**（递归 ≤ 3 层、上限 `MaxResourcesPerSkill`、不登记符号链接）、按名称去重、应用 `AllowedSkills` 白名单与 `MaxSkills` 上限；所有异常路径一律**告警并跳过**，不影响其它技能 | `src/ReActAgent.Tools/Skills/FileSystemSkillProvider.cs` | T2 |
| T3.2 | 单测：正常发现、缺 `SKILL.md`、非法 frontmatter、缺 `description`、重名去重、白名单过滤、超 `MaxSkills` 截断、目录不存在、文件超限 | `tests/ReActAgent.Tests/Tools/FileSystemSkillProviderTests.cs` | T3.1 |
| T3.3 | 单测：符号链接逃逸被拒绝（`SKILL.md` 指向目录外的软链）；资源登记只保留相对路径且不含符号链接 | 同上 | T3.1 |

**验证**：所有异常路径都有"跳过并继续"的断言；`Find` 大小写不敏感。

**提交**：`feat(tools): 实现文件系统技能提供方`

---

### T4 load_skill 工具（Tools）

> 目标：让模型能按名称取到技能正文。

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T4.1 | 实现 `LoadSkillTool`：参数 `name`（**不接受路径**）与可选 `resource`（附带资源相对路径）；命中则返回"标题 + 说明 + 正文"；未命中抛 `ToolExecutionException`（由执行器转错误观测）；正文按 `MaxBodyChars` 截断并标注原始长度 | `src/ReActAgent.Tools/Skills/LoadSkillTool.cs` | T1 |
| T4.2 | 实现资源读取通道：`ExposeResources=false` 时带 `resource` 的调用一律报错；开启时校验相对路径、规范化后必须位于技能目录内、拒绝符号链接与 `..` 穿越 | 同上 | T4.1 |
| T4.3 | 实现 `SkillToolRegistry`：实现 `IToolRegistry`，仅承载 `load_skill` 一个工具；技能未启用时为空注册表 | `src/ReActAgent.Tools/Skills/SkillToolRegistry.cs` | T4.1 |
| T4.4 | 单测：命中返回正文、未命中抛异常且消息含可用清单、超长截断、参数非法、**资源开关关闭时拒绝读取资源**、资源开启时越权路径被拒、空注册表不产出定义 | `tests/ReActAgent.Tests/Tools/LoadSkillToolTests.cs` | T4.1–T4.3 |

**验证**：`ToolExecutor` 对未知技能的调用 → 错误观测而非异常中断（复用现有执行器语义）。

**提交**：`feat(tools): 新增 load_skill 工具与技能工具注册表`

---

### T5 提示词注入（Core）

> 目标：把技能清单注入系统提示词，且不改动任何已有接口。

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T5.1 | 实现 `SkillAwarePromptBuilder`（装饰器）：包裹 `IPromptBuilder`，有技能时追加"可用技能"段并提示用 `load_skill` 加载正文；**无技能时返回内部构建器的原始结果（逐字节相同）** | `src/ReActAgent.Core/Prompting/SkillAwarePromptBuilder.cs` | T1 |
| T5.2 | 单测：有技能时追加清单、清单顺序稳定、`description` 为空的技能不进入清单、**无技能时与内部构建器逐字节相同（回归守护）** | `tests/ReActAgent.Tests/Core/SkillAwarePromptBuilderTests.cs` | T5.1 |

**验证**：`IPromptBuilder` 签名不变；`ReActAgent` 零改动。

**提交**：`feat(core): 新增技能感知的提示词装饰器`

---

### T6 装配与配置（Tools + Cli）

> 目标：把以上部件接起来，并保证默认关闭。

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T6.1 | `Tools/Extensions/ServiceCollectionExtensions.cs` 新增 `AddSkills()`：注册 `SkillOptions` 与 `ISkillProvider`（TryAdd），注册 `SkillToolRegistry` | `src/ReActAgent.Tools/Extensions/ServiceCollectionExtensions.cs` | T3, T4 |
| T6.2 | `Cli/Program.cs`：绑定 `Skills` 配置段；调用 `AddSkills()`；把 `SkillToolRegistry` 并入 `CompositeToolRegistry`；用 `services.Replace(...)` 把 `IPromptBuilder` 换成装饰器（`Enabled=false` 时返回默认构建器） | `src/ReActAgent.Cli/Program.cs` | T5, T6.1 |
| T6.3 | `appsettings.json` 新增 `Skills` 段（`Enabled=false`） | `src/ReActAgent.Cli/appsettings.json` | T6.2 |
| T6.4 | DI 单测：`AddSkills()` 后能解析 `ISkillProvider` 与 `SkillToolRegistry`；`Enabled=false` 时注册表不含 `load_skill`；`Enabled=true` 时含 `load_skill` | `tests/ReActAgent.Tests/Tools/SkillServiceCollectionExtensionsTests.cs` | T6.1 |

**验证**：默认配置下 CLI 的提示词与工具清单与改造前一致（手工比对 `--list-tools` 输出）。

**提交**：`feat(cli): 接入技能配置与加载`

---

### T7 端到端验证

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T7.1 | 新增示例技能 `samples/skills/demo-skill/SKILL.md`（用于手工验证与文档演示） | `samples/skills/demo-skill/SKILL.md` | — |
| T7.2 | 手工验证：① 默认配置提示词不变；② 启用后提示词含技能清单；③ 模型调用 `load_skill` 拿到正文并据此行动（真实模型验证）；④ 越权与异常路径行为符合预期 | 验证记录（写入 STATUS 文档） | T6 |

**验证**：真实模型下用 `--input` 触发技能加载，确认轨迹中出现 `load_skill` 行动记录。

**提交**：`test(cli): 补充示例技能与端到端验证记录`

---

### T8 文档

| ID | 任务 | 产出 | 依赖 |
|---|---|---|---|
| T8.1 | `docs/USAGE.md`：新增 `Skills` 配置表、技能目录格式说明、使用方式、**安全警告**（skill 等同于可执行代码、默认关闭的原因） | `docs/USAGE.md` | T6 |
| T8.2 | `README.md`：特性表补充"技能装载"，开发章节补充示例技能用法 | `README.md` | T6 |
| T8.3 | `docs/DEVELOPMENT_PLAN-STATUS.md`：新增技能支持小节，记录实现差异与已知限制 | `docs/DEVELOPMENT_PLAN-STATUS.md` | T7 |

**提交**：`docs: 补充技能配置、使用方式与安全约束`

---

## 2. 依赖关系

```
T1.1 ─┬─► T1.2 ─┐
       │         ├─► T2.1 ─► T2.2 ─► T3.1 ─► T3.2/T3.3 ─┐
       │         │                                          │
       │         └─────────────────────────────► T4.1 ─► T4.2 ─► T4.3 ─┤
       │                                                            │
       └─────────────────────────────────────────────► T5.1 ─► T5.2 ┤
                                                                    ▼
                                                          T6.1 ─► T6.2 ─► T6.3 ─► T6.4
                                                                    │
                                                                    ▼
                                                    T7.1 ─► T7.2 ─► T8.1/T8.2/T8.3
```

- T1、T2.1、T7.1 可并行起步。
- T6 是唯一的汇聚点，全部依赖在此收口。
- T8 依赖 T7（文档要写真实验证结论）。

---

## 3. 任务清单（可勾选）

| ID | 任务 | 阶段 | 状态 |
|---|---|---|---|
| T1.1 | `AgentSkill` 模型 | 契约 | ☑ |
| T1.2 | `ISkillProvider` 端口 | 契约 | ☑ |
| T2.1 | 引入 `YamlDotNet` 依赖 | 依赖 | ☑ |
| T2.2 | frontmatter 解析器实现 | 解析 | ☑ |
| T2.3 | frontmatter 解析器单测 | 解析 | ☑ |
| T3.1 | 文件系统技能提供方实现（含资源登记） | 发现 | ☑ |
| T3.2 | 技能发现单测（正常与异常路径） | 发现 | ☑ |
| T3.3 | 符号链接与资源登记单测 | 发现 | ☑ |
| T4.1 | `load_skill` 工具实现 | 工具 | ☑ |
| T4.2 | 资源读取通道与路径校验 | 工具 | ☑ |
| T4.3 | `SkillToolRegistry` 实现 | 工具 | ☑ |
| T4.4 | 工具单测（含资源开关与越权） | 工具 | ☑ |
| T5.1 | `SkillAwarePromptBuilder` 实现 | 注入 | ☑ |
| T5.2 | 装饰器单测（含回归守护） | 注入 | ☑ |
| T6.1 | `AddSkills()` DI 扩展 | 装配 | ☑ |
| T6.2 | Cli 装配与提示词替换 | 装配 | ☑ |
| T6.3 | `Skills` 配置段 | 装配 | ☑ |
| T6.4 | DI 装配单测 | 装配 | ☑ |
| T7.1 | 示例技能 | 验证 | ☑ |
| T7.2 | 端到端手工验证 | 验证 | ☑ |
| T8.1 | USAGE 文档 | 文档 | ☑ |
| T8.2 | README 文档 | 文档 | ☑ |
| T8.3 | STATUS 进度记录 | 文档 | ☑ |

---

## 4. 提交清单（执行顺序）

| # | 提交信息 | 覆盖任务 | 阶段 |
|---|---|---|---|
| 1 | `feat(abstractions): 新增技能模型与技能提供方端口` | T1.1, T1.2 | 契约 |
| 2 | `feat(tools): 引入YamlDotNet并实现技能frontmatter解析器` | T2.1–T2.3 | 解析 |
| 3 | `feat(tools): 实现文件系统技能提供方` | T3.1–T3.3 | 发现 |
| 4 | `feat(tools): 新增 load_skill 工具与技能工具注册表` | T4.1–T4.4 | 工具 |
| 5 | `feat(core): 新增技能感知的提示词装饰器` | T5.1, T5.2 | 注入 |
| 6 | `feat(cli): 接入技能配置与加载` | T6.1–T6.4 | 装配 |
| 7 | `test(cli): 补充示例技能与端到端验证记录` | T7.1, T7.2 | 验证 |
| 8 | `docs: 补充技能配置、使用方式与安全约束` | T8.1–T8.3 | 文档 |

---

## 5. 每个阶段的自检门禁

| 阶段 | 自检 |
|---|---|
| 全部 | `dotnet build`（零警告）、`dotnet test`（全绿）、`dotnet format --verify-no-changes`、`bash scripts/check-coverage.sh`（阈值不劣化）、`bash scripts/check-secrets.sh` |
| T5 | 额外：断言 `Skills.Enabled=false` 时提示词逐字节相同 |
| T6 | 额外：断言默认配置下 `--list-tools` 输出与改造前一致 |
| T7 | 额外：真实模型下确认轨迹出现 `load_skill` 行动记录 |

---

## 6. 回滚策略

| 情况 | 回滚方式 |
|---|---|
| 某个阶段出问题 | `git revert` 该阶段对应提交（各阶段独立提交，互不牵连） |
| 整体不想要该能力 | `Skills.Enabled=false` 即完全关闭；或回滚提交 6–8（装配与文档），保留契约与工具代码不影响运行时 |
| 提示词注入引发异常 | 把 `Enabled` 置回 `false`，装饰器自动退化为默认构建器 |

---

## 7. 风险登记（实施期需持续关注）

| # | 风险 | 监控点 | 处置 |
|---|---|---|---|
| R1 | skill 正文中的提示词注入 | 文档警告 + 只在显式目录加载 | 后续可加"可信目录"白名单 |
| R2 | 误把路径当技能名传入 | 工具只接受名称 | 已在 T4.1 固定 |
| R3 | 符号链接逃逸 | T3.3 单测 | 复用 `SandboxPathResolver` 思路 |
| R4 | 上下文膨胀 | `MaxSkills` / `MaxBodyChars` | 必要时下调默认值 |
| R5 | 工具选择精度下降 | `Enabled=false` 时不注册工具 | 已固定 |
| R6 | 会话历史被 skill 正文污染 | 正文作为工具观测进入历史 | 后续可加"不写入会话"选项 |
| R7 | 重复加载耗尽迭代 | 提示词提示 + `MaxIterations` 兜底 | 后续可为 Agent 传入每轮上下文 |
| R8 | 技能名冲突 | 扫描时去重并告警 | 已固定 |
| R9 | frontmatter 解析脆弱 | 失败即跳过并告警 | 已固定 |
| R10 | 分层违规 | 实现放 Tools、端口放 Abstractions | 提交前 review 检查依赖方向 |
| R11 | 现有接口破坏 | 装饰器方案，零接口变更 | 已固定 |

---

## 8. 确认记录

| # | 议题 | 确认结果 |
|---|---|---|
| 1 | 注入方式 | **渐进式披露**（D1 照推荐方案） |
| 2 | frontmatter 解析 | **可以引入 YAML 依赖包** → 引入 `YamlDotNet` 18.1.0（MIT、零传递依赖） |
| 3 | skill 附带资源 | **保留设计方案和预留逻辑** → 扫描登记 + 受控读取均实现，由 `Skills:ExposeResources` 控制，默认关闭 |

方案已确认，按 T1 → T8 顺序执行，每个任务完成即提交。
