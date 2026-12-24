# ReAct Agent

通用 ReAct（Reasoning + Acting）智能体，基于 **.NET 10 / C# 14** 实现，
模型接入遵循 **OpenAI 标准协议**（`/v1/chat/completions`，含 `tools` 与 SSE 流式）。

```bash
# 单次提问
dotnet run --project src/ReActAgent.Cli -- --input "1+1 等于几"

# 交互模式
dotnet run --project src/ReActAgent.Cli

# 列出可用工具
dotnet run --project src/ReActAgent.Cli -- --list-tools
```

## 核心能力

| 能力 | 说明 |
|---|---|
| **双 ReAct 模式** | `NativeToolCall`（原生 function calling，推荐）/ `Textual`（经典 Thought-Action-Observation 文本协议） |
| **流式输出** | SSE 增量输出；流式下工具参数按 `index` 跨分片聚合，聚合完整才执行工具 |
| **可插拔工具集** | 内置计算器/时间/文件/HTTP/Shell 工具；MCP 服务器工具与内置工具完全等价 |
| **会话记忆** | `ISessionStore` 抽象：内存实现（默认）/ 文件实现（跨进程可续接），由 `ISessionStoreFactory` 按配置挑选，同会话的读改写原子化 |
| **危险操作需确认** | 有副作用的工具（写文件、执行进程、HTTP 写请求）执行前需人工确认，**默认拒绝**；只读工具不受影响 |
| **上下文有界** | 请求前按"完整回合"裁剪历史，长会话可滚动摘要；摘要与成本进入轨迹可复核 |
| **技能装载** | 渐进式披露：提示词只放技能清单，正文按需用 `load_skill` 加载；默认关闭，仓库示例配置只扫描随应用分发的示例技能 |
| **智能体灵魂** | 人设（一段自由文本，名字也写在其中）前置注入系统提示词；默认内置人设「小艺」，支持 `SOUL.md` 系统级文件（内容逐字使用，不解析）；仓库示例配置指向随应用分发的 `soul/SOUL.md` |
| **自我纠正** | 工具异常/超时/不存在一律转为错误观测回喂模型，而不是中断流程 |
| **可观测** | `ITraceSink` 抽象：控制台渲染、JSONL 落盘、内存记录 |
| **协议中立** | 不引入任何厂商 SDK；换服务商只改 `BaseUrl` + `Model` |

## 配置

密钥只从环境变量读取，不入库：

```bash
export OPENAI_API_KEY=sk-xxxx
export OPENAI_BASE_URL=https://api.openai.com/v1
export OPENAI_MODEL=gpt-4o-mini
```

本机长期使用也可以把私有配置写进 `src/ReActAgent.Cli/appsettings.Development.json`
（该文件已被 `.gitignore` 排除）；提交前用 `bash scripts/check-secrets.sh` 扫描。

### 危险操作的人工确认

默认开启（`Approval:RequireApproval=true`）：**有副作用的工具调用会被拒绝，直到获得确认**。

- 只读工具（计算、取时间、读文件、列目录、GET/HEAD 请求）不受影响，直接执行；
- 交互式终端下会打印工具名与**完整参数**，由你决定是否放行；
- 输入被重定向（管道、CI）时无法交互，这类调用会**直接被拒绝**，启动时会打印提示；
- 确认过的工具可在当前会话内授权（交互模式 `/grant <工具名>`），之后不再重复询问；
- 需要恢复"直接执行"的行为：设置 `Approval:RequireApproval=false`。

其余配置见 `src/ReActAgent.Cli/appsettings.json`，完整说明见 [docs/USAGE.md](docs/USAGE.md)。
验收步骤见 [docs/ACCEPTANCE_CHECKLIST.md](docs/ACCEPTANCE_CHECKLIST.md)。

## 项目结构

