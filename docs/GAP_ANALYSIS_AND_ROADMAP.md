# 能力差距调研与补齐 Roadmap

> 调研时间：2026-12（在线抓取各框架官方文档）
> 调研对象：OpenAI Agents SDK / Claude Agent SDK / LangGraph / CrewAI /
> Microsoft Agent Framework（AutoGen 已归档后的继任者）/ Dify
> 用途：确定 ReActAgent 与市面通用标准 agent 的能力差距，并给出可执行的补齐路线。
> 前置阅读：[DEVELOPMENT_PLAN.md](DEVELOPMENT_PLAN.md)、[AGENTS.md](../AGENTS.md)。

> **当前生效范围（2026-12，第四轮整改后）**：本文第 2 节的能力对账表与第 4 节的
> Phase A–I 排期是**调研快照**，不是当前的执行清单。当前实际执行的两份清单是：
> - [CURRENT_MUST_HAVE_SCOPE.md](CURRENT_MUST_HAVE_SCOPE.md)：M1–M3，**已全部落地**；
> - [NEXT_MUST_HAVE_SCOPE.md](NEXT_MUST_HAVE_SCOPE.md)：N1–N6，**当前批次**。
>
> 本文第 4 节各 Phase 的状态标记（哪些已收敛、哪些推后）见第 4 节开头的说明；
> 未被收敛进去的 Phase 继续按本文原优先级推后。

---

## 1. 调研方法与来源（在线核实）

| 框架 | 版本/状态 | 核实来源（抓取时间 2026-12） |
|---|---|---|
| OpenAI Agents SDK | Python，持续演进 | `openai/openai-agents-python` README、`openai.github.io/openai-agents-python/` |
| Claude Agent SDK | TypeScript/Python，持续演进 | `anthropics/claude-agent-sdk` README、`docs.claude.com/en/api/agent-sdk/overview` |
| LangGraph | v（低层编排框架） | `langchain-ai/langgraph` README（重定向至 `docs.langchain.com`） |
| CrewAI | 持续演进 | `crewAIInc/crewAI` README |
| AutoGen | **已归档** | `microsoft/autogen` README（官方标注 Archived，建议迁移 MAF） |
| Microsoft Agent Framework | 1.0，Python + **.NET** + Go | `microsoft/agent-framework` README |
| Dify | 开源 LLMOps 平台 | `langgenius/dify` README |

> 说明：context7 文档服务当时不可达（`fetch failed`），Google 站点被网络策略阻断；
> 以上结论均直接抓取官方 GitHub README 与官方文档站原文，未依赖第三方转述。
> 各框架的能力清单以其 README「Core concepts / Key Features / Capabilities」章节为准。

---

## 2. 市面标准 agent 能力总览（在线核实结论）

