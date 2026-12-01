# 落地实施任务计划（对应 CURRENT_MUST_HAVE_SCOPE）

> 范围来源：[CURRENT_MUST_HAVE_SCOPE.md](CURRENT_MUST_HAVE_SCOPE.md)（M1-b → M1-a → M2-a → M2-b → M2-c → M3-b → M2-d → M3-a）。
> 本文件只描述**要改哪些文件、有哪些风险、最小安全方案**，不含实现代码。
> 约束来源：AGENTS.md §3 分层依赖、§4 编码规范、§8 安全规范、§10 提交规范。

---

## 0. 全局约定（所有任务共同遵守）

| 约定 | 内容 |
|---|---|
| 默认行为不变 | 每项新增能力都有"关闭"默认值；关闭时现有 387 单测与现有 CLI 行为**逐字节不变** |
| 零第三方包 | 全部落在 Core/Abstractions/OpenAI/Tools/Cli 现有项目内，不引入任何 NuGet 依赖 |
| 公开契约 | 只**新增**类型与可选参数，不修改既有签名；`ITool` / `IChatModel` / `ISessionStore` / `IAgent` 签名不动 |
| XML 文档 | 所有 public/protected 成员写 XML Doc（CS1591 编译期强制） |
| 提交切分 | 每个任务一次提交（Conventional Commits，scope 按项目名）；接口新增与实现分两个提交 |
| 验收门禁 | `dotnet build` 零警告、`dotnet test` 全绿、`dotnet format --verify-no-changes`、`scripts/check-coverage.sh`、`scripts/check-secrets.sh` |

---

## 1. T1 · M1-b 会话跨进程持久化（1 人日）

### 1.1 目标
`ISessionStore` 增加文件实现，进程重启后可续接会话；默认仍是内存实现（行为不变）。

### 1.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Core/Sessions/FileSystemSessionStore.cs` | `ISessionStore` 的文件实现 |
| 新增 | `src/ReActAgent.Core/Sessions/SessionFileCodec.cs` | 会话 ↔ JSON 的序列化（`System.Text.Json`，零依赖） |
| 新增 | `src/ReActAgent.Abstractions/Exceptions/SessionStorageException.cs` | 存储层异常（继承 `ReActException`） |
| 修改 | `src/ReActAgent.Core/Sessions/SessionOptions.cs` | 新增 `Storage`（Memory/File）、`StoragePath`、`MaxSessionFileBytes` |
| 修改 | `src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs` | 按 `SessionOptions.Storage` 选择实现（`TryAdd`，宿主自注册优先） |
| 修改 | `src/ReActAgent.Cli/appsettings.json` | `Session` 段新增默认项（`Storage: Memory`） |
| 修改 | `src/ReActAgent.Cli/Program.cs` | 无需改（`Session` 段已绑定），仅确认 `StoragePath` 相对路径基准 |
| 新增测试 | `tests/ReActAgent.Tests/Core/FileSystemSessionStoreTests.cs` | 落盘/读回、并发更新、损坏文件、路径穿越、原子写 |

### 1.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| 会话标识路径穿越 | 高 | `sessionId` 若含 `../` 可写出目录 → 文件名必须由固定 root 派生且不可逆编码 |
| 并发写丢消息 | 高 | `ISessionStore` 契约要求同会话读改写原子 → 进程内锁 + 文件级独占句柄 |
| 半截 JSON | 中 | 进程崩溃/并发写 → 必须"临时文件 + 原子替换"，不能直接覆写目标文件 |
| 磁盘写放大 | 中 | 每轮对话写一次全量会话 → 大会话 O(n²) 写量，需按会话长度设上限 |
| 敏感内容落盘 | 中 | 会话含用户数据 → 目录权限 0700、默认不进轨迹目录、README 提示 |
| 序列化不兼容 | 低 | 领域模型字段变化 → 反序列化未知字段忽略 + 版本号字段 |

