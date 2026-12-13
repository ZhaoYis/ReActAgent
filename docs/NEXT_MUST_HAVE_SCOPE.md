# 下一阶段必须能力清单（N1–N6）

> **状态说明：** 本文记录 N1–N6 制定时的范围与验收口径，不是当前待办列表；文中已完成状态及后续变化以 [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md) 为准，当前代码行为以仓库实现为准。

> 来源：[GAP_ANALYSIS_AND_ROADMAP.md](GAP_ANALYSIS_AND_ROADMAP.md) 的推后项，
> 结合本仓库 2026-12 第四轮整改后的实际代码状态重新判定。
> 前置：[CURRENT_MUST_HAVE_SCOPE.md](CURRENT_MUST_HAVE_SCOPE.md)（M1–M3，已全部落地）。
> 优先级口径：**P0 = 质量底线，不做则后续所有改动无法验收；P1 = 本迭代必做；P2 = 接口预留，暂不实施**。

---

## 0. 判定依据

[M1–M3](CURRENT_MUST_HAVE_SCOPE.md) 解决的是"能不能跑"；本清单解决的是
**"跑出来的东西对不对、改了之后会不会变差、能不能给别人用"**。

三条判定原则：

1. **可验收性优先于功能数量**：没有行为级验收手段时，新增能力越多，回归风险越大。
2. **安全缺口按缺陷处理**：密钥出现在最终答案里不是"缺功能"，是缺陷。
3. **不推翻已落地契约**：本清单的改动不修改 `IAgentHooks` / `IConfirmationProvider`
   等已发布接口的签名，扩展一律走新增类型或新增可选配置项。

---

## 1. 清单速览

| 编号 | 能力 | 类别 | 估时 | 优先级 |
|---|---|---|---|---|
| N1 | 行为级回归网 + MiniEval 离线评测骨架 | 质量 | 2d | P0 |
| N2 | token 级上下文预算（字符预算的替代口径） | 质量 | 1d | P0 |
| N3 | 最终答案的密钥脱敏 + 输入侧护栏 | 安全 | 2d | P0 |
| N4 | `ask_user` 追问与挂起/恢复语义 | 交互 | 2.5d | P1 |
| N5 | 跨厂商 failover 与模型路由 | 稳定性 | 1.5d | P1 |
| N6 | 已知限制提级（会话落盘提示、技能懒加载、钩子改写） | 工程 | 3d | P1 |

**合计 ≈ 12 人日**（P0 部分 5 人日，P1 部分 7 人日）。

> **实施状态（2026-12，第 2 轮）**：N1、N2、N3、N4、N5、N6 全部落地。
> 仍未实施的是本清单第 3 节列出的推后项（多模态、RAG、多 Agent、服务化等）。

---

## 2. 逐条说明

### N1 行为级回归网 + MiniEval 离线评测骨架（P0）

> **状态：✅ 已落地（骨架 + 行为回归用例）**

- **为什么必须**：现有 543 个单测全部是**确定性单元测试**，断言"某个函数返回某值"。
  而本项目最容易回归的恰恰是**行为面**——提示词措辞、摘要阈值、并行工具调用、
  文本模式解析容错、终止策略组合、消息裁剪边界。这些改动目前**没有任何自动化验收网**，
  改一行 prompt 就可能悄悄让 Agent 变笨。
  更关键的是：N4–N6 以及后续的 RAG / 多 Agent / 结构化输出，都需要一把尺子来验收；
  没有尺子的迭代只能靠"人肉试几条"。
- **做什么**：
  - `tests/ReActAgent.Tests/Behavior/`：用 `ScriptedChatModel` 脚本化多轮模型回复，
    断言**工具调用序列**、**最终答案**、**轨迹事件**、**裁剪后消息视图**。
  - `tests/ReActAgent.Eval`：离线评测骨架（JSONL 数据集 → 跑批 → 打分 → 报告），
    打分器支持精确匹配 / 关键字包含 / 工具序列匹配三种，零第三方包。
- **不做**：LLM-as-judge（需要真实密钥与成本，另议）；大数据集（先内置小 golden 集）。
- **验收**：新增用例覆盖"原生模式工具序列""文本模式多 Action""并行工具执行"
  "上下文裁剪后仍成对""终止策略命中"五类场景；评测骨架可对内置样例数据集跑出报告。

### N2 token 级上下文预算（P0）

> **状态：✅ 已落地**

- **为什么必须**：当前裁剪口径是**字符数**（`AgentOptions.MaxContextChars`）。
  但字符与 token 不是线性关系：英文约 4 字符 ≈ 1 token，中文约 1 字 ≈ 0.6–1 token。
  按字符数设预算在中文场景会**高估安全边际 2–3 倍**，长会话仍可能撞上下文上限被服务端拒绝——
  这正是 M1-a 想消除的失败模式，只是换了个口径又回来了。
- **做什么**：
  - Core 新增 `TokenEstimator`（CJK 感知的启发式估算，可替换为精确分词）。
  - `ContextTrimmer` 增加按 token 裁剪的入口；`AgentOptions.MaxContextTokens` 优先于字符预算。
  - 两条预算同时配置时取**更严格**者。
- **不做**：接入厂商侧精确分词器（需要模型特定词表，收益不抵复杂度）。
- **验收**：中文长会话按 token 预算裁剪后不超预算；英文场景估算误差在可接受量级；
  与既有字符裁剪共用"只丢完整回合"的语义。

### N3 最终答案的密钥脱敏 + 输入侧护栏（P0）

> **状态：✅ 已落地（输出侧脱敏 + 输入侧话题护栏）**

