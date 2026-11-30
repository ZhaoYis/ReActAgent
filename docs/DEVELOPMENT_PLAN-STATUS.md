# 开发进度与实现差异说明

> 记录 `docs/DEVELOPMENT_PLAN.md` 执行过程中**实际实现**与**原计划**的差异，
> 以及对应的取舍理由。

## 1. 里程碑完成情况

| 阶段 | 状态 | 说明 |
|---|---|---|
| M0 脚手架 | ✅ | 额外加入 `nuget.config`（规避全局多包源导致的 NU1507）、`tests/Directory.Build.props`（测试项目豁免 XML 文档强制） |
| M1 Abstractions | ✅ | 15 个领域模型 + 6 个端口接口 + 6 个异常类型 |
| M2 OpenAI 适配器 | ✅ | DTO、映射、HTTP、错误码映射 |
| M3 OpenAI 流式 | ✅ | SSE 解析器 + tool_call 分片聚合 |
| M4 Core 引擎 | ✅ | 循环、终止策略、工具执行器、重试策略、提示词 |
| M5 双模式推理策略 | ✅ | NativeToolCall / Textual + 三个文本解析器 |
| M6 工具层 | ✅ | 注册表、Schema 生成、6 个内置工具、符号链接防护 |
| M7 会话记忆与可观测 | ✅ | `InMemorySessionStore`（原子更新）、3 种 TraceSink |
| M8 CLI 与配置 | ✅ | REPL + 单次模式、DI 装配、ConsoleRenderer |
| M9 MCP | ✅ | stdio + http 双传输，JSON-RPC 2.0 自实现 |
| M10 测试 | ✅ | 107 个单元测试 + 3 个集成测试 |
| M11 文档 | ✅ | README / ARCHITECTURE / USAGE / AGENTS.md |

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
| 会话记忆仅内存 | `ISessionStore` 已抽象，替换实现即可持久化 |
| HTTP 工具仅 GET/HEAD | 防止对第三方产生不可逆副作用；放开需显式改代码 |
| Shell 工具不支持管道与重定向 | 刻意绕过 shell 解析以降低注入风险 |
| MCP HTTP 传输只取首个 SSE 事件 | 覆盖"一次请求一次响应"的常见用法；流式 MCP 工具未支持 |
| 集成测试需真实密钥 | 无密钥时 early-return 跳过，不会失败 |
