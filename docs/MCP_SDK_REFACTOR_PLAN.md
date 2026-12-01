---
description: "MCP 接入官方 SDK（ModelContextProtocol）的实施计划：任务分解、依赖顺序、门禁与验收。"
kind: "plan"
---

# MCP SDK 接入实施计划

## 目标

把 `ReActAgent.Mcp` 从**自实现 JSON-RPC 2.0** 改为**基于官方 MCP C# SDK**
（`modelcontextprotocol/csharp-sdk`，NuGet `ModelContextProtocol.Core` 2.4.0），
删除全部自实现协议代码，同时保持工具层与装配层的对外形状稳定。

## 决策记录

| # | 决策 | 理由 |
|---|---|---|
| 1 | 引入官方 SDK，修订 `AGENTS.md` 中"禁止引入任何 MCP SDK"的条款 | 用户明确要求；SDK 承担版本协商、会话管理、分页与重连，自实现无法持续跟进协议演进 |
| 2 | 采用**适配层方案**：保留 `McpClient` / `McpTool` / `McpToolRegistry` / `McpToolDescriptor` / `McpOptions` / `McpException` 的形状 | CLI、Abstractions、Core、Tools 零改动，改动面收敛在 `ReActAgent.Mcp` 内 |
| 3 | **彻底删除**自实现（`IMcpTransport`、`McpProtocol`、两个传输类及旧测试），不留回退开关 | 用户明确要求；双实现会让"到底走哪条路"成为长期困惑源 |
| 4 | 只引入 `ModelContextProtocol.Core`（不引入 `ModelContextProtocol` 主包） | 只需要客户端能力；主包会带入宿主与 DI 扩展，本项目用不上 |
| 5 | HTTP 传输**全量启用**：Streamable HTTP、SSE 自动回退、会话恢复、附加头、OAuth | SDK 的能力是本次替换的主要收益；OAuth 按配置显式开启 |
| 6 | 参数以 `JsonElement` 承载后交给 SDK | 避免 JSON→`object`→JSON 往返造成数值精度与转义变化 |
| 7 | 测试替身实现 SDK 的 `IClientTransport`/`ITransport` 协议消息层 | 不引入主包即可做高保真测试；真实握手与协议处理仍由 SDK 完成 |

## 依赖

- `ModelContextProtocol.Core` 2.4.0（Apache-2.0，net10.0 目标框架）
  - 传递依赖 `Microsoft.Extensions.AI.Abstractions 10.11.0`（net10.0 下无额外依赖）
  - 传递依赖 `Microsoft.Extensions.Logging.Abstractions ≥ 10.0.14`（仓库钉 10.0.15，兼容）

## 任务清单

| 编号 | 提交信息 | 范围 | 验收 |
|---|---|---|---|
| C1 | `docs(mcp): 制定 MCP SDK 接入的实施计划` | 本文档 | 计划可执行、含门禁与验收场景 |
| C2 | `build(mcp): 接入官方 MCP SDK 依赖并修订实现层依赖规范` | `AGENTS.md`、`Directory.Packages.props`、`ReActAgent.Mcp.csproj` | 规范条款与依赖一致；还原零警告（无 NU1605/NU1608） |
| C3 | `feat(mcp): 新增 SDK 传输工厂与结果内容提取` | `McpTransportFactory`、`McpContentExtractor`、`McpOptions`（含 OAuth/附加头/工作目录） | 传输映射与内容提取规则有单测覆盖 |
| C4 | `feat(mcp): MCP 客户端改用官方 SDK` | `McpClient` 重写、`McpToolRegistryFactory`、`McpToolRegistry` 接线 | 握手/列工具/调工具/错误/参数保真均有测试 |
| C5 | `refactor(mcp): 移除自实现的 JSON-RPC 与传输层` | 删除 `IMcpTransport`、`McpProtocol`、两个传输类、旧测试；更新集成测试 | 仓库中不再存在自实现 JSON-RPC 代码 |
| C6 | `docs(mcp): 同步架构、使用与进度文档` | `ARCHITECTURE`/`USAGE`/`DEVELOPMENT_PLAN`/`STATUS`/`README` | 与实现一致，含迁移说明与 SDK 版本 |

## 执行顺序与依赖

```
C1 → C2 → C3 → C4 → C5 → C6
```

- C3 必须先于 C4：C4 的客户端依赖 C3 提供的传输工厂与内容提取。
- C5 依赖 C4：旧实现被替换后才可安全删除。

## 每步门禁

