# 开发进度与实现差异说明

> 记录 `docs/DEVELOPMENT_PLAN.md` 执行过程中**实际实现**与**原计划**的差异，
> 以及对应的取舍理由。
>
> 里程碑全部完成后又做了一轮复核，修复了“代码已写却未接线”的遗留问题，
> 逐项记录见 [REMEDIATION_PLAN.md](REMEDIATION_PLAN.md) 与本文第 5 节。

## 1. 里程碑完成情况

| 阶段 | 状态 | 说明 |
|---|---|---|
| M0 脚手架 | ✅ | 额外加入 `nuget.config`（规避全局多包源导致的 NU1507）、`tests/Directory.Build.props`（测试项目豁免 XML 文档强制） |
| M1 Abstractions | ✅ | 21 个领域模型 + 15 个端口接口 + 8 个异常类型 |
| M2 OpenAI 适配器 | ✅ | DTO、映射、HTTP、错误码映射 |
| M3 OpenAI 流式 | ✅ | SSE 解析器 + tool_call 分片聚合 |
| M4 Core 引擎 | ✅ | 循环、终止策略、工具执行器、重试策略、提示词 |
| M5 双模式推理策略 | ✅ | NativeToolCall / Textual + 三个文本解析器 |
| M6 工具层 | ✅ | 注册表、Schema 生成、6 个内置工具、符号链接防护 |
| M7 会话记忆与可观测 | ✅ | `InMemorySessionStore`（原子更新）、4 种 TraceSink；接线问题已修复（见第 5 节 A1/A2） |
| M8 CLI 与配置 | ✅ | REPL + 单次模式、DI 装配、ConsoleRenderer；接线问题已修复（见第 5 节） |
| M9 MCP | ✅ | 原为 JSON-RPC 2.0 自实现，现已改为官方 MCP C# SDK 适配层（见第 9 节） |
| M10 测试 | ✅ | 733 个单元测试 + 8 个集成测试；覆盖率全部达标并有门禁脚本 |
| M11 文档 | ✅ | README / ARCHITECTURE / USAGE / AGENTS.md / 验收清单 |
| M15 第三轮评审整改 | ✅ | 轨迹文件贯通摘要与费用、锁预算溢出钳制、装配入口参数归组、迁移指引；见 [REVIEW_ROUND3.md](REVIEW_ROUND3.md) |
| M14 第二轮评审整改 | ✅ | 摘要字段与「观测」术语分离、审批策略独立配置、跨进程锁预算可配置、跨进程用例不再空跑、USAGE/README 与实现对齐；见 [REVIEW_ROUND2.md](REVIEW_ROUND2.md) |
| M13 评审整改 | ✅ | 修复嵌入模型配置串味、跨进程锁竞态、上下文裁剪缺陷；补齐轨迹与审批语义；结构整理见 [REMEDIATION_PLAN_REVIEW.md](REMEDIATION_PLAN_REVIEW.md) |
| M12 能力收敛（必须项） | ✅ | 会话文件持久化、上下文裁剪与滚动摘要、结构化输出、生命周期钩子、危险操作人工确认、会话级工具授权、成本估算、嵌入模型端口；详见 [CURRENT_MUST_HAVE_SCOPE.md](CURRENT_MUST_HAVE_SCOPE.md) |
| M16 智能体灵魂 | ✅ | 人设（一段自由文本，名字写在正文里）前置注入系统提示词，支持 `SOUL.md` 系统级文件；详见第 12 节 |

## 2. 与原计划的主要差异

| # | 原计划 | 实际实现 | 理由 |
|---|---|---|---|
| 1 | `AgentResult` / `AgentSession` / `AgentStep` 放在 Core | 移到 `Abstractions` | `IAgent` 与 `ISessionStore` 位于 Abstractions，返回类型必须同层，否则契约层反向依赖实现层 |
| 2 | `ConsoleTraceSink` 放在 Core | 移到 `Cli` | AGENTS.md 规定"只有 Cli 项目允许直接写控制台"；库层写控制台会破坏该约束 |
| 3 | `ISessionStore` 只有读/写/删 | 增加 `UpdateAsync(sessionId, updater)` | "读取—修改—保存"三步写法在并发续接同一会话时会丢消息；原子更新是会话记忆的必备契约 |
| 4 | HTTP 层内置重试 | 重试放在 Core 的 `IRetryPolicy` | OpenAI 项目不能依赖 Core；重试属于编排职责而非传输职责。Core 按状态码（429/5xx）判定可重试 |
| 5 | `AgentOptions.MaxRetries` 归 OpenAI 段 | 归 `Agent` 段 `MaxModelRetries` | 同上，重试是 Agent 策略 |
| 6 | 流式仅在 Native 模式 | Textual 模式同样流式 | 文本增量实时透出，但**协议解析始终基于完整文本**，保证解析正确性 |
| 7 | 计划含 `dotnet format` 校验 | 已纳入并作为提交前自检项 | 由 `EnforceCodeStyleInBuild` 提升为编译期约束 |
| 8 | FluentAssertions 8.x | 使用 7.2.2 | v8 起商业授权，v7 为 Apache 2.0，适合演示项目 |

## 3. 过程中修复的真实缺陷

| 缺陷 | 根因 | 影响 |
|---|---|---|
| 沙箱路径误判越界 | 符号链接检测未考虑系统目录本身是链接（macOS `/tmp → /private/tmp`） | 合法路径被拒绝 |
| Schema 属性名与实际字段名不一致 | Schema 用 PascalCase，反序列化用 camelCase | 模型按 Schema 传参时字段名对不上 |
| Schema 中文描述被转义成 `\uXXXX` | `Utf8JsonWriter` 默认编码器 | 模型读不懂描述，且浪费 token |
| Schema 中标量属性带空 `properties` | 类型判定未区分标量与复合对象 | 产生噪音字段 |
| `bool` 参数被标记为必填 | 必填判定只区分值类型与引用类型 | 模型被迫传无意义参数 |
| 纯文本 `Action Input` 转义中文 | `JsonSerializer` 默认转义非 ASCII | 参数内容变成 `\uXXXX`，模型无法理解 |

## 4. 已知限制

| 限制 | 说明 |
|---|---|
| 文本模式无法并行执行工具 | 经典 ReAct 协议本身一次一个 Action |
| 会话记忆默认仅内存 | 已新增 `FileSystemSessionStore`，把 `Session:Storage` 改为 `FileSystem` 即可跨进程续接（默认仍为内存） |
| HTTP 工具默认只允许 GET/HEAD | 防止对第三方产生不可逆副作用；写入类方法需显式配置 `Tools:AllowedMethods` 放开 |
| Shell 工具不支持管道与重定向 | 刻意绕过 shell 解析以降低注入风险 |
| 集成测试需真实密钥 | 无密钥时 early-return 跳过，不会失败 |
| 滚动摘要会额外消耗一次模型调用 | 摘要默认关闭；开启后可用 `AgentResult.EstimatedCost` 观察成本变化 |
| 钩子只允许改写最终答案 | 带工具调用的 assistant 消息与工具结果消息不可改写：改写它们会破坏工具调用与结果的配对 |
| 灵魂只支持系统级 | 不支持按会话切换人设；会话内改了配置也不换人设（会话系统消息优先沿用） |

## 5. 遗留问题修复记录

> 完整的逐项方案见 [REMEDIATION_PLAN.md](REMEDIATION_PLAN.md)。本节只记录结论。

### 5.1 “代码已写却未接线”的功能失效

| # | 问题 | 根因 | 修复 |
|---|---|---|---|
| A1 | **会话记忆完全失效**：`--session`、`/session` 与 `EnableSessionMemory` 全部无效 | `ISessionStore` 从未在 DI 注册，`GetService` 恒返回 null | Core 以 `TryAdd` 注册 `InMemorySessionStore`，新增 `Session` 配置段 |
| A2 | **JSONL 轨迹无法落盘** | `JsonlTraceSink` 从未被实例化，`Tracing:JsonlPath` 配置项不存在 | 新增 `CompositeTraceSink` 与 `TracingOptions`，CLI 按配置组装输出目标 |
| A3 | **HTTP 工具的 `Body` 参数从未生效** | 方法白名单硬编码为 GET/HEAD，写入类请求一律被拒 | 新增 `Tools:AllowedMethods` 白名单，允许的方法下真正发送请求体与请求头 |
| A4 | **任务超时与用户中断无法区分** | 超时同样抛 `OperationCanceledException` | 新增 `AgentTimeoutException`，超时与 Ctrl+C 分别提示 |

### 5.2 复核中发现的真实缺陷

| # | 缺陷 | 影响 | 修复 |
|---|---|---|---|
| 1 | `McpClient.InitializeAsync` 在启动读取循环**之前**等待响应 | MCP 握手必然死锁，功能完全不可用 | 读取循环提前到请求之前启动 |
| 2 | `HttpMcpTransport` 把 `Accept` 当作**内容**头添加 | HTTP 传输每次发送都抛异常，MCP 的 http 模式不可用 | 改用 `HttpRequestMessage` 的请求头 |
| 3 | `McpToolRegistry` 不释放客户端 | stdio 子进程与 HTTP 连接在进程退出后残留 | 注册表实现 `IAsyncDisposable`，CLI 用 `await using` 持有 |
| 4 | 集成用例的期望值 `(123+456)*7 = 4977` 算错 | 用例永远无法通过 | 修正为 `4053` |

### 5.3 工程基线

| 项 | 修复前 | 修复后 |
|---|---|---|
| 单元测试数量 | 107 | 215 |
| 集成测试数量 | 3（全部空跑） | 8（已对真实模型验证） |
| Core 覆盖率 | 78.49% | 88.66% |
| OpenAI 覆盖率 | 74.65% | 86.74% |
| Tools 覆盖率 | 55.45% | 82.89% |
| Mcp 覆盖率 | 0% | 78.16% |
| 覆盖率门禁 | 无 | `scripts/check-coverage.sh` |
| 密钥扫描 | 无 | `scripts/check-secrets.sh` |

## 6. 技能支持

> 设计与实施计划见 [SKILL_DESIGN.md](SKILL_DESIGN.md) 与
> [SKILL_IMPLEMENTATION_PLAN.md](SKILL_IMPLEMENTATION_PLAN.md)。

Agent 支持装载外部技能包（skill）：一个技能是一个含 `SKILL.md` 的目录，
`SKILL.md` 用 YAML frontmatter 声明 `name` 与 `description`，正文是 Markdown 说明书。

| 项 | 实现 |
|---|---|
| 注入方式 | 渐进式披露：提示词只注入名称与用途说明，正文由模型调用 `load_skill` 按需加载 |
| 装载时机 | 启动时扫描一次并缓存，进程内固定 |
| 分层 | 契约在 `Abstractions`，目录扫描与工具在 `Tools`，提示词装饰器在 `Core`，装配在 `Cli` |
| 默认状态 | **关闭**（`Skills:Enabled=false`），关闭时提示词与工具集合与引入前完全一致；本仓库自带的 `appsettings.json` 例外，它把该开关置为 `true` 并只扫描随应用分发的示例技能（见 [USAGE.md](USAGE.md) 第 4 节） |
| 第三方依赖 | 新增 `YamlDotNet` 18.1.0（MIT、零传递依赖）用于解析 frontmatter |

### 6.1 与原计划的差异

| # | 差异 | 理由 |
|---|---|---|
| 1 | 提示词注入采用装饰器，未扩展 `IPromptBuilder` 接口 | 保持现有实现与测试零破坏，回归风险最低 |
| 2 | 附带资源（`scripts/`、`references/`）默认关闭但机制已实现 | 用户确认保留设计与预留逻辑；默认关闭保证当期无新增风险 |
| 3 | 技能工具放在独立注册表，与内置工具并列组合 | 模型看到的是扁平工具命名空间，独立注册表便于组合与降级 |
| 4 | 技能正文作为工具观测回喂 | 直接复用既有 ReAct 机制，核心循环零改动 |