### 1.4 最小安全改动方案
1. **文件名不可逆编码**：`SHA256(sessionId)` 十六进制为主文件名，前缀保留 12 位可读 slug 便于排查；**绝不使用原始 sessionId 拼路径**。
2. **路径只从固定 root 派生**：`Path.GetFullPath` 规范化后校验仍在 root 内（复用 `Tools/PathSafety` 的思路，Core 不引用 Tools → Core 内自实现等价校验）。
3. **原子写**：写 `<name>.tmp` → `File.Move(tmp, target, overwrite: true)`；`FileOptions.WriteThrough`。
4. **并发**：进程内沿用 64 条锁条带；跨进程用同目录 `FileStream` 独占（`FileShare.None`）+ 重试，避免跨进程丢更新。
5. **损坏文件**：读取失败抛 `SessionStorageException`（不静默当空会话），CLI 捕获后提示用户 `/session delete`。
6. **默认关闭**：`Session:Storage` 默认 `Memory`，需显式配置 `File` 才启用；`StoragePath` 默认 `./.sessions`。
7. **写放大**：单文件超过 `MaxSessionFileBytes`（默认 5 MB）拒绝写入并抛异常，不静默丢数据。

---

## 2. T2 · M1-a 上下文有界：滚动摘要 + 请求前裁剪（2 人日）

### 2.1 目标
长会话不再撑爆上下文；裁剪**绝不破坏** OpenAI 的 tool_call / tool 配对协议。

### 2.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Abstractions/IMessageSummarizer.cs` | 端口：`Task<string> SummarizeAsync(IReadOnlyList<ChatMessage>, CancellationToken)` |
| 新增 | `src/ReActAgent.Core/Sessions/SummarizingSessionStore.cs` | `ISessionStore` 装饰器：写入时把早期消息压缩为一条摘要消息 |
| 新增 | `src/ReActAgent.Core/Sessions/ModelMessageSummarizer.cs` | 基于 `IChatModel` 的摘要实现（Core 依赖 Abstractions 端口，合法） |
| 新增 | `src/ReActAgent.Core/Sessions/ContextTrimmer.cs` | 请求前按预算裁剪，**以完整回合为单位** |
| 修改 | `src/ReActAgent.Core/ReActAgent.cs` | 构建消息后调用裁剪（不改会话存储内容） |
| 修改 | `src/ReActAgent.Core/Sessions/SessionOptions.cs` | `SummarizeAfterMessages`、`KeepRecentMessages`、`MaxContextChars` |
| 修改 | `src/ReActAgent.Core/AgentOptions.cs` | `MaxContextChars`（请求级硬上限，默认 0=不限制） |
| 修改 | `src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs` | 注册装饰器与裁剪器（按配置可选装配） |
| 新增测试 | `tests/ReActAgent.Tests/Core/ContextTrimmerTests.cs`、`SummarizingSessionStoreTests.cs` | 配对完整性、边界裁剪、摘要失败降级 |

### 2.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| **裁剪破坏 tool 配对** | 最高 | 丢掉 assistant(tool_calls) 却保留其 tool 结果 → 服务端 400 或模型行为异常 |
| 摘要丢失关键事实 | 高 | 摘要由模型生成，可能丢约束/实体 → 阈值可配 + 摘要进轨迹可复核 |
| 摘要本身消耗模型额度 | 高 | 每次摘要=一次模型调用 → 成本与延迟上升，需与 M2-d 成本口径一起验证 |
| 摘要调用失败 | 中 | 模型不可用时不能卡死会话 → 降级为"丢弃最早回合"并记日志 |
| 摘要消息角色选择 | 中 | 追加 `system` 角色可能与既有 system 冲突 → 用 `user` 角色 + 固定前缀文本 |
| 装饰器顺序 | 中 | `SummarizingSessionStore` 必须包在 `FileSystemSessionStore` **外层** → 装配顺序需在 DI 中固定并加测试锁定 |

### 2.4 最小安全改动方案
1. **回合完整性优先于预算**：裁剪只丢弃**完整回合**（一条 assistant(含 tool_calls) + 其全部 tool 结果构成一组）；若最老回合不完整，继续向后找第一个完整边界。裁剪后消息序列必须满足"每个 tool 消息都有对应 assistant tool_calls"。
2. **系统提示词与最新一轮永不裁剪**；摘要消息永不裁剪。
3. **摘要默认关闭**：`SummarizeAfterMessages = 0` 表示不做摘要（保持现状）；先只上"裁剪"（纯本地、无模型调用、零风险），摘要作为第二步开关。
4. **摘要失败降级**：捕获异常 → 记 Warning → 退回"直接丢弃最早完整回合"，不中断会话。
5. **摘要文本前置固定标记**（如 `[历史摘要]`）且以 `user` 角色插入，便于识别与审计。
6. **字符级估算**：`chars ≈ tokens × 0.75`（CJK 偏保守取 1:1 折算），只做估算不做 tokenizer 依赖；`MaxContextChars` 超限时按回合从早到晚丢弃。
7. **不改变会话存储语义**：裁剪只作用于"发给模型的请求"，会话里仍保存完整历史（摘要开启时由装饰器写入压缩版本）。