| 能力 | OpenAI Agents SDK | Claude Agent SDK | LangGraph | CrewAI | MAF（.NET） | Dify | ReActAgent 现状 |
|---|---|---|---|---|---|---|---|
| ReAct/对话循环 | ✅ | ✅（Claude Code 循环） | ✅（自建图） | ✅ | ✅ | ✅ | ✅（双模式） |
| 流式输入侧（SSE） | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅（含 tool_call 聚合） |
| 工具调用 | ✅（function/MCP/hosted） | ✅（内置文件/命令/联网） | ✅ | ✅ | ✅ | ✅ | ✅（6 内置 + MCP + 技能） |
| 会话记忆（短期） | ✅（Sessions，可选 Redis） | ✅（resume/fork） | ✅（checkpointer） | ✅ | ✅ | ✅ | ⚠️ 仅内存（ISessionStore 已抽象） |
| **长时记忆/向量记忆** | ⚠️ | ✅（Memory） | ✅（长期记忆） | ✅（memory/knowledge） | ✅ | ✅（知识库） | ❌ |
| **消息压缩/滚动摘要** | ⚠️（会话截断） | ✅（context 管理） | ✅ | ⚠️ | ✅ | ✅ | ❌（仅硬截断 500 条） |
| **RAG / 文档摄取** | ⚠️（hosted tools） | ✅（知识/检索） | ✅（生态） | ✅（knowledge） | ✅ | ✅（PDF/PPT 摄取） | ❌ |
| **多 Agent 委派（subagent/handoff）** | ✅（agents-as-tools / handoffs） | ✅（Subagents） | ✅（subgraphs） | ✅（Crews） | ✅（handoff pattern） | ✅ | ❌ |
| **图/状态机编排** | ⚠️（线性+handoff） | ⚠️ | ✅（graph+conditional edges） | ✅（Flows） | ✅（graph：sequential/concurrent/group） | ✅（workflow 画布） | ❌（固定 for 循环） |
| **规划与反思** | ⚠️ | ⚠️ | ✅（生态） | ⚠️ | ✅ | ✅ | ❌（仅观测回喂式自纠） |
| **人机协作（HITL/审批）** | ✅（Human in the loop） | ✅（Permissions/approvals） | ✅（interrupts） | ✅（human input） | ✅ | ✅ | ❌ |
| **护栏（guardrails）** | ✅ | ✅（permissions） | ⚠️ | ✅ | ✅（middleware） | ✅ | ❌ |
| **生命周期钩子** | ✅（hooks） | ✅（hooks） | ✅（图节点） | ✅（Flows） | ✅（middleware） | ✅ | ⚠️（仅只读 TraceSink） |
| **结构化输出** | ✅（Responses 协议） | ✅ | ✅ | ✅（output_pydantic/output_json） | ✅ | ✅ | ❌（无 response_format） |
| **多模态输入** | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ❌（Content 为纯 string） |
| **嵌入模型（embedding）** | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ❌ |
| **跨厂商模型路由/回退** | ✅（100+ LLM） | ⚠️ | ✅ | ✅ | ✅（多 provider） | ✅（数百模型） | ⚠️（单 provider 手切） |
| **可观测导出（OTel/Langfuse）** | ✅（tracing UI） | ✅（OpenTelemetry） | ✅（LangSmith） | ✅（AMP/控制面） | ✅（OpenTelemetry） | ✅（Opik/Langfuse/Arize） | ❌（仅内生轨迹） |
| **成本估算** | ✅（tracing） | ✅（cost & usage） | ✅（LangSmith） | ✅ | ✅ | ✅ | ⚠️（有 token 无价格） |
| **评测体系** | ⚠️ | ⚠️ | ✅（LangSmith evals） | ⚠️ | ✅ | ✅（LLMOps 标注） | ❌ |
| **服务化/API 宿主** | ✅（Agents API） | ✅ | ✅（Platform） | ✅（AMP） | ✅（Foundry hosted） | ✅（BaaS） | ❌（仅 CLI） |
| **长时任务/沙箱执行** | ✅（sandbox agents） | ✅（Claude Code） | ✅（durable execution） | ⚠️ | ✅（durability） | ✅（agent sandbox） | ❌ |
| **语音/实时** | ✅（realtime/voice） | ⚠️ | ⚠️ | ❌ | ⚠️ | ⚠️ | ❌ |

> ReActAgent 现状列：✅=已有且达标；⚠️=部分/抽象未实现；❌=缺失。
> 注：AutoGen 已归档，后续不再作为对标对象，统一以 MAF 为准。

---

## 3. 差距结论（基于在线核实）

### 3.1 结构性短板（三大块）

1. **记忆只有内存、无压缩无检索**：
   `ISessionStore` 抽象了存储，但只有内存实现；消息超 500 条硬截断，无滚动摘要；
   无向量/语义记忆；无 embedding 端口。所有主流框架均具备长期记忆 + 摘要。
2. **只有单 Agent 线性循环**：
   无子代理委派（MAF/OpenAI 的 handoff、Claude 的 subagents）、无图编排
   （MAF 的 sequential/concurrent/group）、无规划-执行、无反思、无人机协作。
3. **只有 CLI 宿主**：
   无 HTTP/SSE 输出协议、无 OTel 导出、无评测体系、无成本估算、无模型路由。

### 3.2 单项缺失（低成本、易补齐）

- `response_format` 结构化输出（协议层手写，加字段成本极低）
- 多模态消息（content-array）
- 生命周期钩子（现 TraceSink 只读，无法拦截）
- 护栏（输入/输出校验、提示注入防护）
- 工具权限粒度（按会话/用户）
- web search / 数据库等常用工具

### 3.3 明确不对标（超出本演示项目定位）

实时语音（OpenAI realtime/voice）、容器沙箱执行（Claude Code / sandbox agents）、
no-code GUI（Dify / AutoGen Studio）、托管平台（Foundry / LangGraph Platform / Dify Cloud）、
A2A 协议互操作、完整 LLMOps。

---