1. `dotnet build` 零警告。
2. `dotnet test` 全绿（新增行为必须有对应测试）。
3. `dotnet format --verify-no-changes` 通过。
4. `bash scripts/check-coverage.sh`：Mcp 项目覆盖率不低于 60%。
5. `bash scripts/check-secrets.sh`：未发现疑似密钥。

## 验收场景

| 场景 | 预期 |
|---|---|
| stdio 服务器 | 通过 `StdioClientTransport` 连接并发现工具；子进程随注册表释放而结束 |
| HTTP 服务器 | 默认 `AutoDetect`：优先 Streamable HTTP，服务端不支持时回退 SSE |
| 显式 SSE / Streamable HTTP | `Transport` 配置为 `sse` / `streamable-http` 时按指定模式连接 |
| 附加头与 OAuth | 配置的 `Headers` 与 `OAuth` 生效于 HTTP 传输 |
| 工具调用失败 | 服务端 `isError` 的结果转为 `McpException` → 错误观测回喂模型 |
| 非文本内容 | 图片/音频/嵌入资源以占位说明呈现，不丢失也不产生乱码 |
| 参数保真 | 大整数与特殊字符参数原样送达服务端 |
| 服务器不可用 | 只告警并跳过该服务器，不影响其它服务器与主流程 |

## 风险与对策

| 风险 | 对策 |
|---|---|
| 规范冲突（`AGENTS.md` 禁止 MCP SDK） | C2 先修订规范并记录原因，再引入依赖 |
| 公共 API 变化（`McpClient` 构造参数） | 仅 `McpClient` 构造与 `IMcpTransport` 移除两处，文档写明迁移方式 |
| 协议版本协商导致老服务端不兼容 | SDK 自带回退机制；集成测试用真实服务器验证 |
| 参数 JSON 往返失真 | 值用 `JsonElement` 承载，禁止反序列化为 `double`/`long` |
| 依赖树扩大 | 只引 Core 包；还原后确认无降级告警 |
| 覆盖率下滑 | 每个新增类型配套单测；Mcp 阈值 60% 保持不变 |

## 评审整改记录

本次改动经双轴评审（Standards / Spec），整改如下：

| # | 来源 | 问题 | 整改 |
|---|---|---|---|
| 1 | Standards | `docs/ARCHITECTURE.md` 新增小节插在端口表中间，三行表格脱表 | 小节整体移到表格之后，表格恢复完整 |
| 2 | Standards | `REVIEW.md` / `docs/REVIEW_CHECKLIST.md` 仍写"不引入 MCP SDK"，与新规范矛盾 | 改为"只允许官方 `ModelContextProtocol` SDK" |
| 3 | Standards | 新增代码的 XML Doc 使用 `<b>` HTML 标签 | 全部改为普通句式（并顺带清理 Mcp 包的既有写法） |
| 4 | Standards | 一个文件放多个顶级类型 | 拆为 `IMcpTransportFactory` / `SdkMcpTransportFactory` / `McpTransportMode` / `McpOAuthOptions` |
| 5 | Standards | 空字典构造重复三处；异常映射形状重复 | 抽出 `EmptyArguments()`，统一异常映射入口 |
| 6 | Standards | 传输方式用裸字符串 switch | 引入 `McpTransportMode` 枚举 |
| 7 | Standards | `McpToolRegistryFactory` 只是转发、扩展点不可插拔 | 公开 `IMcpClientFactory` / `SdkMcpClientFactory`，对外暴露可插拔的客户端创建入口，且不外泄 SDK 类型 |
| 8 | Standards | 释放信号量与并发初始化存在竞态 | 不再释放信号量（无句柄需要释放） |
| 9 | Spec | 未校验 URL 协议，非 http(s) 会抛裸 `ArgumentException` 并中断主流程 | 传输映射校验协议，统一转 `McpException` |
| 10 | Spec | `TimeoutSeconds` 语义与实现不符 | 明确为"连接与握手超时"，并映射到 SDK 的 `InitializationTimeout`；单次调用超时归 `Agent:ToolTimeout` |
| 11 | Spec | 传输映射缺少断言 | 补齐模式、附加头、OAuth、会话标识、协议校验的断言 |
| 12 | Spec | "会话恢复"只写在文档里没有入口 | 新增 `McpServerOptions.SessionId` → SDK `KnownSessionId` |
| 13 | Spec | SDK 初始化超时抛 `TimeoutException` 未归一 | 统一映射为 `McpException` |
| 14 | Spec | `ClientSecret` 只能写在配置文件 | 新增 `ClientSecretEnvironmentVariable`，优先从环境变量读取 |
| 15 | Spec | 注册表释放路径缺少断言 | 补充"注册表释放后底层传输一并释放"的断言 |