---

## 3. T3 · M2-a 结构化输出（1 人日）

### 3.1 目标
`ChatRequest` 支持 `response_format`（`json_object` / `json_schema`），协议层透传，Core 零改动。

### 3.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Abstractions/Models/ResponseFormat.cs` | 不可变值对象：`Type`（json_object/json_schema）+ 可选 `JsonSchema`（`JsonElement`） |
| 修改 | `src/ReActAgent.Abstractions/Models/ChatRequest.cs` | 新增 `ResponseFormat` 属性（可空，默认 null） |
| 新增 | `src/ReActAgent.OpenAI/Dtos/ResponseFormatDto.cs` | 对应 wire 字段 `response_format` |
| 修改 | `src/ReActAgent.OpenAI/Dtos/ChatCompletionRequestDto.cs` | 新增 `response_format` 字段 |
| 修改 | `src/ReActAgent.OpenAI/OpenAiProtocolMapper.cs` | 双向映射 |
| 修改 | `src/ReActAgent.Core/AgentOptions.cs` | 可选 `ResponseFormat` 默认配置（默认 null=不启用） |
| 修改测试 | `tests/ReActAgent.Tests/OpenAI/MappingTests.cs` | 映射与省略行为用例 |

### 3.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| 厂商支持不一致 | 高 | 部分厂商/代理只支持 `json_object`，不支持 `json_schema` → 必须可降级 |
| 与 tools 组合限制 | 中 | 部分服务端在 `response_format=json_schema` 下禁用 tools → 文档化而非代码强约束 |
| 文本模式语义混淆 | 中 | Textual 模式不消费该字段 → 仅在 Native 模式透传，文档写明 |
| 反序列化 `JsonElement` 精度 | 低 | `JsonSchema` 用 `JsonElement` 承载，映射时 `WriteTo` 复制，不做往返修改 |

### 3.4 最小安全改动方案
1. **只做请求透传**：不改解析器、不改终止策略、不改工具执行。
2. **默认不启用**：`AgentOptions.ResponseFormat` 默认 `null`，CLI 不配置即不发送该字段（wire 行为与现在一致）。
3. **降级路径**：不支持的厂商由调用方选择 `json_object`；再不行走既有 `ExtraBody` 兜底。
4. **`json_schema` 承载方式**：以 `JsonElement` 存原始 schema，映射时逐字写出，不做对象化往返。

---

## 4. T4 · M2-b 可拦截管线：生命周期钩子（1.5 人日）

### 4.1 目标
把"只读轨迹"升级为"可拦截管线"，并为 M2-c 审批、M3-b 授权提供唯一挂载点。

### 4.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Core/Execution/IAgentHooks.cs` | 5 个调用点的钩子接口（v1 **只观察 + 拒绝**，不改写消息） |
| 新增 | `src/ReActAgent.Core/Execution/NoOpAgentHooks.cs` | 默认空实现 |
| 修改 | `src/ReActAgent.Core/ReActAgent.cs` | 在 5 个点调用钩子：推理后 / 工具前 / 工具后 / 终止前 / 答案后 |
| 修改 | `src/ReActAgent.Core/Execution/ToolExecutor.cs` | 工具前后钩子调用点（工具级上下文最完整） |
| 修改 | `src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs` | `TryAddSingleton<IAgentHooks, NoOpAgentHooks>` |
| 新增测试 | `tests/ReActAgent.Tests/Core/AgentHooksTests.cs` | 调用序、拒绝语义、异常降级 |

### 4.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| 钩子抛异常拖垮 Agent | 高 | 宿主代码 bug 不可信 → 钩子异常必须被捕获并降级为日志 |
| 钩子改写消息破坏协议 | 高 | v1 若允许改写 messages，极易破坏 tool 配对 → **v1 不提供改写能力** |
| 主循环复杂度上升 | 中 | 5 个插入点 → 用独立调用点方法 + 顺序单测锁定 |
| 与 TraceSink 职责重叠 | 低 | TraceSink 是旁路只读，Hooks 是主动拦截，语义区分清楚 |