## 4. Roadmap

> 编排原则：每个阶段"可编译 + 测试通过"方可进入下一阶段（沿用 DEVELOPMENT_PLAN 的
> Milestone 门禁）；优先落点在**既有扩展点**（见 AGENTS.md §12），不破坏现有公开契约；
> 第三方包只允许出现在实现层（AGENTS.md §3 硬性约束）。
>
> **收敛与实施状态（2026-12）**：本 Roadmap 已被收敛为
> [CURRENT_MUST_HAVE_SCOPE.md](CURRENT_MUST_HAVE_SCOPE.md) 中的 8 项必须能力，
> 并已全部落地（A/B/C/D/H3/I5/B3 对应项）。下列各阶段中未被收敛进去的部分
> （多模态、RAG 检索、多 Agent 编排、图编排、护栏规则、ask_user、挂起恢复、
> 服务化宿主、OTel、评测体系、web_search/sql 工具、长时任务、跨厂商 failover）
> **按原优先级继续推后**，触发条件见收敛文档第 3 节。
>
> 估时按单人粗略工期，与 DEVELOPMENT_PLAN §11 口径一致（人日）。

### Phase A —— 记忆升级（P0，≈3 人日）

**目标**：长会话可续、跨进程可续、上下文有界。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| A1 消息滚动摘要 | Core/Sessions 新增 `IMessageSummarizer` 端口（Abstractions）+ `SummarizingSessionStore` 装饰 | 消息超阈值（如 40 条）时把早期对话压缩为摘要消息并截断原文 | 长会话 token 占用单调有界；摘要前后语义可复核（摘要为模型生成，工具化） |
| A2 会话持久化 | Core 新增 `FileSystemSessionStore`（`ISessionStore` 新实现，零第三方包） | JSON 落盘 `REACT_SESSION_DIR`；会话续接跨进程可用 | 进程重启后 `ResumeAsync` 可续接；单测覆盖并发写入 |
| A3 上下文 token 预算 | Core 请求前裁剪（字符级估算 + 硬上限，对齐 `MaxContextTokens`） | 超限时优先裁最早消息，保留摘要与系统提示词 | 超出上限的会话请求前被裁剪而非服务端 400 |

### Phase B —— 模型面与协议增强（P0，≈2 人日）

**目标**：补上"通用 agent 基本盘"里协议层的两处缺口。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| B1 结构化输出 | `ChatRequest.ResponseFormat`（`json_object` / `json_schema`）+ `OpenAiProtocolMapper` 透传 + `AgentOptions.StructuredOutput` | 领域模型 + DTO + 配置，零 Core 改动 | 集成测试验证模型返回可解析 JSON |
| B2 多模态消息 | `ChatMessage.Content` 支持 content-array（text/image_url） | 领域模型 + DTO 映射 + `ToolSchemaFactory` 不受影响 | 单测覆盖映射；集成测试传图 |
| B3 `IEmbeddingModel` 端口 | Abstractions 新增端口 + OpenAI embedding 适配（为 Phase F 铺路） | 端口 + 适配器 + DI 装配 | 端口可被替换实现；单测零网络 |

### Phase C —— 生命周期钩子与护栏（P1，≈3 人日）

**目标**：把"只读轨迹"升级为"可拦截管线"（对齐 MAF middleware / Claude hooks）。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| C1 `IAgentHooks` 钩子接口 | Core 新增；`ReActAgent` 主循环在 5 个点调用（tool 前/后、每轮推理后、终止前、答案后） | 默认 `NoOpHooks`，旧行为零变化 | 钩子可拦截/改写；单测验证调用序 |
| C2 护栏 | Abstractions 端口 `IInputGuardrail` / `IOutputGuardrail` + 钩子接入 | 输入话题过滤、输出长度/格式校验 | 命中护栏时任务以明确原因终止 |
| C3 输出 PII 脱敏 | 复用 `SecretRedactor` 概念，作用于模型输出（不只轨迹） | Core 输出管线装饰 | 敏感模式在最终答案中不可见 |

### Phase D —— 人机协作（P1，≈3 人日）

