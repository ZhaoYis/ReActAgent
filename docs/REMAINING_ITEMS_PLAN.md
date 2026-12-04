# 剩余能力执行计划（H1 / H2 / I1 / I2 / I3）

> 范围：[NEXT_MUST_HAVE_SCOPE.md](NEXT_MUST_HAVE_SCOPE.md) 第 3 节中**除多模态与 RAG 外**的推后项。
> 多模态（B2）与 RAG（F）按用户要求跳过，不在本计划内。
> 每个任务一个提交序列：契约 → 实现 → 测试 → 文档。
> 每个任务完成后执行 AGENTS.md §10 的门禁清单。

---

## 0. 总览

| 编号 | 任务 | 类别 | 估时 | 依赖 | 状态 |
|---|---|---|---|---|---|
| H1 | 服务化宿主（HTTP + SSE） | 集成 | 2d | 无 | ✅ 已完成 |
| H2 | 可观测导出（OTLP） | 可观测 | 1.5d | 无 | ✅ 已完成 |
| I1 | `web_search` 工具 | 工具 | 1d | 无 | ✅ 已完成 |
| I2 | `sql_query` 工具（只读） | 工具 | 1.5d | 无 | ✅ 已完成 |
| I3 | 长时任务工具语义 | 工具 | 1.5d | 无 | ✅ 已完成 |

**总计 ≈ 7.5 人日。**

### 贯穿全程的约束

1. **零新增第三方依赖**：H1 用 ASP.NET Core 共享框架（`FrameworkReference`，非 NuGet 包）；
   H2 手写 OTLP/HTTP JSON 协议；I2 走 ADO.NET 通用接口（`System.Data.Common`，BCL 的一部分）。
   与 AGENTS.md §3「协议必须手写，保持可扩展」一致。
2. **新增能力一律落在既有扩展点**（AGENTS.md §12），不修改已发布的公开契约，除非该任务本身需要。
3. **安全面先于功能**：新工具一律先定白名单、只读校验与路径/主机约束，再写实现。

---

## 1. H1 —— 服务化宿主（HTTP + SSE）

### 目标

把当前只有 CLI 的 Agent 暴露成可被其它系统调用的服务：`POST /chat` 同步返回、
`POST /chat/stream` 以 SSE 推送增量与轨迹事件。

### 落点

新项目 `src/ReActAgent.Hosting`（实现层，允许依赖 Core / OpenAI / Tools）。

### 改动清单

| 文件 | 内容 |
|---|---|
| `src/ReActAgent.Hosting/ReActAgent.Hosting.csproj` | `FrameworkReference` 指向 ASP.NET Core 共享框架 |
| `src/ReActAgent.Hosting/ChatContracts.cs` | 请求/响应 DTO：输入、会话标识、是否流式 |
| `src/ReActAgent.Hosting/SseEventFormatter.cs` | 轨迹事件与内容增量 → SSE 帧（纯函数，可单测） |
| `src/ReActAgent.Hosting/ChatEndpoints.cs` | 端点映射：`/chat`、`/chat/stream`、`/health` |
| `src/ReActAgent.Hosting/HostingExtensions.cs` | 装配入口：注册 Agent、轨迹 sink、端点 |
| `src/ReActAgent.Hosting/Program.cs` | 进程入口（仅供 `dotnet run` 演示） |
| `src/ReActAgent.Hosting/SseTraceSink.cs` | 把同步的轨迹回调写入 SSE 通道（后台任务统一写出） |
| `ReActAgent.slnx` | 加入新项目 |
| `docs/USAGE.md` | 服务化用法与端点说明 |

### 验收

- `POST /chat` 返回最终答案、迭代轮数、token 用量与估算费用。
- `POST /chat/stream` 以 SSE 依次发出 `delta`（内容增量）、`event`（轨迹事件）、`done`（最终结果）。
- 缺少密钥或模型不可用时返回 5xx 与可读原因，不返回空 200。
- 端点映射与 SSE 格式化有单测；端到端用本地端口 + 桩 Agent 验证。

### 风险

- ASP.NET Core 引入后项目不再是"纯库"：新项目独立，不影响既有分层。
- 测试若真起 Kestrel 需占用端口：用 `127.0.0.1` + 端口 0，并在测试结束时关闭。

---

## 2. H2 —— 可观测导出（OTLP）

### 目标

把轨迹事件导出到标准的 OTLP 接收端，便于接入既有观测平台。

### 落点

新项目 `src/ReActAgent.OpenTelemetry`（实现层），提供 `OtlpTraceSink` 实现 `ITraceSink`。

### 改动清单

| 文件 | 内容 |
|---|---|
| `src/ReActAgent.OpenTelemetry/ReActAgent.OpenTelemetry.csproj` | 新项目，零第三方依赖 |
| `src/ReActAgent.OpenTelemetry/OtlpTraceOptions.cs` | 端点、协议头、超时、批量大小、启用开关 |
| `src/ReActAgent.OpenTelemetry/OtlpEventMapper.cs` | `TraceEvent` → OTLP span（纯映射，可单测） |
| `src/ReActAgent.OpenTelemetry/OtlpTraceSink.cs` | 批量 + 后台发送的 `ITraceSink` 实现 |
| `src/ReActAgent.OpenTelemetry/ServiceCollectionExtensions.cs` | 装配入口 |

### 验收

- 事件映射产出合法的 span 结构（traceId / spanId / 名称 / 时间戳 / 属性）。
- 批量攒够或超时即发送；发送失败只记日志，不影响 Agent 主流程。
- 映射与序列化有单测。