### 4.4 最小安全改动方案
1. **v1 能力边界**：钩子只提供两类能力——①观察回调（`OnXxx`）；②**拒绝**（`OnBeforeToolCall` 返回 `false` 表示拒绝该次调用）。**不提供消息改写、不提供重试/重定向**。
2. **异常一律降级**：`Hooks` 调用包 try/catch，异常记 Warning 并按"未拒绝"处理（工具前钩子除外：拒绝优先，异常按"放行但记录"还是"拒绝"？→ 定为**放行并记 Error**，避免钩子 bug 静默阻断任务；同时提供 `FailClosed` 开关默认 false）。
3. **默认零开销**：`NoOpAgentHooks` 单例，调用点为空实现。
4. **调用序单测**：固定"推理后 → 工具前 → 工具后 → （终止判定）→ 答案后"的顺序断言。

---

## 5. T5 · M2-c 危险操作人工确认（1.5 人日）

### 5.1 目标
写文件 / Shell / HTTP 写请求在执行前获得人工批准；库内默认拒绝。

### 5.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Abstractions/IConfirmationProvider.cs` | 端口：`Task<bool> ConfirmAsync(ToolCall call, CancellationToken ct)` |
| 新增 | `src/ReActAgent.Abstractions/IToolRiskMetadata.cs` | 可选接口：工具自报风险等级（`ToolRisk` 枚举：ReadOnly / Mutating / Dangerous） |
| 新增 | `src/ReActAgent.Abstractions/Models/ToolRisk.cs` | 风险枚举 |
| 新增 | `src/ReActAgent.Core/Execution/DenyByDefaultConfirmationProvider.cs` | 默认实现：一律拒绝 |
| 新增 | `src/ReActAgent.Core/Execution/RiskBasedConfirmationPolicy.cs` | 依据工具风险等级决定"是否需要确认" |
| 新增 | `src/ReActAgent.Cli/ConsoleConfirmationProvider.cs` | stdin 确认（仅交互式终端启用） |
| 修改 | `src/ReActAgent.Core/Execution/ToolExecutor.cs` | 工具执行前查确认；被拒 → 转错误观测 |
| 修改 | `src/ReActAgent.Tools/BuiltIn/WriteFileTool.cs`、`ShellTool.cs`、`HttpTool.cs` | 实现 `IToolRiskMetadata` |
| 修改 | `src/ReActAgent.Tools/Options/ToolOptions.cs` | `RequireApproval` 开关（默认 true）与风险等级覆盖项 |
| 修改 | `src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs` | 注册默认 deny provider 与策略 |
| 新增测试 | `tests/ReActAgent.Tests/Core/ToolConfirmationTests.cs`、`tests/ReActAgent.Tests/Tools/ToolRiskTests.cs` | 拒绝/放行/超时/非交互降级 |

### 5.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| 非交互环境挂起 | 高 | CI/管道里读 stdin 会永久阻塞 → 非交互终端必须自动拒绝而非等待 |
| 并行工具调用下并发读 stdin | 高 | `AllowParallel=true` 时多个确认同时读 stdin 会串话 → 确认串行化（`SemaphoreSlim`）或先收集再依次确认 |
| 拒绝语义选错 | 中 | 抛异常会终止整个 Agent → 必须转成错误观测让模型自我纠正 |
| 风险等级标注错误 | 中 | 漏标 Dangerous 的工具 → 漏审；→ 默认"未知工具视为 Mutating"（保守） |
| 提示注入诱导执行危险工具 | 高 | 模型可能被注入指令触发危险操作 → 确认环节必须展示**完整参数**给用户看 |
| 现有 CLI 行为变化 | 中 | 现有工具调用会被拒 → 默认配置下 `RequireApproval=true` 且库内 deny → CLI 显式配置才启用交互确认 |