**目标**：危险操作可审批、信息不足可追问（对齐 OpenAI HITL / Claude permissions）。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| D1 `IConfirmationProvider` 端口 | Abstractions；Cli 交互实现（stdin 确认），库内默认拒绝 | 写文件/HTTP 写/Shell 在执行前查批准策略（复用 `ToolOptions` 开关） | 默认配置下危险操作被拒；显式授权后可放行 |
| D2 `ask_user` 工具 | `ITool` 新实现，挂 `IConfirmationProvider` | 模型可主动向用户提问 | 工具结果=用户输入；超时转错误观测 |
| D3 暂停/恢复语义 | `IAgent` 增加"等待人工输入"挂起点；`ResumeAsync` 从挂起点续跑 | 会话存储记录挂起状态 | 挂起后恢复不丢上下文；单测覆盖 |

### Phase E —— 多 Agent 编排（P1，≈4 人日）

**目标**：单 Agent → 可委派（对齐 MAF handoff / OpenAI agents-as-tools）。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| E1 `SubAgentTool`（Agent-as-Tool） | Tools 层新 `ITool` 实现，内部持有独立 `IAgent` | 子代理独立策略/工具集/会话；主循环零改动 | 单测：子代理结果作为观测回喂 |
| E2 Handoff 语义 | `AgentResult` 增加转交目标；`IAgent` 增加委派入口 | 与 E1 复用同一委托机制 | 集成：两代理接力完成复合任务 |
| E3 图编排（先行 3 种 pattern） | Core 新增 `IWorkflow` 抽象：sequential / concurrent / conditional | 对齐 MAF graph patterns；`ReActAgent` 作为图节点复用 | 三种 pattern 各有单测；可嵌套 |

> **实施状态（2026-12 第 3 轮）**：E1–E3 已全部落地，详见
> [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md) 第 16 节。

### Phase F —— RAG 与知识接入（P1，≈3 人日）

**目标**：让 Agent 能按语义检索知识（对齐 Dify knowledge / CrewAI knowledge）。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| F1 文档摄取工具 | Tools 新 `ingest_document`（txt/md，PDF 后续）+ chunk 切分器 | 依赖 B3 embedding | 摄取后 chunk 可检索；越权路径被拒 |
| F2 `IChunkStore` 端口 + 内存实现 | Abstractions 端口 + Core/Tools 实现（对齐 ISessionStore 模式） | 先内存后持久 | 端口可替换；单测覆盖 |
| F3 `retrieve` 工具 | 检索结果作为工具观测注入上下文（复用 ReAct 机制） | 查询 → 向量相似度 → 结果回喂 | 集成：基于文档内容回答问题 |

### Phase G —— 规划与反思（P2，≈2 人日）

**目标**：从"逐轮反应"升级为"先规划后执行"（对齐 MAF / Deep Agents）。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| G1 `PlanAndExecuteStrategy` | Core/Reasoning 新 `IReasoningStrategy` 实现 | 先产出计划再逐条执行核对；可配开关 | 复杂任务步骤数下降；单测覆盖 |
| G2 `ReflectionStrategy` | Core/Reasoning 新实现（Reflexion 式自我批评轮） | 可配成本阈值（默认关） | 命中反思轮时轨迹可区分 |

> **实施状态（2026-12 第 3 轮）**：G1–G2 已落地（`Agent:EnablePlanning`、
> `Agent:EnableReflection` 两个开关，默认关闭），详见
> [DEVELOPMENT_PLAN-STATUS.md](DEVELOPMENT_PLAN-STATUS.md) 第 17 节。

### Phase H —— 服务化与可观测导出（P2，≈4 人日）

**目标**：CLI → 可集成组件 + 可接入标准观测平台。

| 任务 | 落点 | 改动 | 验收 |
|---|---|---|---|
| H1 `ReActAgent.Hosting` 新项目 | HTTP + SSE 输出端点（`/chat` 流式），复用 `IAgent` | 把 `TraceEvent` 转 SSE 事件外发 | 流式 curl 可验证；无密钥可跑桩 |
| H2 OpenTelemetry 导出 | Core 新增 `OtelTraceSink`（`ITraceSink` 装饰器实现） | 事件 → OTel span；对齐 MAF/Claude 的 OTel | 本地 OTLP 端点可见 span 树 |
| H3 成本估算 | Core `TokenUsage` → 单价换算（可配单价表） | 轨迹与结果携带成本 | 单测覆盖多模型单价 |
| H4 评测体系（MiniEval） | 新 `tests/ReActAgent.Eval`：JSONL 数据集（input/golden）→ 跑批 → 打分（精确/LLM-judge 可选）→ 回归报告 | 对齐 LangSmith evals 的离线版 | 数据集可跑；失败用例可定位 |