### 6.2 已知限制

| 限制 | 说明 |
|---|---|
| 技能只是说明，无独立执行入口 | 模型读到说明后仍需借助其它工具完成实际操作 |
| 扫描结果进程内固定 | 启动后新增的技能需重启进程生效 |
| 资源不自动执行 | 资源文件只被读取，不会被执行 |
| 正文只在当前任务内有效 | 技能正文作为临时观测，不写入会话历史；跨轮次需要重新调用 `load_skill` |
| 环境变量绑定列表需索引语法 | `Skills__Directories__0=路径`；直接写 JSON 数组不生效 |

### 6.3 验证结果

真实模型（MiniMax-M3.1-Flash）端到端验证：系统提示词出现技能清单 →
模型调用 `load_skill(name="demo-skill")` → 轨迹记录该行动且观测为技能正文 →
模型按正文逐条核对并给出结论。共 3 轮迭代、8689 token。

## 7. 全面复核记录（2026-12）

> 对全项目做了一轮"损坏 / 不一致 / 低效 / 不再需要"的复核，逐项处理结果如下。

### 7.1 已修复（有充分证据）

| # | 问题 | 根因 | 处理 |
|---|---|---|---|
| 1 | **会话存储锁字典无界增长**（内存泄漏） | `InMemorySessionStore` 为每个会话标识保存一个锁对象，只增不减 | 改为固定 64 条锁条带，同一会话仍互斥，锁内存恒定 |
| 2 | **轨迹渲染器跨任务状态残留** | `ConsoleRenderer` 是进程单例，流式缓冲区只在输出最终答案时清理；任务异常结束时状态残留 | 新增 `Reset()`，每次任务开始前调用；Cli 首次被单测覆盖 |
| 3 | **JSONL 轨迹高频写放大** | `StreamWriter` 开启 `AutoFlush`，每个内容增量一次写系统调用 | 内容增量走缓冲，步骤记录与释放时显式刷新 |
| 4 | **MCP 配置重复绑定** | CLI 把配置绑定了两次，且容器内的 `IOptions<McpOptions>` 无人消费 | 只绑定一次并复用到工具发现与依赖注入 |
| 5 | **会话列举与删除无宿主入口** | `ISessionStore.ListSessionIdsAsync` / `RemoveAsync` 只有测试在调用 | 交互模式新增 `/sessions` 与 `/session delete <标识>` |
| 6 | **流式 DTO 文件名与内容不符** | `StreamChunkDto.cs` 内并无该类型 | 重命名为 `DeltaDto.cs` |
| 7 | **测试输出目录混入含密钥的本地配置** | 引用 Cli 项目时，其配置文件随引用流入测试输出 | Cli 改用自定义 MSBuild 目标复制配置，只影响自身输出与发布目录 |

### 7.2 已同步的文档偏差

| 文档 | 修正内容 |
|---|---|
| `DEVELOPMENT_PLAN.md` §2 | 目录树从"目标态"改为当前真实结构（原文有 26 条路径不存在） |
| `DEVELOPMENT_PLAN.md` §3 | 补 `IToolRegistry.Contains`、`ISessionStore` 的原子更新与列举/删除、`ISkillProvider` |
| `ARCHITECTURE.md` | 单元测试数量由 107 改为 280+；补 `ISkillProvider` 端口、技能渐进式披露流程、技能相关安全边界与扩展点 |
| `AGENTS.md` | 依赖表补 `YamlDotNet` 说明；扩展点索引补技能来源；参考文档补 4 份新文档 |
| `README.md` | 项目结构补 `samples/` 与 `scripts/` |
| `USAGE.md` | 交互模式指令补 `/sessions` 与 `/session delete` |

### 7.3 已评估但决定不改

| 项 | 原因 |
|---|---|
| `ISessionStore` / `IModelProvider` / `AgentSession.Metadata` 在应用路径上未被使用 | 属公开契约与扩展点（计划 §3 明确要求），删除会破坏扩展能力；仅在文档标注 |
| `Directory.Packages.props` 中 `Microsoft.Extensions.Logging` 无直接引用 | 中央包管理开启传递版本钉定，该条目用于固定传递依赖版本，删除会让版本浮动 |
| 会话内的系统提示词是首次运行时的快照 | 续接时保持历史一致性比"提示词永远最新"更重要；改写会让历史语义变得不可预测 |
| 集成测试仍需真实密钥 | 已知限制，缺少环境变量时自动跳过而非失败 |

## 8. 轨迹全链路升级（2026-12）

> 调研与方案见 [TRAJECTORY_RESEARCH.md](TRAJECTORY_RESEARCH.md)，
> 任务分解见 [TRAJECTORY_IMPLEMENTATION_PLAN.md](TRAJECTORY_IMPLEMENTATION_PLAN.md)。

### 8.1 背景

升级前的轨迹只有"四行文本 + 无结构 JSONL"：没有时间戳、没有耗时、没有 token 计量、
没有失败身份，`AgentStep.Elapsed` 定义了却从未赋值。重试事实完全不可见，
"一次很慢的调用"与"重试了三次"在轨迹里长得一模一样。