### 5.4 最小安全改动方案
1. **库内默认拒绝**：`DenyByDefaultConfirmationProvider` 为默认注册实现；未配置确认器时危险工具调用直接返回错误观测。
2. **CLI 默认不启用交互确认**：`ConsoleConfirmationProvider` 仅在 `Console.IsInputRedirected == false` 且配置 `Tools:RequireApproval=true` 时注册；否则用 deny 实现（保持现有 CLI 行为不变）。
3. **确认内容最小披露原则**：提示里展示工具名 + **完整参数 JSON** + 一句风险说明，由用户 y/N 决定；不自动放行。
4. **确认超时**：默认 60 秒，超时按拒绝处理（错误观测）。
5. **拒绝≠终止**：被拒转为 `ToolResult(IsError=true, ErrorName="approval_denied")`，让模型据此调整策略。
6. **风险标注保守**：未实现 `IToolRiskMetadata` 的工具一律按 `Mutating` 处理（需要确认）。

---

## 6. T6 · M3-b 工具授权策略（会话级，1 人日）

### 6.1 目标
用"本会话已授权的工具集合"替代"全局一刀切"，降低重复确认成本。

### 6.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Core/Execution/IToolGrantStore.cs` | 会话级授权集合的读写端口 |
| 新增 | `src/ReActAgent.Core/Execution/SessionMetadataGrantStore.cs` | 复用 `AgentSession.Metadata` 承载已授权工具（**不改领域模型**） |
| 修改 | `src/ReActAgent.Core/Execution/ToolExecutor.cs` | 确认前先查授权，命中则跳过确认 |
| 修改 | `src/ReActAgent.Cli/Program.cs` | 新增 `/grant <tool>` / `/revoke <tool>` 交互命令 |
| 新增测试 | `tests/ReActAgent.Tests/Core/ToolGrantTests.cs` | 授权命中跳过确认、撤销后重新确认 |

### 6.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| 授权无限期有效 | 中 | 一次授权长期放行 → 授权与会话绑定，会话结束即失效 |
| Metadata 键冲突 | 低 | 与既有 metadata 键冲突 → 使用带前缀的专用键（如 `grant.tools`） |
| 授权绕过风险标记 | 中 | 授权记录必须与风险等级绑定，只对同一工具生效 |

### 6.4 最小安全改动方案
1. **零模型改动**：授权集合存进既有 `AgentSession.Metadata`（`IReadOnlyDictionary<string,string>`），不新增领域字段。
2. **会话级、工具级**：授权 = (sessionId, toolName)，不含参数级授权（参数级会引入"这次允许那个不允许"的复杂语义，本轮不做）。
3. **默认不预授权**：新会话无任何授权。

---

## 7. T7 · M2-d 成本估算（0.5 人日）

### 7.1 目标
`TokenUsage` → 估算费用，验证摘要等改动是否划算。

### 7.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Core/Observability/CostEstimator.cs` | 单价表 + 换算（输入/输出分别计价） |
| 新增 | `src/ReActAgent.Core/Observability/PricingTable.cs` | 模型名 → 单价（可配置，默认内置常见模型） |
| 修改 | `src/ReActAgent.Abstractions/Models/AgentResult.cs` | 新增 `EstimatedCost`（decimal?，未知模型为 null） |
| 修改 | `src/ReActAgent.Core/ReActAgent.cs` | 完成时计算并填充成本 |
| 修改 | `src/ReActAgent.Core/Observability/TraceEvent.cs` | 事件里携带估算成本（可选） |
| 修改 | `src/ReActAgent.Cli/Program.cs` | 输出行展示估算成本（未知则不显示） |
| 修改 | `src/ReActAgent.Cli/appsettings.json` | `Pricing` 段（模型 → 单价） |
| 新增测试 | `tests/ReActAgent.Tests/Core/CostEstimatorTests.cs` | 多模型单价、未知模型返回 null |

### 7.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| 单价过时 | 中 | 价格随时变 → 单价表可配置，文档标注"仅估算" |
| 模型别名不匹配 | 中 | `gpt-4o-2024-xx` 与 `gpt-4o` → 前缀匹配 + 显式配置优先 |
| 币种混淆 | 低 | 统一 USD，`decimal` 计价 |

### 7.4 最小安全改动方案
1. **未知即 null**：不猜价格，不返回 0 冒充已知。
2. **只做估算**：不进轨迹断言、不参与终止判定。
3. **配置优先**：内置表仅作默认，配置文件可覆盖/新增。

---

## 8. T8 · M3-a 嵌入模型端口（0.5 人日）