### Phase I —— 工具生态与工程补强（P2/P3，≈3 人日）

| 任务 | 落点 | 验收 |
|---|---|---|
| I1 `web_search` 工具（搜索引擎 API 封装，域名白名单） | Tools/BuiltIn | 白名单外引擎被拒 |
| I2 `sql_query` 工具（只读 SQL + 连接配置） | Tools/BuiltIn | 只读校验；非法连接被拒 |
| I3 长时任务工具语义（返回 job id + 轮询查询工具） | Tools + Abstractions `LongRunningToolResult` | 异步任务可跨轮完成 |
| I4 跨厂商 failover（`IModelProvider` 组合：主备切换） | Abstractions/OpenAI | 主 5xx → 备自动接管 |
| I5 工具权限粒度（按会话/用户授权，替代全局白名单一刀切） | Core `IAuthorizationPolicy` | 越权调用被拒并有回归测试 |

### 排期汇总

| 阶段 | 优先级 | 估时 | 依赖 | 里程碑验收点 |
|---|---|---|---|---|
| A 记忆升级 | P0 | 3d | 无 | 长会话 + 跨进程续接可用 |
| B 模型面增强 | P0 | 2d | 无 | 结构化输出 + 多模态 + embedding 端口 |
| C 钩子与护栏 | P1 | 3d | B1 | 可拦截管线 + 护栏生效 |
| D 人机协作 | P1 | 3d | C1 | 危险操作审批 + 可追问 |
| E 多 Agent 编排 | P1 | 4d | D3 | 子代理 + handoff + 三种 pattern |
| F RAG | P1 | 3d | B3 | 文档可摄取可检索可回答 |
| G 规划与反思 | P2 | 2d | A1 | 规划式执行可选 |
| H 服务化/观测/评测 | P2 | 4d | C1 | SSE 宿主 + OTel + 评测跑批 |
| I 工具与工程 | P2/P3 | 3d | 无 | 新工具上线 + failover 生效 |

**总计 ≈ 27 人日**，建议分 4 个迭代：
- 迭代 1（P0，A+B）：记忆与协议基本盘 → "通用 agent 底线能力"
- 迭代 2（P1，C+D+E）：钩子 → 人机协作 → 多 Agent → "可委托、可管控"
- 迭代 3（P1，F + G）：知识接入 + 规划反思 → "能检索、会规划"
- 迭代 4（P2，H+I）：服务化 + 观测 + 评测 + 工具生态 → "可集成、可度量"

---

## 5. 实施风险与缓解

| 风险 | 影响 | 缓解 |
|---|---|---|
| 滚动摘要可能丢失关键事实 | 长会话答案质量下降 | 摘要阈值可配 + 摘要内容同步进轨迹；提供"摘要与原文并存"选项 |
| 子代理嵌套导致 token 成本膨胀 | 成本失控 | 子代理深度上限（`MaxSubAgentDepth`）+ 独立预算 |
| 钩子增加主循环复杂度 | 回归风险 | 默认 NoOp + 钩子调用序单测 + 全量回归（现有 387 单测兜底） |
| 结构化输出各厂商实现不一致 | 协议层行为分叉 | `response_format` 走 `ExtraBody` 兜底；不支持厂商自动降级为提示词约束 |
| 评测数据质量不足 | 评测失真 | 先内置小型 golden 集 + 人工复核流程，再扩数据集 |
| SQLite/向量库引入第三方包 | 违反 AGENTS.md 依赖规则 | 持久化先做零依赖文件实现；SQLite/向量库放新实现层项目（Phase F 之后评估） |

---

## 6. 上线顺序与验收门禁

每个阶段合并时执行与既有 Milestone 相同的自检清单（AGENTS.md §10）：
`dotnet build` 零警告、`dotnet test` 全绿、`dotnet format --verify-no-changes`、
`bash scripts/check-coverage.sh`（Core/OpenAI/Tools ≥ 80%）、`bash scripts/check-secrets.sh`。

---

## 7. 文档留痕要求

- 每个阶段完成后同步更新本 Roadmap（勾选状态）与 `docs/DEVELOPMENT_PLAN-STATUS.md`。
- 涉及规范变更（如新端口、新第三方包）需在 AGENTS.md「规范变更记录」留痕。
- 接口签名变更与实现变更分开提交（Conventional Commits，scope 按项目名）。