### 风险

- 手写 OTLP 只覆盖 **OTLP/HTTP + JSON** 的 span 导出，不覆盖 gRPC、metrics、logs；
  文档必须写明这一边界，避免被当作完整 OTel SDK。

---

## 3. I1 —— `web_search` 工具

### 目标

让 Agent 能检索外部资料，接口形态可配置（默认按 SearXNG 风格 JSON 接口）。

### 落点

`src/ReActAgent.Tools/BuiltIn/WebSearchTool.cs` + `ToolOptions` 新增 `Search` 配置段。

### 改动清单

| 文件 | 内容 |
|---|---|
| `src/ReActAgent.Tools/BuiltIn/WebSearchTool.cs` | 搜索工具：查询 → 结果列表 |
| `src/ReActAgent.Tools/BuiltIn/SearchResponseParser.cs` | 解析搜索接口返回的 JSON（可容忍多种字段名） |
| `src/ReActAgent.Tools/Options/ToolOptions.cs` | 新增 `SearchEndpoint`、`SearchApiKey`、`SearchMaxResults`、`SearchTimeoutSeconds` |
| `src/ReActAgent.Tools/Extensions/ServiceCollectionExtensions.cs` | 注册工具（默认关闭） |

### 验收

- 端点不在域名白名单内 → 拒绝；白名单为空 → 工具不注册。
- 返回条数按 `SearchMaxResults` 截断，响应体按上限截断。
- 解析器容忍 `results` / `data` 两种包裹与 `title/url/content` 字段缺失。

### 风险

- 搜索服务形态各异：只保证"可配置端点 + 容错解析"，不保证兼容所有厂商。

---

## 4. I2 —— `sql_query` 工具（只读）

### 目标

让 Agent 能以只读方式查询数据库，同时把"能连什么库"交给宿主决定。

### 落点

- Abstractions：端口 `ISqlQueryExecutor`（宿主提供实现或 ADO.NET 工厂）。
- Core：`AdoNetSqlQueryExecutor`（基于 `System.Data.Common`，零第三方包）。
- Tools：`SqlQueryTool`（参数校验 + 只读校验 + 结果格式化）。

### 改动清单

| 文件 | 内容 |
|---|---|
| `src/ReActAgent.Abstractions/ISqlQueryExecutor.cs` | 只读查询端口 |
| `src/ReActAgent.Core/Execution/AdoNetSqlQueryExecutor.cs` | ADO.NET 实现：只读事务 + 行数上限 |
| `src/ReActAgent.Core/Execution/SqlStatementGuard.cs` | 只读校验：只允许 `SELECT` / `WITH`，拒绝多语句与写入关键字 |
| `src/ReActAgent.Tools/BuiltIn/SqlQueryTool.cs` | 工具：接收 SQL → 结果表格文本 |
| `src/ReActAgent.Tools/Options/ToolOptions.cs` | 新增 `Sql` 配置段（连接串由宿主通过工厂注入，不写进配置默认值） |

### 验收

- 非 `SELECT` / `WITH` 开头的语句一律拒绝；含分号多语句一律拒绝。
- 查询在只读事务中执行，超出最大行数即截断。
- 没有配置执行器时工具不注册，模型看不到它。

### 风险

- 只读校验是词法级的：无法阻止"SELECT 调函数写库"这类绕过。
  因此必须依赖数据库侧的只读账号，这是文档要写清的前提。

---

## 5. I3 —— 长时任务工具语义

### 目标

让"耗时很久的命令/任务"以任务号的形式跨轮次完成，模型可以轮询进度。

### 落点

- Abstractions：`IJobRegistry`（任务注册表端口）、`JobInfo`、`JobStatus`、`ILongRunningTool`。
- Core：`InMemoryJobRegistry`、`BackgroundProcessJob`（后台进程任务）。
- Tools：`GetJobStatusTool`（轮询）、`ShellTool` 增加后台执行参数。

### 改动清单

| 文件 | 内容 |
|---|---|
| `src/ReActAgent.Abstractions/IJobRegistry.cs` | 任务注册表端口 |
| `src/ReActAgent.Abstractions/Models/JobInfo.cs` | 任务信息与状态 |
| `src/ReActAgent.Abstractions/ILongRunningTool.cs` | 可后台执行的工具接口 |
| `src/ReActAgent.Core/Execution/InMemoryJobRegistry.cs` | 内存实现 |
| `src/ReActAgent.Tools/BuiltIn/GetJobStatusTool.cs` | 轮询工具 |
| `src/ReActAgent.Tools/BuiltIn/ShellTool.cs` | 增加 `background` 参数：后台执行并返回任务号 |
| `src/ReActAgent.Core/Execution/ToolExecutor.cs` | 识别长时工具：登记任务并返回任务号观测 |

### 验收

- 后台任务返回任务号；轮询能看到"运行中 / 已完成 / 失败"与输出摘要。
- 任务号在会话内跨轮次可查（注册表为进程级）。
- 后台执行复用 Shell 的命令黑名单与允许列表。

### 风险

- 进程级注册表不跨进程：重启后任务号失效，文档写明。

---

## 6. 门禁（每个任务结束后）

```bash
dotnet build                            # 零警告
dotnet test                             # 全绿
dotnet format --verify-no-changes       # 格式合规
bash scripts/check-coverage.sh          # 覆盖率达标
bash scripts/check-secrets.sh           # 无密钥
```