### 8.1 目标
只定义端口与 OpenAI 适配器，为后续 RAG 铺路；不做检索。

### 8.2 改动文件
| 类型 | 文件 | 改动 |
|---|---|---|
| 新增 | `src/ReActAgent.Abstractions/IEmbeddingModel.cs` | 端口：`EmbedAsync(IReadOnlyList<string>, ct) → IReadOnlyList<float[]>` |
| 新增 | `src/ReActAgent.OpenAI/Dtos/EmbeddingRequestDto.cs`、`EmbeddingResponseDto.cs` | wire DTO（内部可见） |
| 新增 | `src/ReActAgent.OpenAI/OpenAiEmbeddingModel.cs` | OpenAI 协议适配 |
| 修改 | `src/ReActAgent.OpenAI/Extensions/ServiceCollectionExtensions.cs` | 注册（默认不注册，需显式调用） |
| 新增测试 | `tests/ReActAgent.Tests/OpenAI/OpenAiEmbeddingModelTests.cs` | 用 `StubHttpMessageHandler` 单测（零网络） |

### 8.3 风险
| 风险 | 等级 | 说明 |
|---|---|---|
| 端口被误用为检索能力 | 中 | 端口只负责向量化 → 命名与文档明确"不含检索/存储" |
| 向量维度不一致 | 低 | 不同模型维度不同 → 文档注明由调用方保证同一存储只用同一模型 |
| 引入向量库依赖 | 高 | 明确不做（AGENTS.md §3） |

### 8.4 最小安全改动方案
1. **端口只做一件事**：文本 → 向量；不含 chunk、不含存储、不含相似度检索。
2. **默认不注册**：需宿主显式 `AddOpenAiEmbeddingModel()`，避免 CLI 多出无用 HTTP 依赖。
3. **单测零网络**：用现有 `StubHttpMessageHandler`。

---

## 9. 跨任务的整体风险与对策

| 风险 | 对策 |
|---|---|
| 默认行为回归 | 每项能力都有"默认关闭"开关；新增测试断言"关闭时行为与改动前一致" |
| 并发会话 | 持久化用文件锁 + 内存锁条带；摘要/裁剪只影响请求副本，不改共享状态 |
| 协议合规 | 裁剪以完整回合为单位；单测断言"tool 消息必有对应 assistant tool_calls" |
| 覆盖率下滑 | Core/OpenAI/Tools 保持 ≥ 80%；新增代码必须带单测（脚本门禁拦截） |
| XML 文档缺失 | 新增 public 成员一律写 XML Doc（CS1591 编译期强制） |
| 格式化/风格 | 提交前 `dotnet format --verify-no-changes` |
| 密钥泄露 | 会话落盘目录不进仓库（`.gitignore`）、异常信息不含内容、跑 `scripts/check-secrets.sh` |
| 规范留痕 | 新增 Abstractions 端口属规范变更 → 在 AGENTS.md「规范变更记录」留痕 |

---

## 10. 执行顺序与提交切分

| 序 | 任务 | 提交 |
|---|---|---|
| 1 | T1 持久化 | `feat(core): 新增文件会话存储实现`（含 `feat(core): 新增会话存储异常类型`） |
| 2 | T2 裁剪 | `feat(core): 新增上下文裁剪与滚动摘要`（含 `feat(abstractions): 新增消息摘要端口`） |
| 3 | T3 结构化输出 | `feat(openai): 支持 response_format 结构化输出`（含 `feat(abstractions): 新增响应格式模型`） |
| 4 | T4 钩子 | `feat(core): 新增 Agent 生命周期钩子` |
| 5 | T5 人工确认 | `feat(core): 新增工具执行前的人工确认机制`（含 `feat(abstractions): 新增工具风险元数据接口`） |
| 6 | T6 授权 | `feat(core): 新增会话级工具授权` |
| 7 | T7 成本 | `feat(core): 新增 token 成本估算` |
| 8 | T8 嵌入端口 | `feat(openai): 新增嵌入模型端口与适配器`（含 `feat(abstractions): 新增嵌入模型端口`） |

每个任务完成后同步勾选 `CURRENT_MUST_HAVE_SCOPE.md`、`GAP_ANALYSIS_AND_ROADMAP.md`，并更新 `DEVELOPMENT_PLAN-STATUS.md`。