调研对象是 [`deepseek-ai/deepseek-harness`](https://github.com/deepseek-ai/deepseek-harness)
的轨迹实现：**append-only 事件日志 + 纯投影视图**，事件信封为 `{type, seq, time, data}`，
工具调用与结果靠 `callId` 配对，错误拆成结构化身份与面向用户的说明，
流式响应带时间戳以支撑 TTFT 与解码时长的区分。

### 8.2 落地内容

| 维度 | 实现 |
|---|---|
| 领域模型 | `AgentStep` 增补时间戳、耗时、首字延迟、token 用量、调用标识、错误身份、截断标记、终止原因；`ToolResult` 增补耗时与错误身份；`TokenUsage` 增补缓存与推理 token 桶 |
| 事件通道 | 新增 `TraceEvent` 与 `TraceEventType`；`ITraceSink.OnEvent` 以默认接口方法扩展，旧的自定义输出目标零改动 |
| 事件类型 | `turn.start`/`turn.end`、`model.call`/`model.retry`、`tool.call`/`tool.result`、`content.delta`、`error` |
| 落盘 | JSONL 统一为带 `schemaVersion`/`seq`/`timestamp`/`type` 的事件流；写入前脱敏疑似密钥并按上限截断 |
| 投影 | `TrajectoryProjection` 把事件投影为 `TrajectorySegment`（纯函数，工具调用与结果按 `callId` 配对） |
| 呈现 | 控制台实时输出耗时、失败原因、token 汇总与重试提示；任务结束输出时间轴（`░` 等待首字 / `█` 解码 / `▒` 失败 / `◆` 重试） |
| 配置 | `Tracing` 段新增 `ShowTimeline`、`IncludeContentDeltas`、`MaxEventChars`、`RedactSecrets` |

### 8.3 与原设计的差异

| # | 差异 | 理由 |
|---|---|---|
| 1 | 未采用 DSH 的完整事件溯源（消息历史由事件派生） | 本项目的会话记忆独立于轨迹；把会话历史改成派生视图属于架构级改动，超出本次升级范围 |
| 2 | JSONL 同时保留步骤行与事件行 | 步骤行是既有消费者的稳定视图，事件行是新增的链路视图；两者 `type` 不同，可分别过滤 |
| 3 | 事件序号由写入器分配，而非由 Agent 分配 | 写入器是流的所有者，序号在文件内连续才有分析价值 |
| 4 | 内容增量默认不落盘 | DSH 同样把流式内容与结构化事件分开；分片落盘会放大文件体积与写系统调用次数 |
| 5 | 重试事件不携带迭代序号 | `IRetryPolicy` 是公开契约，扩展其签名会破坏既有实现；事件按时间排序仍可还原顺序 |

### 8.4 已知限制

| 限制 | 说明 |
|---|---|
| 时间轴为静态快照 | 任务结束后一次性渲染，不支持交互式缩放与区间选择 |
| 时间轴仅覆盖模型调用、工具与重试 | 不含提示词构建、会话存储等开销 |
| 非流式调用没有首字延迟 | 整体耗时包含生成，无法拆分；按"不虚构"原则留空 |
| JSONL 无压缩与轮转 | 长会话的轨迹文件会持续增长 |

### 8.5 验证结果

单元测试由 306 增至 346，覆盖新增的领域字段、错误分类、首字延迟、事件通道、
脱敏与截断、投影配对与时间轴渲染。集成测试 8 项维持不变（缺少密钥时自动跳过）。

端到端验证（以本地桩服务模拟 OpenAI 协议，验证控制台与 JSONL 两条输出链路）：

- 控制台依次输出轮次分隔、行动、错误观测（带 `tool_failed` 身份与耗时）、结论与 token 汇总；
- 时间轴按真实时间绘制出两段模型调用与一段失败工具，模型段区分等待首字（`░`）与解码（`█`），
  图例给出每段的起止时刻、耗时与首字延迟；
- JSONL 落盘 9 行事件，`seq` 连续、`type` 区分事件类别，工具调用与结果通过 `toolCallId` 配对。

## 9. MCP 接入官方 SDK（2026-12）

> 调研与实施计划见 [MCP_SDK_REFACTOR_PLAN.md](MCP_SDK_REFACTOR_PLAN.md)。

### 9.1 背景

MCP 此前是自实现的 JSON-RPC 2.0：自己维护请求 id 匹配、读取循环、初始化握手与两种传输。
代价是协议细节全部由本仓库承担，且已产生"HTTP 传输只取首个 SSE 事件"等已知限制——
既不支持 Streamable HTTP 的会话管理，也不支持服务端的版本协商与自动分页。

### 9.2 变更内容

| 维度 | 变更前 | 变更后 |
|---|---|---|
| 协议实现 | 自实现 JSON-RPC 2.0（`McpClient` + `McpProtocol` + 两个传输类，1384 行） | 官方 `ModelContextProtocol.Core` 2.4.0（Apache-2.0） |
| 本项目保留 | 协议细节全部自研 | 适配层：`McpTransportFactory`、`McpClient`、`McpContentExtractor`、`McpToolRegistry` |
| 握手 | 固定协议版本 `2024-11-05`，不协商 | SDK 自动协商（`server/discover` 优先，失败回退 `initialize`） |
| HTTP 传输 | 只取首个 SSE 事件，无会话管理 | Streamable HTTP + SSE 自动回退 + 会话恢复 + 断线重连 + 附加头 + OAuth |
| 工具列举 | 只取第一页 | SDK 自动翻页 |
| 工具结果 | 只拼接文本块，其余原样返回 JSON | 文本块拼接；结构化内容转 JSON；图片/音频/嵌入资源转占位说明 |
| 参数传递 | 原始 JSON 透传 | 仍为原文语义：值以 `JsonElement` 承载，避免数值精度丢失 |
| 错误语义 | 自定义 `McpException` | SDK 异常统一映射为 `McpException`；服务端 `isError` 结果转为异常（→ 错误观测） |
| 依赖 | 零第三方包 | 官方 SDK（Core 包，只取客户端能力） |

### 9.3 与原设计的差异

| # | 差异 | 理由 |
|---|---|---|
| 1 | 删除 `IMcpTransport` 抽象 | SDK 已提供 `IClientTransport`；保留两套抽象只会造成行为分叉 |
| 2 | `McpClient` 构造参数由 `IMcpTransport` 改为 `McpServerOptions` | `IMcpTransport` 已删除；对外仍保留 `InitializeAsync` / `ListToolsAsync` / `CallToolAsync` / `ServerName` |
| 3 | 只引入 `ModelContextProtocol.Core`，不引入主包 | 主包带入宿主与 DI 扩展，本项目只做客户端 |
| 4 | 规范条款同步修订 | `AGENTS.md` 原禁止任何 MCP SDK；改为"只允许官方 SDK"，并在规范变更记录中留痕 |
| 5 | 不保留回退开关 | 用户明确要求彻底删除自实现，避免长期存在两条协议路径 |

### 9.4 已知限制

| 限制 | 说明 |
|---|---|
| Sampling 相关内容块不再展开 | 协议 2026-07-28 已废弃该特性，SDK 将其标记为过时并禁止引用，统一落入占位说明 |
| OAuth 回调需宿主提供 | SDK 只负责发起授权与换取令牌，回调地址必须由宿主监听并转交 |
| 不支持 MCP 服务端功能 | 本项目只做客户端 |

### 9.5 验证结果

- 单元测试总数由 346 变为 356：删除自实现传输的 12 个用例，新增传输映射、内容提取与 SDK 客户端的 22 个用例。
- MCP 项目覆盖率 77.12%（阈值 60%）。
- 集成测试 `McpLiveTests` 改用 SDK 传输，缺少 `MCP_TEST_COMMAND` 时自动跳过。

### 9.6 评审整改

本次改动经双轴评审（规范 / 规格），共整改 15 项，逐项记录见
[MCP_SDK_REFACTOR_PLAN.md](MCP_SDK_REFACTOR_PLAN.md) 的「评审整改记录」。要点：

| 类别 | 整改内容 |
|---|---|
| 文档一致性 | 修复 `ARCHITECTURE.md` 被截断的端口表；`REVIEW.md` 与 `REVIEW_CHECKLIST.md` 的 MCP SDK 条款与新规范对齐 |
| 规范合规 | XML Doc 去掉 `<b>` 标签；一个文件一个顶级类型；传输方式改用枚举；消除重复的空字典构造 |
| 扩展点 | 公开 `IMcpClientFactory`（不外泄 SDK 类型），让客户端创建过程可插拔 |
| 正确性 | URL 协议校验统一转 `McpException`（避免裸异常中断主流程）；SDK 初始化超时归一为 `McpException`；释放信号量不再与并发初始化竞态 |
| 规格补齐 | 暴露会话恢复入口（`SessionId`）；`TimeoutSeconds` 语义与文档对齐；OAuth 密钥支持从环境变量读取 |
| 测试 | 补齐传输模式/附加头/OAuth/会话标识/协议校验的断言，以及注册表释放路径的覆盖 |

## 10. 技能目录未被扫描（2026-12）

### 10.1 现象与根因

按默认配置 `Skills:Directories = ["./samples/skills"]` 注册技能目录后，技能没有被提取，
控制台只有一行告警：`技能目录 './samples/skills' 不存在，已跳过。`

根因是**两个路径基准不一致**：

- 配置文件由宿主从 `AppContext.BaseDirectory`（输出目录）读取；
- 而 `Skills:Directories` 里的相对路径按**进程当前工作目录**解析。

于是同一份配置只有在"当前工作目录 == 仓库根"时才生效：从 `src/ReActAgent.Cli`、
从 `bin/Debug/net10.0` 或任何其它目录启动，相对路径都指向不存在的目录，
技能被静默跳过（只有一行 warn 日志，容易被忽略）。

### 10.2 修复

| 项 | 处理 |
|---|---|
| 目录解析 | 新增 `SkillDirectoryResolver`：绝对路径直接用；`~` 展开为家目录；其它相对路径从当前工作目录**逐级向上**查找，第一个存在的目录胜出，最后再试应用目录 |
| 告警可诊断 | 目录不存在时，日志列出**尝试过的全部绝对路径**，并新增一条 info 日志说明目录最终解析到哪里 |
| 覆盖提示 | `USAGE.md` 写明解析规则，并提示 Debug 下 `appsettings.Development.json` 会覆盖 `appsettings.json` 的同名配置段 |
| 测试 | 新增 `SkillDirectoryResolverTests`（绝对/相对/逐级向上/当前目录优先/`~` 展开/候选顺序）与既有技能用例，70 项技能相关测试全绿 |

### 10.3 验证

从仓库根启动，技能目录解析到 `samples/skills`；从其它目录启动时给出可定位的告警
（列出尝试过的绝对路径）。真实模型端到端跑通：
模型看到技能清单 → 调用 `load_skill(name="demo-skill")` → 读到正文 → 给出概括。

> 相对路径按"从当前目录逐级向上"的规则查找，因此在仓库的任意子目录下都能命中；
> 完全脱离仓库时则需要写绝对路径。

## 11. 全量复核与整改（2026-12）

> 对全仓库做了一轮“损坏 / 不一致 / 低效 / 不再需要”的复核，
> 逐项处理并为每处行为变更补了回归测试。

### 11.1 已修复的缺陷

| # | 问题 | 根因 | 修复 |
|---|---|---|---|
| B1 | HTTP 工具可用重定向绕过域名白名单 | 共享客户端开启自动重定向，白名单只校验首个 URL | 关闭自动重定向，手动跟随并对**每一跳**重新校验域名、协议与方法白名单 |
| B2 | HTTP 响应体先全量读进内存才截断 | 使用 `ResponseContentRead` 缓冲整个响应 | 改 `ResponseHeadersRead`，流式读到上限 + 1 个字符即停 |
| B3 | 同一会话并发续接会丢消息 | 会话提交用本地全量消息覆盖会话 | 只把本次新增的消息追加进去，系统提示词固定在首位 |
| B4 | 原生模式把空回复当成最终答案 | `NativeToolCallStrategy` 无内容时产出 `Final("")` | 新增 `ReasoningStep.Unknown` 工厂；无内容且无工具调用时产出 `Unknown` |
| B5 | 文本模式流式调用丢失整轮 token 用量 | 只含 usage 的尾包没有文本，被空内容判断跳过 | 先取 usage 再跳过空内容分片 |
| B6 | 原生模式用量取值与注释、与文本模式都不一致 | `usage ??= chunk.Usage` 保留的是第一份 | 改为持续覆盖，与文本模式一致 |
| B7 | MCP 握手超时配置在生产路径上失效 | 工厂路径未传 `initializationTimeout`，退回 SDK 默认 60 秒 | 工厂显式传入 `TimeoutSeconds` |
| B8 | 文本模式系统提示词里工具清单写两遍 | 模式分支与公共块各写一次 | 公共块跳过文本模式 |
| B9 | 两个终止策略永不生效 | `HasFinalAnswer` 从未置真；`MaxIterations` 判定被显式忽略 | 接入最终答案判定；`MaxIterations` 判定改为结束循环并抛异常 |
| B10 | 源码含损坏的 UTF-8 字符 | 注释中混入 3 个 U+FFFD | 修正为「同一段内容」 |

### 11.2 一致性与冗余清理

| 项 | 处理 |
|---|---|
| `ToolAttribute.Name` / `Description` | 从未被任何代码读取，且与 `ITool` 的同名成员构成重复数据源：删除两个属性，特性改为纯标记 |
| `AgentStep.ToolCalls` | 从未被赋值：行动阶段写入本次工具调用 |
| `TerminationContext.Iteration` 口径 | 文档写「从 0 开始」，实际是「已完成的轮数，从 1 开始」：修正文档 |
| `TraceEventType.ContentDelta` | 没有产出方：标注为预留类型 |
| 终止原因字符串 | 枚举名直接写进轨迹会与其它字段的 snake_case 风格不一致：新增 `TerminationReasonExtensions.ToWireName()` |
| CLI 重复绑定 | `AddMcp` 注册无人消费、`TracingOptions` 手工与 DI 各绑一份：删除前者，后者改为从容器取单一来源 |
| 组合注册表缓存 | `CompositeToolRegistry.Definitions` 不缓存是刻意的（子注册表各自可变）：补文档说明 |
| 过期文档 | `DEVELOPMENT_PLAN-STATUS.md` 的 M9 行与「只取首个 SSE 事件」限制已随 SDK 重构失效：更正 |

### 11.3 效率与健壮性

| 项 | 处理 |
|---|---|
| 会话淘汰 | 每次写入都对全部会话排序：常态（写一个淘汰一个）改为单趟扫描找最旧会话 |
| Shell 输出读取 | 读取任务挂在超时令牌上，超时后不留悬空任务 |

### 11.4 入库配置的默认取向

| 项 | 处理 |
|---|---|
| `Mcp:Enabled` | 由 `true` 改为 `false`，并移除预置的第三方服务器地址：接入外部 MCP 等于把对方的工具引入模型可调用范围，应由使用者显式确认 |
| `Skills:Directories` | 移除 `~/.agents/skills`：本机未审阅的第三方技能正文不应默认进入模型上下文；仓库内示例技能保留 |
| `USAGE.md` | 说明「默认」列是代码缺省值，并列出仓库 `appsettings.json` 覆盖了哪几项 |

### 11.5 验证

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 364 增至 387，新增 23 项回归用例（重定向逐跳校验、空回复产出 `Unknown`、
  并发续接不丢消息、行动步骤记录工具调用、会话淘汰顺序、文本模式用量尾包等）。
- 覆盖率：Core 89.87%、OpenAI 86.99%、Tools 85.17%、Mcp 80.55%，全部达标。
- 每处行为变更都验证过「回退修复后对应回归测试如期失败」。

## 12. 智能体灵魂（2026-12）

> 设计与实施计划见 [AGENT_SOUL_DESIGN.md](AGENT_SOUL_DESIGN.md) 与
> [AGENT_SOUL_IMPLEMENTATION_PLAN.md](AGENT_SOUL_IMPLEMENTATION_PLAN.md)。

Agent 支持注入稳定人设：决定"以什么姿态回答"，
与"怎么做事"（ReAct 流程、工具、技能）正交。

### 12.1 落地内容

| 项 | 实现 |
|---|---|
| 形态 | **一段自由文本**（名字也写在正文里），不设"身份/性格/语气/准则"等固定字段，也没有独立的"名字"配置项 |
| 注入方式 | **Agent 层前置注入**：系统提示词 = 人设段 + 空行 + 基础提示词；身份先于规则 |
| 契约 | `Abstractions` 新增 `AgentSoul`（不可变值对象）与 `ISoulProvider`（端口） |
| 实现 | `Core/Soul`（配置、路径解析、文件读取、装配与截断） |
| 人设文件 | `SOUL.md`，**内容整体作为正文逐字使用，不做解析**；**系统级**单一文件 |
| 默认状态 | **启用**（内置人设，名字「小艺」，严谨措辞）；`Soul:Enabled=false` 可一键回退 |
| 来源优先级 | 人设文件 > 内置人设；文件缺失/超限时告警并回落，不阻断启动 |
| 示例与内置的一致性 | 示例人设文件与内置人设是同一段文字的两处定义，由 `SoulSampleConsistencyTests` 钉住，漂移即失败 |
| 长度上限 | 正文按 2000 字符截断并标注 |

### 12.2 与原设计的差异

| # | 差异 | 理由 |
|---|---|---|
| 1 | 原计划做 `SoulAwarePromptBuilder` 装饰器，改为 **Agent 层注入** | 人设必须**前置**（身份先于规则），装饰器只能在尾部追加；且装饰器方案下自定义 `Agent:SystemPrompt` 会让人设失效（静默失败） |
| 2 | 原计划把人设拆成"身份/性格/语气/准则"四个字段，改为**一段自由文本** | 固定字段既冗余（每次都要填满四五个格子）又限制表达力（写不成散文或清单）；一段文本能覆盖同样的意思，还省掉了整套解析/渲染/裁剪机制 |
| 3 | 原计划用 `MarkdownSoulParser` 解析人设文件，改为**逐字使用** | 解析即格式约束，与"一段自由文本"冲突；文件写什么就是什么 |
| 4 | 原计划另有"内联描述"这一配置来源，改为**只有文件与内置人设两级** | 需求明确"有文件就用文件，没有就使用内置的"；内联描述是多余的第三来源 |
| 5 | 原计划把名字单列为 `Soul:Name` 配置项，改为**名字写进人设正文** | 名字只是人设的一部分；单独一项会多一处需要同步的地方，改了文件却忘了改配置就会打架。要换名字改文件第一句即可 |
| 6 | 原计划预留会话级人设，改为**只做系统级** | 需求确认；会话级需要 `Current(sessionId)` 的破坏性端口演进，另行安排 |

### 12.3 顺带修复的既有缺陷

| 缺陷 | 影响 | 修复 |
|---|---|---|
| CLI `--mode native` 无法解析 | 帮助信息与 USAGE.md 写明的取值直接抛异常 | 新增 `CommandLineOptions.ParseMode` 显式映射；补单测 |
| 人设文件路径与技能目录解析规则不一致 | 同一份配置里两个相对路径语义不同；随应用分发的示例人设在仓库根启动时找不到，静默回落成内置人设 | 新增 `SoulPathResolver`，与技能目录同规则（逐级向上 + 应用目录回退）；补单测与端到端验证 |
| 人设文件路径的 `~` 展开按前缀截断 | 形如 `~user/x` 的路径被改写成主目录下的 `user/x` | 只展开 `~` 与 `~/`，与技能目录一致；由 `PathResolverConsistencyTests` 钉住 |

> 已知且接受的一处偏差：提交 `增加示例数据`（`6e5ecdc`）的提交信息未按 AGENTS.md §10 的
> Conventional Commits 格式书写。它已被发布并合入 `dev`，改写需要重写共享历史，
> 代价大于收益，因此保留原样；同内容的提交以 `feat(cli): 增加示例数据（人设与技能样例）`
> 的形式存在于该合并的另一侧。

### 12.4 已知限制

| 限制 | 说明 |
|---|---|
| 会话内换人设不生效 | 会话里保存的系统消息优先沿用，改配置后需新建会话 |
| 不支持会话级/多租户人设 | `ISoulProvider.Current()` 无参；扩展属破坏性变更 |
| 人设内容不可信 | 来自配置或外部文件；渲染时按上限截断 |
| 进程内固定 | 改了 `SOUL.md` 需重启进程才会重新装载 |

### 12.5 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试 520 项全绿（新增人设相关用例覆盖路径解析/构建器/来源/注入/装配五层）。
- 端到端：用本地桩服务跑通 CLI，核对真实请求里的系统提示词——默认内置人设、
  `Soul:Enabled=false` 无人设、`Soul:Path` 走文件（换成"你是「小王」"即生效）、
  文本模式同样前置，各条路径均符合预期。

## 13. Agent 基类与端口下沉（2026-12）

### 13.1 落地内容

| 项 | 实现 |
|---|---|
| 端口下沉 | `IPromptBuilder`、`ITraceSink`、`TraceEvent`/`TraceEventType` 由 Core 移入 Abstractions；实现类留在 Core 与 Cli |
| Agent 基类 | `Core/AgentBase.cs`（public abstract，成员 protected）：任务预算与会话读写、消息装配、人设拼接、上下文裁剪、结果组装、轨迹发射、钩子通知、重试包装 |
| ReActAgent | 改为继承 `AgentBase`，只保留范式特有部分（推理循环、终止判定、工具执行、步骤记录） |
| 架构图 | `docs/ARCHITECTURE_DIAGRAM.md`：Mermaid 形式的全景分层图、端口—适配器映射、装配图、主循环时序图、工具门禁流程、MCP 接入、会话与人设、轨迹双通道与扩展点挂载图 |

### 13.2 不变量

- `ReActAgent` 的构造函数与 `RunAsync`/`ResumeAsync` 签名未变；
- 522 个既有用例未改一行断言，全部通过；
- 注释写法同步收敛为"描述职责与约束"，解释性内容归入设计文档（AGENTS.md §5.1 P7）。

### 13.3 第四轮评审整改（2026-12）

评审对象为 `6915601...HEAD`，双轴结论见 [REVIEW_ROUND4.md](REVIEW_ROUND4.md)，
逐项任务见 [REMEDIATION_PLAN_REVIEW4.md](REMEDIATION_PLAN_REVIEW4.md)。

| 项 | 处置 |
|---|---|
| 消息上下文只读化 | `AgentRunContext.Messages` 改为只读暴露，消息追加统一经基类 `AppendMessage`；`ReActAgent` 不再直接改动基类持有的集合 |
| 钩子通知归入基类 | 推理完成、终止前、最终答案三个钩子通知由 `ReActAgent` 迁入 `AgentBase` |
| 契约与文档 | 基类入口补 `CancellationToken ct = default`；`IAgent`/`AgentResult` 术语统一为"最终答案"；`USAGE.md` 扩展示例补 `required Content`；`DEVELOPMENT_PLAN.md` 补 D11/D12 决策；架构图 Core 子图只列实现类 |

---

## 14. 优化计划执行记录（2026-12 第 1 轮）

计划与逐项验收口径见 [OPTIMIZATION_PLAN.md](OPTIMIZATION_PLAN.md)。本节只记录结论。

| 任务 | 处置 |
|---|---|
| T1 `HttpTool` 风险判定对齐 | `GetRisk` 在 `method` 缺失/空白时按 `GET`（只读）处理，与 `ExecuteAsync` 的缺省一致；只有参数非法或 `method` 非字符串时才回落 `Mutating` |
| T2 Shell 工具绕过加固 | 默认黑名单补充 shell 解释器与进程启动器（`sh`/`bash`/`env`/`xargs`/`sudo`/`timeout` 等）；新增 `Tools:ShellAllowedCommands` 允许列表模式（只放行名单内命令）；`USAGE.md` 写明黑名单的能力边界 |
| T3 会话创建路径未持锁 | `FileSystemSessionStore` 与 `InMemorySessionStore` 的 `GetOrCreateAsync` 改为走会话锁并在锁内二次确认，避免覆盖并发写入的消息 |
| T4 列举会话全量读文件 | `SessionFileCodec` 增加基于 `Utf8JsonReader` 的头部增量读取，列举只读文件头部；头部读不到时回落整文件读取 |
| T5 重试事件时长语义 | 不构成缺陷；`TraceEventType.ModelRetry` 的注释补明 `DurationMs` 是退避等待时长 |
| T6 历史评审记录索引 | 见下方第 15 节 |

### 14.1 历史评审记录索引

下列文档是历轮双轴评审的**审计轨迹**，保留原位以便追溯：

| 文档 | 内容 |
|---|---|
| [REVIEW_ROUND2.md](REVIEW_ROUND2.md) | 第二轮评审报告与逐项处置 |
| [REVIEW_ROUND3.md](REVIEW_ROUND3.md) | 第三轮评审报告与逐项处置 |
| [REVIEW_ROUND4.md](REVIEW_ROUND4.md) | 第四轮评审报告与逐项处置 |
| [REMEDIATION_PLAN_REVIEW.md](REMEDIATION_PLAN_REVIEW.md) | 第一轮评审的整改计划与执行记录 |
| [REMEDIATION_PLAN_REVIEW2.md](REMEDIATION_PLAN_REVIEW2.md) | 第二轮评审的整改计划与执行记录 |
| [REMEDIATION_PLAN_REVIEW3.md](REMEDIATION_PLAN_REVIEW3.md) | 第三轮评审的整改计划与执行记录 |
| [REMEDIATION_PLAN_REVIEW4.md](REMEDIATION_PLAN_REVIEW4.md) | 第四轮评审的整改计划与执行记录 |
| [REMEDIATION_PLAN_REVIEW5.md](REMEDIATION_PLAN_REVIEW5.md) | 第五轮（全项目走查）的整改计划与执行记录 |

> **路径快照说明：** 上表与其它历史计划文档（[IMPLEMENTATION_PLAN_CURRENT_SCOPE.md](IMPLEMENTATION_PLAN_CURRENT_SCOPE.md)、
> [REMEDIATION_PLAN.md](REMEDIATION_PLAN.md)、[REMAINING_ITEMS_PLAN.md](REMAINING_ITEMS_PLAN.md)）
> 里引用的**文件路径是当时的快照**。文件随重构迁移后，这些路径可能已经指向不存在的旧位置
> （例如 `Core/Observability/TraceEvent.cs` 现为 `Abstractions/Models/TraceEvent.cs`）。
> 历史文档按原样保留——改写它们会打断审计链；查证当前结构请以代码为准。

评审的执行入口是 [REVIEW_CHECKLIST.md](REVIEW_CHECKLIST.md)（逐条清单）与
[REVIEW.md](../REVIEW.md)（规则与红线）；`bash scripts/ai-review.sh <基准>` 生成评审上下文。

## 15. 下一阶段必须能力 N1–N3（2026-12 第 2 轮）

范围与取舍见 [NEXT_MUST_HAVE_SCOPE.md](NEXT_MUST_HAVE_SCOPE.md)。本节只记录结论。

| 任务 | 处置 |
|---|---|
| N1 行为级回归网 | 新增 `tests/ReActAgent.Tests/Behavior/BehaviorRegressionTests.cs`（原生/文本模式工具序列、并行工具、格式纠正、连续错误终止、裁剪后配对、轨迹事件）；新增 `tests/ReActAgent.Eval` 离线评测骨架（JSONL 数据集 → 跑批 → 打分 → 报告），提供 `selfcheck` 子命令与样例数据集 |
| N2 token 级上下文预算 | Core 新增 `TokenEstimator`（CJK 感知启发式）与 `ContextTrimmer.TrimByTokens`；`AgentOptions.MaxContextTokens` 与字符预算叠加生效，只丢完整回合 |
| N3 护栏与最终答案脱敏 | Abstractions 新增 `IInputGuardrail` / `IOutputGuardrail` / `GuardrailVerdict` / `GuardrailViolationException`；Core 新增 `KeywordInputGuardrail` 与 `LengthLimitOutputGuardrail`；最终答案与收尾步骤统一经 `SecretRedactor` 脱敏，输出护栏在会话提交与轨迹发射之前生效 |
| N5 跨厂商 failover | Core 新增 `FallbackChatModel`（只依赖 `IChatModel` 端口的装饰器）；OpenAI 层新增 `OpenAiOptions.Fallbacks` 与 `OpenAiFallbackOptions`；CLI 按配置装配主备链。只对限流与服务端错误切换，鉴权与参数错误不切换 |
| N6-a 会话持久化提示 | CLI 启动时检测 `Session:Storage` 为内存模式，给出"会话不跨进程保留"的提示，避免用户误以为历史已落盘 |
| N4 提问与挂起恢复 | Abstractions 新增 `AgentSessionState` / `AgentRunState` / `UserInputRequiredException`，`AgentSession` 记录挂起状态与待回答调用，`AgentResult` 记录挂起状态与问题；Tools 新增 `ask_user` 工具（只读风险等级）；`ToolExecutor` 把"需要人工输入"转成 `user_input_required` 身份的结果；`AgentBase` 在恢复时把人工回答作为该调用的工具结果回填；未绑定会话时自动补建会话并回传 `SessionId`；CLI 在单轮与交互模式下都能提问并续跑 |
| N6-b 临时观测 | Abstractions 新增 `ITransientObservationTool`；`LoadSkillTool` 声明技能正文为临时观测：本次任务内可见，写入会话历史时只留占位说明，工具调用与结果的配对不受影响 |
| N6-c 钩子改写答案 | `IAgentHooks` 新增 `OnRewriteFinalAnswerAsync`：可改写最终答案，返回 `null` 表示拒绝交付；带工具调用的消息仍不可改写 |

### 15.1 顺带修复的测试基础设施缺陷

`ScriptedChatModel` 在流式模式下只回放内容增量、**丢弃工具调用**，
使原生模式的行为级用例表现为“工具根本没被调用”。已改为把响应里的工具调用
转成增量分片下发，与真实 SSE 协议的形态一致。

### 15.2 已知限制

| 限制 | 说明 |
|---|---|
| 流式增量不做脱敏 | 内容逐字到达用户，无法回溯替换；只有最终答案与收尾步骤被脱敏 |
| token 估算为启发式 | 不做真实分词（不绑定厂商词表），估算值只用于判断是否接近上限，不用于计费 |
| 预算不裁剪系统提示词 | 与字符预算同一语义：系统提示词与当前回合始终保留，请求实际 token 可能略超预算 |
| 护栏为同步判定 | 判定必须无副作用且同步；需要外部模型做语义审核的护栏暂不支持 |
| 评测骨架不含 LLM-judge | 打分只支持精确匹配、包含匹配与工具序列匹配 |
| failover 不覆盖流式中途失败 | 流式调用只有在尚未产出任何分片时才能切换；已输出的内容无法撤回 |
| 挂起只支持单挂起点 | 同一时刻只允许一次等待人工输入的调用；并行工具里出现多个提问时只挂起第一个 |
| 临时观测不回填历史 | 临时观测在会话历史里只剩占位说明，跨轮次需要重新调用工具获取 |

### 15.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 543 增至 602（新增 token 预算 9、护栏与脱敏 8、行为回归 7、评测骨架 9、故障转移 6、提问与挂起 9、输出策略 7、内置工具装配 2、挂起落盘往返 1）。
- `dotnet run --project tests/ReActAgent.Eval -- selfcheck`：3 条样例用例全部通过。


## 16. 多 Agent 编排（2026-12 第 3 轮）

范围见 [NEXT_MUST_HAVE_SCOPE.md](NEXT_MUST_HAVE_SCOPE.md) 与
[GAP_ANALYSIS_AND_ROADMAP.md](GAP_ANALYSIS_AND_ROADMAP.md) 的 Phase E。

| 任务 | 处置 |
|---|---|
| E1 委派（Agent-as-Tool） | Abstractions 新增 `ISubAgentRegistry` 与 `SubAgentInfo`；Core 新增 `SubAgentRegistry`（延迟创建子代理）与 `SubAgentRegistration`；Tools 新增 `delegate_to_agent` 工具：子代理的最终结论作为观测回喂，主循环零改动 |
| E2 转交 | `ToolResult.HandoffTarget` 承载转交意图；`AgentResult.HandoffTarget` 告知宿主；主循环在观测回填后结束本轮并以 `TerminationReason.Handoff` 收尾；CLI 交互模式据此切换当前代理 |
| E3 图编排 | Core 新增 `Core/Workflows`：`IWorkflow`、`WorkflowStep`、`WorkflowResult` 与三种实现——`SequentialWorkflow`（顺序）、`ConcurrentWorkflow`（并行）、`ConditionalWorkflow`（条件 + 兜底） |

### 16.1 设计取舍

- **委派只允许一层**：子代理的工具集合不含委派与转交工具。两个代理互相委派会让成本无界，
  深度限制比"允许但限制成本"更简单可靠。
- **委派按有副作用处理**：子代理可能调用任何工具，未知副作用一律先问一句；
  宿主可用会话授权跳过。
- **子代理实例延迟创建**：注册项持有工厂而非实例，宿主可以在容器构建完成后再装配子代理。
- **转交意图走结构化字段**：内容文本无法可靠表达"转交给谁"，因此单独用字段传递。

### 16.2 已知限制

| 限制 | 说明 |
|---|---|
| 委派只有一层 | 子代理不能再委派；多层委派需要独立的深度与预算机制 |
| 转交只换代理不换会话 | 转交后仍沿用原会话标识，跨代理共享同一段历史 |
| 工作流节点各自独立会话 | 节点之间靠输出传递信息，不共享会话记忆 |

### 16.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 602 增至 618（新增子代理与委派 9、工作流 7）。

## 17. 规划与反思（2026-12 第 3 轮）

| 任务 | 处置 |
|---|---|
| G1 规划式执行 | Core 新增 `PlanAndExecuteStrategy`（`IReasoningStrategy` 装饰器）：首轮要求模型写出以 `## 计划` 开头的编号计划，之后每轮把计划与已完成步数告知模型。计划写在对话历史里，策略因此**无状态**，同一实例可并发服务多个会话 |
| G2 自我检查 | Core 新增 `ReflectionStrategy`（`IReasoningStrategy` 装饰器）：模型给出最终答案时先做一次自检，模型可在 `## 改进答案` 段给出修正版；自检失败时沿用原答案，不让增强项带崩任务 |

### 17.1 契约与设计取舍

- `ReasoningContext` 新增可选的 `Instruction`：策略装饰器用它把"先计划""继续下一步"
  传达给模型。指令**并入系统提示词**而不是作为用户消息插入历史——
  在 assistant 的工具调用请求与对应工具结果之间插入任何消息都会破坏配对。
- 两个开关默认关闭：`Agent:EnablePlanning` 与 `Agent:EnableReflection`。
  开启规划会多一次输出，开启自检会多一次模型调用。
- 装饰器包在基础策略之外，主循环不感知其存在（AGENTS.md §6.3）。

### 17.2 已知限制

| 限制 | 说明 |
|---|---|
| 计划格式不解析成结构 | 只识别 `## 计划` 标记与编号行计数；模型不按格式输出时退化为普通推理 |
| 步数按工具调用计 | 一步 = 一次工具调用；纯文本推理的步骤不会被计入 |
| 自检固定一次 | 每轮收敛只自检一次，不做多轮辩论 |

### 17.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 618 增至 627（新增规划与自检 9）。

## 18. 服务化宿主（2026-12 第 4 轮）

计划见 [REMAINING_ITEMS_PLAN.md](REMAINING_ITEMS_PLAN.md) 的 H1。

| 内容 | 说明 |
|---|---|
| 新项目 `src/ReActAgent.Hosting` | 只依赖 ASP.NET Core 共享框架（`FrameworkReference`），零第三方 NuGet 包 |
| `POST /chat` | 同步返回最终答案、迭代轮数、token 用量、估算费用与执行状态 |
| `POST /chat/stream` | SSE 推送三类事件：`delta`（内容增量）、`event`（轨迹事件）、`done`（最终结果） |
| `GET /health` | 存活检查 |
| `HostingAgentFactory` | 按请求创建 Agent：流式响应需要按请求隔离的轨迹输出目标，共用单例会让并发请求串台 |
| `SseTraceSink` | 轨迹回调是同步的、HTTP 写出是异步的，因此先入队再由后台任务统一写出 |

### 18.1 已知限制

| 限制 | 说明 |
|---|---|
| 只覆盖对话端点 | 不含鉴权、限流、多租户；生产化需要宿主自行补齐 |
| 无鉴权 | 端点默认匿名开放，接入外部前必须由宿主加一层鉴权 |
| 挂起未闭环 | 接口会透出 `suspended` 状态与问题，但续跑流程由宿主负责 |

### 18.2 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 627 增至 637（新增宿主端点与 SSE 帧 10）。

## 19. 可观测导出（OTLP）（2026-12 第 4 轮）

计划见 [REMAINING_ITEMS_PLAN.md](REMAINING_ITEMS_PLAN.md) 的 H2。

| 内容 | 说明 |
|---|---|
| 新项目 `src/ReActAgent.OpenTelemetry` | 手写 OTLP/HTTP + JSON 的 span 导出，**零第三方依赖** |
| `OtlpEventMapper` | `TraceEvent` → 跨度：以 `TurnStart` 划分轨迹，轮次跨度为父，其余事件挂在它下面 |
| `OtlpTraceSink` | 批量攒批（`BatchSize` / `FlushIntervalMs`）+ 后台发送；失败只记日志 |
| `OtlpTraceOptions` | 端点、请求头、超时、批量大小、服务名；默认关闭 |

### 19.1 设计取舍

- **不引入 OpenTelemetry SDK**：协议只用到 span 导出这一小段，
  手写避免为一处导出拖入整套依赖树；代价是不支持 metrics、logs 与 gRPC 传输。
- **导出失败不影响主流程**：观测数据不值得让任务失败，因此只记日志。
- **标识与时间戳按协议要求**：轨迹标识 16 字节、跨度标识 8 字节的十六进制；
  时间戳用字符串承载纳秒，避免 JSON 数字精度损失。

### 19.2 已知限制

| 限制 | 说明 |
|---|---|
| 只支持 OTLP/HTTP + JSON | 不含 gRPC、metrics、logs |
| 轨迹划分依赖 `TurnStart` | 并发执行时事件会交错，建议按执行隔离输出目标 |
| 崩溃会丢最后一批 | 攒批发送的固有代价，可把 `BatchSize` 调小 |

### 19.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 637 增至 645（新增 OTLP 映射与发送 8）。

## 20. 搜索工具（2026-12 第 4 轮）

计划见 [REMAINING_ITEMS_PLAN.md](REMAINING_ITEMS_PLAN.md) 的 I1。

| 内容 | 说明 |
|---|---|
| `WebSearchTool` | 检索外部资料并返回编号的标题、链接与摘要；默认不注册 |
| `SearchResponseParser` | 容错解析：兼容 `results` / `data` / `items` 等包裹与 `title`/`name`、`content`/`snippet` 等字段名；标题与链接都缺的条目直接跳过 |
| `Tools:Search*` 配置 | 端点、凭据、凭据请求头与前缀、最大条数、超时 |

### 20.1 安全边界

- 端点域名必须命中 `Tools:AllowedHosts` 白名单，否则请求被拒绝；
  白名单为空时工具根本不注册。
- 协议只允许 http 与 https；响应体按 `Tools:MaxHttpResponseChars` 截断。
- 请求超时独立于全局 HTTP 超时，不会挂住 Agent。

### 20.2 已知限制

| 限制 | 说明 |
|---|---|
| 只支持一种请求形态 | 请求固定带 `q` 与 `format=json`；不同厂商的参数名差异需自行适配 |
| 解析只取常用字段 | 结构特殊的返回体可能被解析成空结果 |

### 20.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 645 增至 654（新增搜索工具与解析器 9）。

## 21. 长时任务（2026-12 第 4 轮）

计划见 [REMAINING_ITEMS_PLAN.md](REMAINING_ITEMS_PLAN.md) 的 I3。

| 任务 | 处置 |
|---|---|
| I3 长时任务 | Abstractions 新增 `IJobRegistry`、`JobInfo`、`JobStatus`；Core 新增 `InMemoryJobRegistry`；Tools 新增 `get_job_status` 工具；`run_shell` 增加 `background` 参数 |

### 21.1 长时任务的边界

- 任务号与状态存在进程内登记表，**不跨进程**：重启后任务号失效。
- 登记项有存活期限（默认 6 小时），过期自动清理。
- 后台执行复用 Shell 的允许列表与黑名单：命令校验不会因为进了后台就放松。

### 21.2 已知限制

| 限制 | 说明 |
|---|---|
| 任务不跨进程 | 进程重启后无法查询历史任务 |

### 21.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 654 增至 681。

## 22. 第五轮整改：全项目走查（2026-12 第 5 轮）

> 输入：不以某个 diff 为基准的全项目走查——构建、测试、覆盖率、格式、资产入库、
> 协议、并发、安全、文档一致性九个维度逐项过一遍。
> 计划与逐项记录见 [REMEDIATION_PLAN_REVIEW5.md](REMEDIATION_PLAN_REVIEW5.md)。

本轮的问题多数不是"写错了"，而是**后续演进时没跟上**：
新增配置项没被接线、新增工具没进清单、新增枚举成员没进映射表。

### 22.1 修复清单

| # | 问题 | 处置 |
|---|---|---|
| R1 | 评测数据集被 `.gitignore` 的 `*.jsonl` 误排除，仓库里根本没有它 | 加例外规则，文件纳入版本控制 |
| R2 | `TerminationReason.Handoff` 没有对外标识，被记成 `none` | 补映射 + 两条防退化用例 |
| R3 | Shell 后台执行先等退出再读管道，输出量大时死锁 | 与前台路径对齐，先启动读取任务 |
| R4 | 工具清单缺 3 项、测试数量过期、技能默认状态表述含糊 | 文档更正 |
| R5 | 域名白名单匹配逻辑在两个工具里各写一份 | 抽出 `HostAllowlist`，两处共用 |
| R6 | 搜索工具自动跟随重定向，绕过域名白名单 | 手动跟随 + 逐跳校验，越界主机连请求都收不到 |
| R7 | 子代理不继承主 Agent 的规划 / 反思 / 护栏 / 结构化输出 | `AgentOptions.Clone()` + `GuardrailFactory` 统一装配 |
| R8 | 转交与迭代超限两条终止路径不提交会话 | 补 `CommitSessionAsync` |
| R9 | `Hooks:FailClosed` 配置段从未被绑定 | 抽出 `CliConfiguration` 统一绑定 |
| R10 | 后台任务登记失败时进程泄漏 | 登记失败即终止并释放进程 |
| R11 | 默认黑名单缺 `eval` / `exec`，与优化计划记载不一致 | 补进黑名单 |
| R12 | 用例改动进程级当前目录，与并行用例相互干扰 | 改用显式起点目录，内容根固定到应用目录 |
| R13 | 历史计划文档里的文件路径已随重构迁移 | 不改历史文档，在索引处补"路径快照"说明 |

### 22.2 两条设计取向

1. **"新增字段"必须自动继承。** R7 的根因是手抄配置字段：每加一个字段就漏一个。
   改为 `Clone()` 逐字段复制，并用反射式用例守住——新增参数漏复制时用例即失败。
2. **"新增成员"必须显式登记。** R2 的兜底分支把新枚举成员静默映射成 `none`。
   现在枚举成员逐个列出，并用用例要求每个成员都有独立标识。

### 22.3 遗留项的方案

本轮唯一未落地的遗留项是**子代理的轨迹不落盘**：`TraceEvent` / `AgentStep`
没有"来源代理"字段，子代理事件与主代理事件无法区分，因此子代理暂不接入轨迹输出。

方案已单独成文：[TRACE_SOURCE_PLAN.md](TRACE_SOURCE_PLAN.md)。要点：

| 项 | 方案 |
|---|---|
| 契约变更 | `TraceEvent` / `AgentStep` 各加一个可选的 `AgentName`；JSONL 格式版本不升级（字段只增不改） |
| 归属产生处 | `AgentOptions.AgentName` + `AgentBase` 统一发出口打标，而不是在 sink 里包一层 |
| 配对串台 | 轨迹投影的配对键改为 `(AgentName, ToolCallId)`：主代理与子代理都可能产生 `call_1` |
| 控制台 | 渲染器的流式缓冲与轮次状态改为按代理分桶，否则子代理的最终答案会让主代理的答案重复打印 |
| 已知边界 | 内容增量不参与归属（改 `ITraceSink` 签名的代价高于收益）；归属只有一级（委派不允许嵌套） |

### 22.4 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 689 增至 713（新增白名单助手 7、终止原因防退化 8、护栏工厂 4、
  参数复制 3、搜索重定向 3、会话提交 2、配置绑定 2、管道死锁 1、进程回收 1，
  以及黑名单用例的 2 条参数化扩展）。
- 全量测试连跑 10 次无失败。
- 覆盖率门禁全部达标；密钥扫描无命中。

## 23. 轨迹来源标注（2026-12 第 5 轮）

> 方案：[TRACE_SOURCE_PLAN.md](TRACE_SOURCE_PLAN.md)。本节是实施记录。

第 22 节留下的遗留项——子代理的轨迹不落盘——已实施。子代理的步骤与事件
现在进入与主代理同一条轨迹流，记录上带 `agentName` 标明来源。

### 23.1 改动

| 任务 | 内容 |
|---|---|
| T1 契约扩展 | `TraceEvent` / `AgentStep` 各加可选的 `AgentName`；JSONL 格式版本**不升级**（字段只增不改） |
| T2 身份来源 | `AgentOptions.AgentName`，随 `Clone()` 一起复制 |
| T3 Agent 侧打标 | `AgentBase.EmitStep` 与 `EmitEvent` 走同一个发出口打标；步骤写入失败改为记日志 |
| T4 投影配对 | 配对键改为（`AgentName`，`ToolCallId`）；片段携带 `AgentName` |
| T5 控制台多代理 | 轮次状态按执行体分桶；流式缓冲**不分桶**（增量无执行体标识），改为“只有比对成功才消费”；行首加来源前缀；补上互斥锁 |
| T6 子代理接线 | 子代理接入共享轨迹流，`AgentName` 取子代理注册名；新增 `FilteringTraceSink` 过滤内容增量 |
| T7 落盘与导出 | JSONL 写 `agentName` 字段（空值不写）；OTLP 加 `agent_name` 属性；SSE 自动携带 |

### 23.2 三条不变式

1. **归属在产生处打标**：不在 sink 里包一层。sink 侧打标只要某条装配路径漏包一层，
   归属就静默丢失——这正是本轮 R7（配置漏继承）踩过的坑。
2. **既有输出形态不变**：主代理默认不命名，`agentName` 为空值不写，
   控制台行首前缀为空，既有轨迹文件与控制台输出完全不变。
3. **`ITraceSink` 接口未改**：内容增量不参与归属。增量通道没有执行体标识，
   为它改公开接口签名的代价高于收益；子代理的增量直接不转发。

### 23.3 已知边界

| 边界 | 说明 |
|---|---|
| 内容增量不参与归属 | 增量通道无执行体标识；子代理的流式文本不转发给宿主 |
| 归属只有一级 | 委派不允许嵌套，因此不需要路径表达 |
| 子代理用量独立统计 | 子代理的 token 记在它自己的记录里，不计入主代理的 `AgentResult.Usage` |
| 文本协议解析失败时不去重 | 解析失败不产生行动步骤，流式缓冲不会被清空，最终答案可能被完整打印一次。原生模式不受影响（解析失败只可能是空白内容） |

### 23.4 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过。
- 单元测试由 713 增至 733（新增来源标注 4、模型契约 2、投影配对 2、控制台多代理 4、
  委派归属 2、CLI 装配 2、落盘 2、OTLP 1、SSE 1）。
- 全量测试连跑 5 次无失败；覆盖率门禁全部达标。

---

## 24. 第六轮整改

> 输入：对 `HEAD~25...HEAD` 的 25 次提交做双轴代码评审（规范轴 / 规格轴）。
> 计划：[REMEDIATION_PLAN_REVIEW6.md](REMEDIATION_PLAN_REVIEW6.md)。

### 24.1 任务执行结果

| 序 | 任务 | 提交 |
|---|---|---|
| F1 | 控制台的流式去重失效 | `fix(cli): 恢复控制台流式去重并让收尾步骤不消费他人的流` |
| F2 | 子代理的工具执行器装配与主代理不一致 | `fix(cli): 子代理的工具执行器与主代理走同一套装配路径` |
| F3 | OTLP 属性键名与文档不一致 | `docs(observability): 统一 OTLP 来源属性键名为 agent_name` |
| F4 | `Agent:AgentName` 未进 USAGE.md | `docs: 补 Agent 段的 AgentName 配置说明` |
| F5 | `HostAllowlist` 的 XML 文档排版 | `fix(tools): 修正 HostAllowlist 的 XML 文档排版` |
| F6 | 三处用例未覆盖计划要求的断言 | `test(core): 补后台任务登记失败时进程已回收的断言`、`test(cli): 补子代理继承规划开关与输出长度上限的断言` |
| F7 | 提交 `0c412b0` 的信息不合 Conventional Commits | 不改写历史（已推送到 `origin/dev`）；补进评审清单的自检项 |
| F8 | 三处坏味道 | 两处随 F1 消除；`WebSearchTool` 的公开构造器登记为已知限制（USAGE.md 的「Search 配置」）；`AgentBase.Stamp<T>` 保留并说明理由 |

### 24.2 两处根因

**控制台的流式去重失效是回归，不是原有缺陷。** 根因在计划本身：
轨迹来源标注计划 §4.3 要求“状态按执行体分桶”，但内容增量通道
（`ITraceSink.OnContentDelta`）没有执行体标识，分桶在数据上不可行；
实现只把“读”分了桶，“写”仍是全局的，两边对不上。详见
[TRACE_SOURCE_PLAN.md](TRACE_SOURCE_PLAN.md) §4.3 的修正与 §6.2 的偏离表。

**子代理的工具执行器不是主代理那一条。** 宿主钩子、`Hooks:FailClosed`、
会话授权与 `Approval` 段配置对子代理全部不生效，子代理因此成了绕过
执行期管控的后门。现已抽出 `ToolExecutorFactory`，两条装配路径共用。

### 24.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 与
  `dotnet format analyzers --verify-no-changes` 均通过；密钥扫描无命中。
- 单元测试由 733 增至 745（新增控制台去重 4、子代理装配 4、执行器工厂 4、
  后台任务回收 1、子代理参数继承 1）。集成测试 8 条全绿。
- 三条新用例逐条验证过“去掉修复就失败”：子代理的工具执行器、
  后台任务的进程回收、子代理的参数继承。

## 25. HTTP API 层与 Swagger（2026-12 第 5 轮）

| 内容 | 说明 |
|---|---|
| 新项目 `src/ReActAgent.HttpApi` | HTTP API 层：Controller、请求/响应契约、SSE 输出、Swagger；只依赖 Core + Abstractions |
| `src/ReActAgent.Hosting` 退化为纯宿主 | 只做进程装配与启动，不再持有任何端点定义 |
| 端点实现方式 | `[ApiController]` + 特性路由，**不使用 Minimal API** |
| `HttpApiAgentFactory` | 按请求创建 Agent（原 `HostingAgentFactory` 迁入并改名） |
| `ReActApiJson` | 同步响应与 SSE 结束事件共用同一套序列化约定 |
| `AddReActSwagger` / `UseReActSwaggerUi` | Swagger 文档与 UI；只在 Development 环境挂载，判定依据是运行环境而非配置项 |
| `Swashbuckle.AspNetCore` 11.0.1 | 本次新增的**唯一**第三方包（MIT） |

### 25.1 设计取舍

- **拆包的边界**：API 层定义契约（端点、DTO、文档），宿主只回答"用什么模型、什么工具、怎么启动"。
  宿主不再持有端点定义，部署形态可以整体替换而不动接口契约。
- **为什么不用 Minimal API**：委托式端点难以挂出规范的 OpenAPI 描述；Controller 的特性路由
  配合 `ProducesResponseType` 能把状态码与响应类型写进契约本身，Swagger 文档才有意义。
- **序列化约定集中一处**：MVC 的默认选项（保留 null、枚举转数字）与 SSE 的选项不同，
  同一份执行结果会出现两种字段形态。`ReActApiJson` 让两条路径共用一份约定，
  并由一条用例逐字段比对二者是否一致。
- **Swagger 按环境挂载**：文档会暴露接口结构，因此只在 Development 环境提供，
  判定依据是运行环境而不是配置项——少一个配置键，也少一种"以为开了其实没开"的可能。
  未挂载时文档地址返回 404，启动日志会说明原因。
- **引入第三方包的代价**：Swagger UI 没有内置实现，必须引入 `Swashbuckle.AspNetCore`（MIT）；
  内置 `Microsoft.AspNetCore.OpenApi` 只产出文档、不含 UI。

### 25.2 已知限制

| 限制 | 说明 |
|---|---|
| SSE 端点无法在 Swagger UI 里试跑 | UI 只会把流式响应一次性展示；流式验证仍需用 curl |
| 无鉴权 | 端点默认匿名开放，且 Swagger 文档会暴露接口结构；接入外部前必须由宿主加一层鉴权 |

### 25.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 通过；密钥扫描无命中。
- 单元测试由 725 增至 733（HTTP API 层新增 19 条：控制器 8、SSE 帧 6、健康检查 1、Swagger 文档 4；
  原宿主端点用例 11 条被对应替换）。集成测试 8 条全绿。
- 手工验证：宿主启动后 `GET /health` 返回 200；`/swagger/v1/swagger.json` 与 `/swagger/index.html`
  可访问且文档含中文注释；模型鉴权失败时 `POST /chat` 返回 502 + ProblemDetails；
  `POST /chat/stream` 返回 `text/event-stream` 并逐帧下发；Production 环境下文档地址返回 404，
  且启动日志给出未挂载的原因。

## 26. 服务宿主的依赖注入漏装（2026-12 第 6 轮）

### 26.1 现象与根因

`ReActAgent.Hosting` 里配置了 `Mcp:Enabled=true` 与 MCP 服务器地址，
但运行期模型看不到任何 MCP 工具；`ReActAgent.Cli` 用同一份配置则完全正常。

根因**不在配置，而在装配**，共四处叠加：

| # | 缺陷 | 位置 |
|---|---|---|
| 1 | 宿主没有引用 `ReActAgent.Mcp` 项目 | `ReActAgent.Hosting.csproj` 的 ProjectReference 列表 |
| 2 | 宿主没有绑定 `McpOptions`，也没有建立 MCP 连接与工具发现 | `Program.cs` 的装配段 |
| 3 | 宿主的 `IToolRegistry` 只有内置工具 | `AddBuiltInTools` 内部是 `TryAddSingleton`，无法并入其它来源 |
| 4 | `AddMcp()` 这个名字有误导性 | 它只做 `AddOptions<McpOptions>()`，不接任何工具 |

第 3 点是最容易踩的一处：**补上 `AddMcp()` 也不会让 MCP 生效**——
`TryAddSingleton<IToolRegistry>` 已被 `AddBuiltInTools` 占位，
必须用 `Replace` 显式覆盖才能把 MCP 注册表并进去。

顺带查出宿主还漏装了一批内容，与 MCP 同源（都是"装配缺失导致配置静默失效"）：

| 配置段 | 原状 | 后果 |
|---|---|---|
| `Skills` | 未调用 `AddSkills` | 无 `load_skill` 工具，技能清单不出现 |
| `Session` / `Soul` / `Pricing` / `Hooks` / `Approval` / `Tracing` | 未绑定配置源 | 配置值被静默忽略 |
| `OpenAi:Fallbacks` | 未展开备用项 | 故障转移不生效 |
| `OPENAI_API_KEY` 等环境变量 | 未覆盖配置文件 | 密钥只能写进配置文件 |
| `Agent:BlockedInputKeywords` / `MaxOutputChars` | `HttpApiAgentFactory` 未装配护栏 | API 层成了绕过护栏的后门 |

### 26.2 变更内容

| 位置 | 变更 |
|---|---|
| `ReActAgent.Hosting.csproj` | 引用 `ReActAgent.Mcp`；随包分发 `samples` 的人设与技能示例 |
| `Program.cs`（宿主） | 拆出可测试的 `AddHostServices`；MCP 注册表在容器构建前建立并并入 `IToolRegistry`；补齐全部配置段绑定、故障转移、环境变量覆盖、护栏与轨迹输出 |
| `Program.cs`（宿主） | 环境名显式解析：未指定时调试构建回落 Development、发布构建回落 Production |
| `OpenAiModelClientFactory`（新增，OpenAI 层） | 把"配置 → 客户端列表"的展开逻辑从宿主里抽出来，两个宿主共用一份 |
| `HttpApiServiceCollectionExtensions` | API 层创建的 Agent 与主 Agent 同源装配护栏 |
| `SwaggerExtensions.UseReActSwaggerUi` | 真正按运行环境判定是否挂载，并在未挂载时说明原因 |

### 26.3 设计取舍

- **MCP 注册表在容器构建之前建立**：工具发现要先建立连接（异步），
  而容器解析是同步的。注册表因此由 `Program` 持有并随进程退出释放，
  不进容器——避免"容器里有一份半初始化的注册表"。
- **示例数据随包分发**：人设与技能的相对路径会回退到应用目录查找，
  文件不随包分发，配置项就永远落空。
- **故障转移逻辑上移到 OpenAI 层**：`FallbackChatModel` 在 Core，
  `OpenAiOptions` 在 OpenAI，两层不能互相引用；
  因此 OpenAI 层只负责"配置 → 客户端列表"，组合方式留给宿主。
- **不放松审批默认值**：服务宿主没有人工确认通道，
  未声明风险等级的工具按有副作用处理并被拒绝是既有设计，
  两个宿主行为一致。宿主改为在启动日志里把这条规则说清楚。

### 26.4 已知限制

| 限制 | 说明 |
|---|---|
| 服务宿主没有人工确认通道 | `Approval:RequireApproval=true`（默认）时，有副作用的工具（含 MCP 工具）会被直接拒绝；无人值守场景需显式设为 `false` |
| 相对路径按当前工作目录解析 | `Session:StoragePath`、`Tools:SandboxRoot` 等相对路径以进程工作目录为基准，从别处启动会指向不同位置 |

### 26.5 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 与
  `dotnet format analyzers --verify-no-changes` 均通过；密钥扫描无命中。
- 单元测试由 733 增至 754（宿主装配 12、API 层护栏 3、模型客户端工厂 6）。
  集成测试 8 条全绿。
- 三组新用例逐条验证过"去掉修复就失败"：MCP 与技能工具并入 `IToolRegistry`、
  配置段绑定、API 层护栏装配。
- 手工验证：宿主启动后模型可见 15 个工具（含 6 个 `mcp__weather-query__*`
  与 `load_skill`）；`Approval:RequireApproval=false` 时 MCP 天气工具可真实调用并返回结果；
  `Agent:MaxOutputChars` 与 `Agent:BlockedInputKeywords` 在 API 层生效并返回 502 + ProblemDetails。
- 顺带修复一处**先前就存在**的失败用例：`SwaggerDocumentTests.文档端点_非开发环境_返回404`
  在本次改动之前即失败——`UseReActSwaggerUi` 从未真正判定运行环境，
  文档在 Production 下同样对外暴露。

## 27. 宿主共用装配库（2026-12 第 7 轮）

### 27.1 现象与根因

CLI 与服务宿主跑的是同一套 Agent 能力，装配却曾各写一份。逐块比对后发现
**9 块重复、约 90 行**，其中 6 块逐字相同：

| # | 装配块 | 重复行数 | 覆盖语义 |
|---|---|---|---|
| 1 | OpenAI 配置 + 环境变量覆盖 | ~25 | `Configure` |
| 2 | 故障转移模型展开 | 14 | `AddSingleton`（后者胜） |
| 3 | `AddBuiltInTools` | 3 | `TryAdd`（先者胜） |
| 4 | `AddSkills` | 3 | `TryAdd` |
| 5 | 组合 `IToolRegistry` | ~18 | `Replace` |
| 6 | `AddReActAgent` | ~20 | `Configure` |
| 7 | 配置段绑定 | ~18 | `Configure` |
| 8 | MCP 建连与工具发现 | ~20 | — |
| 9 | 技能感知提示词装饰器 | 11 | `Replace`（**仅 CLI**） |

第 5 块正是第 26 节"MCP 配了却不生效"的根因位置：两种覆盖语义并存，
装配顺序一变就会静默回退到内置实现。

第 9 块只在 CLI 注册 → **服务宿主的模型看不到技能清单**：
`load_skill` 工具在，但提示词里没有"可用技能："段，
模型只能靠工具报错信息反推技能名（实测需 2 轮，修后 1 轮）。

### 27.2 变更内容

| 位置 | 变更 |
|---|---|
| `src/ReActAgent.Hosting.Shared`（新增） | 宿主共用装配库：模型、工具来源、记忆、护栏、轨迹、配置段绑定、MCP 建连、子代理。全部为 `*Extensions` 扩展类，方法以 `Add*` 命名，扩展点为 `IServiceCollection` |
| `src/ReActAgent.Cli/Program.cs` | 887 → 619 行；只保留配置加载、命令行参数、控制台渲染与人工确认 |
| `src/ReActAgent.Hosting/Program.cs` | 303 → 131 行；只保留 Web 装配、环境名解析、HTTP 接口与审批提示 |
| `src/ReActAgent.Cli/CliConfiguration.cs` | 删除，职责由 `ConfigurationSectionBinder` 接走 |
| `src/ReActAgent.Cli/SubAgentOptions.cs` | 迁入共用装配库（`SubAgents` 配置段名不变） |
| `HostCompositionOptions` | 更名 `HostServiceOptions`；MCP 注册表不再由选项传递，改为注册进容器 |

### 27.3 设计取舍

- **覆盖语义统一为 `Replace`**：容器里只留一个实现。
  用 `TryAdd` 时先注册者胜，装配顺序一变就会静默回退——
  这正是上一轮那个 bug 的形态。
- **共用装配层不引用 `HttpApi`**：`FrameworkReference` 会经项目引用传递到运行时配置，
  拉进来会让只装了 .NET 运行时的机器上 `Cli` 起不来（已实测）。
  HTTP API 是契约层，本就不属"能力装配"。
- **子代理迁入共用装配**：两个宿主因此都能委派；
  `SubAgentConfig` 的命名空间从 `ReActAgent.Cli` 变为 `ReActAgent.Hosting.Shared`
  （项目未发布，外部影响为零；`SubAgents` 配置段名不变，配置文件不受影响）。
- **进程入口逻辑永远留在宿主**：共用装配库不碰端点定义、控制台渲染与启动流程。

### 27.4 已知限制

| 限制 | 说明 |
|---|---|
| 子代理的提示词不含技能清单 | 子代理沿用主 Agent 的运行参数，但提示词构建器仍是基础实现——与改造前一致，未借本次重构顺带变更 |

### 27.5 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 与
  `dotnet format analyzers --verify-no-changes` 均通过；密钥扫描无命中。
- 单元测试由 754 增至 762（共用装配 13、配置段绑定 4、宿主入口 2；原宿主装配 12 条合并改写）。
  集成测试 8 条全绿。
- `ReActAgent.Hosting.Shared` 覆盖率 86.74%。
- 手工验证：两个宿主的工具清单完全一致（内置 + `load_skill` + 6 个 `mcp__weather-query__*`）；
  服务宿主问"有哪些技能"由 2 轮降为 1 轮（技能清单已直接可见）；
  `Cli` 的运行时配置仍只有 `Microsoft.NETCore.App`，输出目录无 ASP.NET 相关程序集。

## 28. 清理类级解释性注释（2026-12 第 8 轮）

### 28.1 背景

AGENTS.md §5 的 P1 与 P7 早就规定：注释只写当前职责、边界与契约，
设计取舍与背景叙述写进设计文档或提交信息。但代码里仍有 36 处
`<para><b>为什么…</b></para>` 段落——规范写了，代码没跟上。

这类注释的代价不只是啰嗦：它们记录的是**当时的理由**，
理由会过期，而过期的注释比没有注释更糟（AGENTS.md §5.1 P2）。

### 28.2 变更内容

- 删除 35 个文件里 36 段"为什么/设计意图"式说明，全部为纯删除，无行为变更。
- 顺带收紧共用装配库的"顺序约定"段落：保留规范条款（覆盖型注册一律用
  `Replace`），去掉解释条款存在原因的后半句。
- `SubAgentServiceCollectionExtensions` 中一处"之所以…"改写为约束表述。

### 28.3 保留了什么

类级 `<remarks>` 只保留契约类段落：线程安全、失败语义、契约、职责边界、
副作用、失败条件、权限与路径约束、顺序约定、幂等性、生命周期等。
这些是 AGENTS.md §5.9 对公开成员点名要求的说明项，不属于"解释性内容"。

### 28.4 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 与
  `dotnet format analyzers --verify-no-changes` 均通过。
- 单元测试 762 条全绿；集成测试 8 条全绿。

## 29. 装配类改名为扩展类（2026-12 第 9 轮）

### 29.1 变更内容

共用装配库里的 `*Composition` 类全部改为 `*Extensions` 扩展类，
扩展点统一为 `this IServiceCollection services`，方法名统一以 `Add*` 开头：

| 旧 | 新 | 方法 |
|---|---|---|
| `HostComposition` | `HostExtensions` | `AddReActHostServicesAsync` |
| `OpenAiComposition` | `OpenAiExtensions` | `AddOpenAiModelClient` |
| `ToolComposition` | `ToolExtensions` | `AddAgentTools` |
| `PromptComposition` | `PromptExtensions` | `AddSkillAwarePromptBuilder` |
| `TraceComposition` | `TraceExtensions` | `AddTraceSink` |
| `SubAgentComposition` | `SubAgentExtensions` | `AddSubAgentRegistry` |
| `McpComposition` | `McpExtensions` | `AddMcpToolRegistryAsync` |
| `ConfigurationSectionBinder` | `ConfigurationExtensions` | `AddConfigurationSections` |

共用入口由 `AddReActHostServicesAsync` 提供：它先建立并发现 MCP 工具，
再完成其余宿主能力装配。底层同步装配与 MCP 装配方法仅供共用库内部及测试使用，
宿主通过单一公开入口完成完整装配。

### 29.2 一处需要实测才能定下来的语义

MCP 注册表的释放责任在三种注册方式下行为完全不同（均已实测）：

| 注册方式 | 容器是否释放 | 同步释放容器是否抛异常 |
|---|---|---|
| `AddSingleton(instance)` | 否 | 否 |
| `AddSingleton(factory)` | 是（且只跟踪**已解析过**的服务） | 是——抛 `InvalidOperationException` |

注册表只实现 `IAsyncDisposable`，一旦被容器跟踪，同步释放容器就会抛异常。
因此最终采用**实例注册**：释放责任归宿主（`await using`），
容器既不跟踪也不释放它——既不会重复释放，也不会在同步释放路径上炸掉。

### 29.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 与
  `dotnet format analyzers --verify-no-changes` 均通过；密钥扫描无命中。
- 单元测试 762 条全绿；集成测试 8 条全绿。
### 29.3 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 与
  `dotnet format analyzers --verify-no-changes` 均通过；密钥扫描无命中。
- 单元测试 762 条全绿；集成测试 8 条全绿。
- 手工验证：两个宿主均可见 6 个 `mcp__weather-query__*` 工具；
  进程退出时 MCP 客户端正常释放（SDK 日志出现 `message processing canceled`）。

## 30. 修复共用装配评审项（2026-12 第 10 轮）

### 30.1 统一异步装配入口

新增 `IServiceCollection.AddReActHostServicesAsync`：MCP 连接、工具发现与其余宿主能力
在同一个异步入口完成，CLI 与 Hosting 均调用该入口。底层 `AddMcpToolRegistryAsync`
及同步 `AddReActHostServices` 收为内部方法，避免宿主漏调 MCP 步骤。
MCP 初始化支持 `CancellationToken`；取消时由注册表工厂释放已建立的客户端后重新抛出。
未发现工具的注册表也会在返回空结果前异步释放。

### 30.2 工具来源与配置

- 主 Agent 与子代理共用同一段内置工具、技能工具、MCP 工具注册表组合逻辑；
  子代理仍不接入委派工具。
- 删除仅持有配置段常量的 `SubAgentOptions`，将配置段名称放到 `SubAgentConfig`。
- CLI、Hosting 删除经 `Hosting.Shared` 传递的冗余实现层直接引用。
- 架构图改为依赖箭头，明确 `Hosting.Shared` 不引用 `HttpApi`。

### 30.3 类级注释清理

删除源码类型声明上的 `<remarks>` 说明段，包括职责边界、顺序约定、线程安全与设计缘由；
成员级文档继续记录参数、返回值、失败条件及具体行为契约。`TokenEstimator` 的估算口径
移到 `EstimateText` 方法文档，说明每字符折算规则与用途。`AGENTS.md` §5.9 同步调整，
要求将成员契约写在相关成员处，不在类型级 remarks 重复说明。

### 30.4 验证

- `dotnet build` 零警告、零错误；全量单元测试 764 条与集成测试 8 条通过。
- `dotnet format --verify-no-changes`、`dotnet format analyzers --verify-no-changes` 通过；
  密钥扫描无命中，覆盖率脚本全部达标（Core 89.03%、MCP 84.47%、Tools 84.85%、
  OpenAI 85.11%、Hosting.Shared 84.29%）。
- CLI 工具清单发现 6 个 MCP 工具；Hosting `/health` 返回 `{"status":"ok"}`，
  进程正常关闭并记录 MCP `message processing canceled`。

## 31. 恢复流式对话的增量推送（2026-12 第 11 轮）

### 31.1 缺陷与根因

`POST /chat/stream` 退化为一次性返回：端点等整轮 `RunAsync` 结束后只写一帧 `done`，
客户端拿不到任何增量。模型侧流式本身仍然开启（`Agent:Stream` 默认 `true`），
断的是 Agent 与 SSE 之间的接线。

根因在重构提交 `6b09dfa`：原先由 `HttpApiAgentFactory` 按请求创建 Agent，
并把 `SseTraceSink` 作为该 Agent 的轨迹；重构后改为注入容器里的单例 `IAgent`，
其轨迹在构造时固定为全局组合器，`SseTraceSink` 随之成为死代码。

### 31.2 方案：请求级轨迹出口

全局 `ITraceSink` 跨请求共享，承载不了"随请求创建、随请求结束"的 SSE 通道——
写进去会让并发请求的事件互相串台。因此把请求级出口提升为框架能力：

- Abstractions 新增端口 `IRequestTraceSink`（继承 `ITraceSink`，提供 `Attach` / `Detach`）；
- Core 新增 `RequestScopeTraceSink`（请求作用域）：先把轨迹转发给全局出口，
  再转发给当前挂载的请求级出口；挂载是**转发不是替换**；
- `AgentBase` / `ReActAgent` 构造函数尾部新增可选参数 `requestTrace`：
  传入时轨迹优先走该出口，全局出口照常收到，不重复写入；
- `IAgent` 由单例改为请求作用域：单例会把作用域对象捕获在根容器里
  （Development 下 `ValidateScopes=true` 直接报错）；
- CLI 与 Eval 改为在显式作用域内解析 `IAgent`，不再从根容器解析。

`ChatController` 在流式分支执行前 `Attach(new SseTraceSink(channel))`，
结束时 `Detach()` 后再关闭通道：增量实时推送为 `delta` 帧，轨迹事件推送为 `event` 帧。

### 31.3 已知取舍与待办

- **SSE 增量不做密钥脱敏**：与重构前行为一致；逐片脱敏对跨片密钥无效。
- **子代理轨迹暂不进 SSE**：已由第 32 轮补上。
- **`Agent:Stream=false` 时没有 `delta`**：只有 `event` 与 `done`。

### 31.4 验证

- `dotnet build` 零警告、零错误；单元测试 792 条与集成测试 8 条全绿
  （此前失败的 3 条 `ChatControllerTests` 已转绿）；`dotnet format --verify-no-changes`
  与 `dotnet format analyzers --verify-no-changes` 均通过。

## 32. 子代理轨迹转发到请求级 SSE 出口（2026-12 第 12 轮）

关联 issue [#6](https://github.com/ZhaoYis/ReActAgent/issues/6)。

### 32.1 缺陷与根因

主代理委派给子代理后，子代理的轨迹只落进全局轨迹（JSONL、控制台），
本次请求的 SSE 通道里看不到子代理做了什么。根因是生命周期而不是接线：

子代理由单例 `SubAgentFactory` 直接构造，挂的是全局轨迹的过滤视图。
请求级出口（`RequestScopeTraceSink`）是请求作用域对象，单例拿不到它——
`IHttpContextAccessor` 不可用（Tools/Core 不依赖 ASP.NET，CLI 与 Eval 没有 HttpContext），
`AsyncLocal` 与静态状态被项目规范禁止，改 `ITool.ExecuteAsync` 签名则波及全部工具。

### 32.2 方案：委派链改为请求作用域

把作用域延伸到委派链上，让子代理工厂能注入请求级出口：

- Core：`ISubAgentRegistry` 由单例改为请求作用域；`IToolExecutor` 同步改为请求作用域
  （它持有工具注册表）；
- Tools：委派工具、转交工具与委派工具注册表改为请求作用域；
- Hosting：子代理工厂改为请求作用域；组合工具注册表由单例改为请求作用域；
- 内置工具、技能工具与 MCP 来源保持单例——作用域可以依赖单例，反之不行；
- CLI 与测试对这些服务的根解析改为在显式作用域内解析。

`SubAgentFactory` 注入可选的 `IRequestTraceSink`，子代理的轨迹目标取它而非全局出口：
请求级出口自身会转发到全局轨迹，两条路径不会重复写入。
子代理事件的 `AgentName` 由 `AgentOptions.AgentName` 打标，SSE 的 `event` 帧据此区分执行体。

### 32.3 已知取舍

- **子代理的内容增量仍然不转发**：增量没有执行体标识，转发会与主代理的输出交错。
- **委派链上的服务不再是单例**：宿主若从根容器解析这些服务，
  在 `ValidateScopes=true` 下会直接报错；这与 `IAgent` 已是请求作用域的口径一致。

### 32.4 验证

- `dotnet build` 零警告、零错误；单元测试 795 条与集成测试 8 条全绿
  （新增 3 条回归测试：子代理事件进入请求级出口且带 `agentName`、不含内容增量；
  委派链在 `ValidateScopes=true` 下没有捕获依赖）；
  `dotnet format --verify-no-changes` 与 `dotnet format analyzers --verify-no-changes` 均通过。

## 33. DI 作用域审计与修复（2026-12 第 13 轮）

关联文档：[`docs/DI_LIFETIME_AUDIT.md`](DI_LIFETIME_AUDIT.md)。

### 33.1 审计结论

把全仓服务注册重新过一遍，判断每个作用域选择是否成立：
① 全量盘点注册点；② 用 `ValidateOnBuild` + `ValidateScopes` 做组合级校验；
③ 逐个核查带可变状态的单例是否有同步手段；④ 用临时探针验证可疑的覆盖行为。

结论：**不存在“单例捕获作用域对象”这一类错误**——第 11、12 轮把委派链整体改为
请求作用域的方向正确。真正的问题在**注册覆盖语义**与**事件归属**两处。

| 编号 | 级别 | 缺陷 |
|---|---|---|
| F1 | P0 | `Replace` 静默丢弃宿主先注册的实现 |
| F2 | P0 | 单例协作者（重试策略、会话存储）发出的事件绕过请求级出口 |
| F3 | P1 | `ISubAgentRegistry` 已是请求作用域，但 `Resolve` 每次仍新建实例 |
| F4–F6 | 需说明 | 同一端口在不同宿主下作用域不同；CLI 的长生命周期作用域；进程级状态 |

### 33.2 修复

- **F1**：四个端口（`IChatModel` / `ITraceSink` / `IPromptBuilder` / `IToolRegistry`）
  改用 `TryAdd`，装配层的增强实现先于引擎层登记；OpenAI 的 `IModelProvider` /
  `IChatModel` / `IEmbeddingModel` 同样改为 `TryAddSingleton`。语义统一为“先注册者胜出”。
- **F2**：`IRetryPolicy`、`ISessionStoreFactory`、`ISessionStore`、`IToolGrantStore`、
  `IToolCallGuard` 改为请求作用域对象，构造时接收请求级轨迹出口；
  会话存储的底层实现保持单例——会话内容跨请求保留。
- **F3**：`SubAgentRegistry` 按名字缓存子代理实例，注册表本身是请求作用域对象。
- **F4–F6**：补入 `docs/ARCHITECTURE.md` 与 `docs/USAGE.md`。

### 33.3 验证

- `dotnet build` 零警告、零错误；单元测试 801 条与集成测试 8 条全绿
  （新增回归测试 4 条：宿主注册的实现胜出、重试事实进入请求级出口、
  会话摘要进入请求级出口、会话内容跨请求作用域仍然保留；另加子代理实例缓存 1 条）；
  `dotnet format --verify-no-changes` 与 `dotnet format analyzers --verify-no-changes` 均通过。