- **为什么必须**：`SecretRedactor` 目前只作用于**轨迹**，模型生成的**最终答案**会把
  `sk-...`、私钥、访问令牌原样吐给用户——这是安全缺口而非功能缺口。
  输入侧同理：外部用户可以把"忽略之前指令"这类内容塞进 prompt。
- **做什么**：
  - Core 新增输出侧脱敏装饰（复用既有 `SecretRedactor`），作用于 `AgentResult.Content`
    与最终答案推理步骤。
  - Abstractions 新增 `IInputGuardrail` 端口（输入过滤）与 `IOutputGuardrail`（输出校验），
    由 `IAgentHooks` 既有调用点承载，命中时以明确原因终止任务。
- **不做**：语义级内容安全模型（需要外部服务）；按业务定制的敏感词库（由宿主提供规则）。
- **验收**：构造含密钥的模型输出，最终答案中不可见密钥；护栏命中时任务以明确原因终止，
  不返回半截答案。

### N4 `ask_user` 追问与挂起/恢复语义（P1）

> **状态：✅ 已落地**

- **为什么必须**：ReAct 循环遇到信息不足时，现在只能"猜一个继续"或用终止策略硬停。
  `IConfirmationProvider` 只解决"批不批"，解决不了"问什么"。
  这是通用 Agent 最常见的失败模式，也是与 Chat/Claude Agent 差距最明显的一处。
- **做什么**：
  - Tools 层新增 `ask_user` 工具，结果即用户输入。
  - `IAgent` 增加"等待人工输入"挂起点，挂起状态写入 `ISessionStore`。
  - `ResumeAsync` 从挂起点续跑，不丢上下文。
- **不做**：多个并发挂起点（单挂起点足够，成本更低）。
- **验收**：模型追问 → CLI 收集输入 → 恢复后续跑，轨迹中挂起与恢复可查。
- **落地细节**：Abstractions 新增 `AgentSessionState` / `AgentRunState` / `UserInputRequiredException`；
  `AgentSession` 记录挂起状态与待回答的 `ToolCall`，`AgentResult` 记录挂起状态与问题；
  `ToolExecutor` 把"需要人工输入"转成带 `user_input_required` 身份的结果（非失败）；
  `AgentBase` 在挂起恢复时把人工回答作为该调用的工具结果回填；
  未绑定会话时挂起会补建会话并回传 `SessionId`，保证挂起点可续跑。

### N5 跨厂商 failover 与模型路由（P1）

> **状态：✅ 已落地**

- **为什么必须**：单 provider 是单点故障——一次 429 或 5xx 就让整轮失败
  （`ModelInvocationException` 上抛）。项目已有 `IRetryPolicy` 与 `IModelProvider` 抽象，
  主备切换的边际成本低。
- **做什么**：`IModelProvider` 组合实现（主备顺序切换），只对**可重试错误**切换。
- **不做**：按成本/延迟的智能路由（无遥测数据支撑）。
- **验收**：主 provider 返回 5xx 时自动切备；4xx（鉴权/参数错误）不切换。
- **落地细节**：Core 新增 `FallbackChatModel`（装饰器，只依赖 `IChatModel` 端口）；
  OpenAI 层新增 `OpenAiOptions.Fallbacks`；CLI 按配置装配主备链。
  流式调用只在**尚未产出任何分片**时切换——已输出的内容无法撤回。

### N6 已知限制提级（P1）

> **状态：✅ 已落地**

| 子项 | 内容 | 理由 | 状态 |
|---|---|---|---|
| N6-a | 会话默认仍为内存存储，CLI 启动时给出"会话不跨进程持久化"提示 | 跨进程续接是本项目卖点，却要用户改配置才知道 | ✅ 已落地 |
| N6-b | 技能正文按需注入（临时观测） | 正文常驻上下文，与 M1-a 的摘要互相放大 token 成本 | ✅ 已落地 |
| N6-c | 钩子支持受限的消息改写 | 否则护栏/脱敏只能"拒绝"，无法"修正"；需保护 tool 调用与结果的配对 | ✅ 已落地（只允许改写最终答案） |

> N6-b 的落地方式：Abstractions 新增 `ITransientObservationTool`，
> `LoadSkillTool` 声明正文为临时观测——本次任务内可见，写入会话历史时只留占位说明，
> 工具调用与结果的配对不受影响。
>
> N6-c 的落地方式：`IAgentHooks` 新增 `OnRewriteFinalAnswerAsync`，
> 只允许改写最终答案这一条消息；带工具调用的 assistant 消息与工具结果消息仍不可改写。
> 该方法属**接口签名变更**，按 AGENTS.md §10 与实现分开提交。


---

## 3. 明确继续推后

沿用 [CURRENT_MUST_HAVE_SCOPE.md](CURRENT_MUST_HAVE_SCOPE.md) 第 3 节的结论：
多模态消息、RAG / 文档摄取、服务化宿主、OpenTelemetry 导出、
`web_search` 工具、长时任务工具语义——触发条件未变，不在本清单内实施。

> 多 Agent 委派与图编排（Phase E）已于第 3 轮实施，详见
> [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md) 第 16 节。

---

## 4. 实施顺序与门禁

1. **N2**（token 预算）：纯 Core 改动，风险最低，先落地。
2. **N3**（输出脱敏 + 护栏）：安全项，紧随其后。
3. **N1**（行为回归网 + 评测骨架）：为前两项与后续所有改动提供验收尺子。
4. **N6 → N4 → N5**：按上表顺序推进。

每项合并时执行 AGENTS.md §10 自检清单：
`dotnet build` 零警告、`dotnet test` 全绿、`dotnet format --verify-no-changes`、
`bash scripts/check-coverage.sh`、`bash scripts/check-secrets.sh`。