```
src/
├── ReActAgent.Abstractions   领域模型 + 端口接口 + 异常体系（零第三方依赖）
├── ReActAgent.Core            ReAct 循环、推理策略、终止策略、工具执行、记忆、追踪
├── ReActAgent.OpenAI          OpenAI 协议适配器（DTO、映射、HTTP、SSE）
├── ReActAgent.Tools           工具实现、注册表、JSON Schema 生成、技能装载
├── ReActAgent.Mcp             MCP 客户端（官方 MCP C# SDK 适配层）
├── ReActAgent.HttpApi         HTTP API 层（Controller、请求/响应契约、SSE、Swagger）
├── ReActAgent.Hosting         服务宿主（只做进程装配与启动）
└── ReActAgent.Cli             演示宿主（唯一允许写控制台的项目）
tests/
├── ReActAgent.Tests           单元测试（零网络）
├── ReActAgent.Tests.Integration  集成测试（需环境变量，缺失时自动跳过）
└── ReActAgent.SessionProbe    跨进程锁竞争探针（测试辅助程序，非测试项目）
samples/                       示例数据的唯一来源（构建时随 CLI 分发到输出目录）
├── skills/demo-skill/         示例技能（SKILL.md 格式参考）
└── soul/SOUL.md               示例灵魂（人设文件格式参考）
scripts/
├── check-coverage.sh          覆盖率门禁
├── check-secrets.sh           密钥扫描
└── check_coverage.py          覆盖率汇总与阈值判定
```

依赖方向严格单向内：`Cli / Hosting → (HttpApi | Core | OpenAI | Tools | Mcp) → Abstractions`，
其中 `HttpApi` 只依赖 `Core` 与 `Abstractions`。

第三方依赖：`Tools` 引入 `YamlDotNet`（MIT）解析技能包 frontmatter；
`Mcp` 引入官方 MCP C# SDK 的 `ModelContextProtocol.Core` 2.4.0（Apache-2.0），协议实现由 SDK 承担；
`HttpApi` 引入 `Swashbuckle.AspNetCore` 11.0.1（MIT）生成 OpenAPI 文档与 Swagger UI。

## 开发

```bash
dotnet build                      # 必须零警告
dotnet test                       # 全部测试
dotnet test --filter "Category!=Integration"   # 排除需要真实密钥的集成测试
dotnet format --verify-no-changes
bash scripts/check-coverage.sh    # 覆盖率门禁（Core/OpenAI/Tools ≥ 80%）
bash scripts/check-secrets.sh     # 密钥扫描
```

## 文档

| 文档 | 内容 |
|---|---|
| [AGENTS.md](AGENTS.md) | 开发规范（强制约束） |
| [REVIEW.md](REVIEW.md) | 评审规则：失败红线、必审区域、分档输出 |
| [docs/REVIEW_CHECKLIST.md](docs/REVIEW_CHECKLIST.md) | AI 评审者的逐条执行清单 |
| [docs/DEVELOPMENT_PLAN.md](docs/DEVELOPMENT_PLAN.md) | 路线图、里程碑、验收标准、风险表 |
| [docs/DEVELOPMENT_PLAN-STATUS.md](docs/DEVELOPMENT_PLAN-STATUS.md) | 当前实现进度、与原计划的差异、已知限制；历史计划中的状态变更以本文为准 |
| [docs/REMEDIATION_PLAN.md](docs/REMEDIATION_PLAN.md) | 遗留问题修复计划与执行记录 |
| [docs/SKILL_DESIGN.md](docs/SKILL_DESIGN.md) | 技能注入与使用的设计方案 |
| [docs/SKILL_IMPLEMENTATION_PLAN.md](docs/SKILL_IMPLEMENTATION_PLAN.md) | 技能支持的实施任务计划 |
| [docs/AGENT_SOUL_DESIGN.md](docs/AGENT_SOUL_DESIGN.md) | 智能体灵魂的设计方案 |
| [docs/AGENT_SOUL_IMPLEMENTATION_PLAN.md](docs/AGENT_SOUL_IMPLEMENTATION_PLAN.md) | 智能体灵魂的实施任务计划 |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | 分层详解与数据流 |
| [docs/ARCHITECTURE_DIAGRAM.md](docs/ARCHITECTURE_DIAGRAM.md) | 系统架构图（Mermaid） |
| [docs/USAGE.md](docs/USAGE.md) | 配置项、CLI 用法、工具清单、服务商配置 |
| [docs/OPTIMIZATION_PLAN.md](docs/OPTIMIZATION_PLAN.md) | 优化计划：逐项任务、改法与验收口径 |
