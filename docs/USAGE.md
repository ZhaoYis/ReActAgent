# 使用手册

## 1. 环境要求

- .NET SDK 10.0 或更高
- 一个 OpenAI 兼容的模型服务（OpenAI 官方、DeepSeek、Qwen、Kimi、Ollama、vLLM 等）

## 2. 快速开始

```bash
# 1. 配置凭据
export OPENAI_API_KEY=sk-xxxx
export OPENAI_BASE_URL=https://api.openai.com/v1
export OPENAI_MODEL=gpt-4o-mini

# 2. 单次提问
dotnet run --project src/ReActAgent.Cli -- --input "1+1 等于几"

# 3. 交互模式（多轮对话）
dotnet run --project src/ReActAgent.Cli
```

## 3. 命令行参数

```
用法：dotnet run --project src/ReActAgent.Cli -- [选项] [问题]

  -i, --input <文本>    单次提问；不提供则进入交互模式
  -s, --session <标识>  使用指定会话（自动带上历史上下文）
  -m, --mode <模式>    推理模式：native | textual | auto
      --model <名称>   模型名，覆盖配置文件
      --base-url <地址> 服务地址，覆盖配置文件
      --no-stream       关闭流式输出
      --list-tools      列出可用工具后退出
  -h, --help            显示帮助
```

### 交互模式指令

| 指令 | 作用 |
|---|---|
| `/exit` | 退出 |
| `/tools` | 列出当前可用工具 |
| `/sessions` | 列出全部会话 |
| `/session <标识>` | 切换或创建会话（后续提问带上历史） |
| `/session delete <标识>` | 删除会话 |
| `/new` | 开启不带历史的新会话 |
| `/grant <工具名>` | 允许当前会话直接调用该工具（跳过重复确认） |
| `/revoke <工具名>` | 撤销当前会话对该工具的授权 |

## 3.1 迁移提示（面向从旧版本升级的宿主）

| 旧写法 | 新写法 |
|---|---|
| `AddReActAgent(configureSessions: ...)` | `services.Configure<SessionOptions>(...)` |
| `AddReActAgent(configureHooks: ...)` | `services.Configure<AgentHooksOptions>(...)` |
| `AddReActAgent(configureExecution: ...)` | `services.Configure<ToolExecutionOptions>(...)` |
| `AddReActAgent(configurePricing: ...)` | `services.Configure<PricingOptions>(...)` |
| `AddReActAgent(configureApproval: ...)` | `services.Configure<ToolApprovalOptions>(...)` |
| `new ToolExecutionOptions { RequireApproval = ... }` | `new ToolApprovalOptions { RequireApproval = ... }` |
| `new ToolExecutionOptions { ApprovalTimeout = ... }` | `new ToolApprovalOptions { ApprovalTimeout = ... }` |

`AddReActAgent` 现在只接受一个 `Action<AgentOptions>`：其余选项类型由宿主用
`services.Configure<T>(...)` 配置，装配入口不再随配置类型增长而膨胀。

## 4. 配置项

配置文件：`src/ReActAgent.Cli/appsettings.json`（也支持 `appsettings.{Environment}.json`）。

> 下面各表的“默认”列指**配置项缺省时的取值**（代码里的默认值）。
> 本仓库自带的 `appsettings.json` 覆盖了其中几项：`Skills:Enabled=true`
> （只扫描随应用分发的 `./skills` 示例技能）、`Skills:Directories=["./skills"]`、
> `Soul:Path=soul/SOUL.md`（人设取自随应用分发的示例文件）、`Tracing:ShowTimeline=false`。
> 想体验完全缺省的行为，把这几项改回 `false` / `[]` / `true` / 空字符串即可。
>
> MCP 默认关闭且不预置任何服务器：接入第三方 MCP 服务等于把对方的工具
> 引入模型的可调用范围，属于需要显式确认的决定。

### 本地私有配置（不入库）

密钥**不要**写进 `appsettings.json`——该文件是入库文件，会随提交泄露。三种安全写法（优先级从高到低）：

| 方式 | 做法 | 适用场景 |
|---|---|---|
| 环境变量（推荐） | `export OPENAI_API_KEY=sk-xxxx` | CI、容器、临时试用 |
| 本地环境配置 | 新建 `src/ReActAgent.Cli/appsettings.Development.json`，写入 `OpenAI:ApiKey` 等字段 | 本机长期使用；该文件已被 `.gitignore` 排除，调试构建会自动加载 |
| 发行版配置 | 新建 `src/ReActAgent.Cli/appsettings.Production.json` | 私有部署，同样不入库 |

提交前可用 `bash scripts/check-secrets.sh` 扫描仓库中是否残留疑似密钥。

### OpenAI 段

| 键 | 默认 | 说明 |
|---|---|---|
| `BaseUrl` | `https://api.openai.com/v1` | 服务基础地址，需含 `/v1` |
| `ApiKey` | 空 | 留空则读 `OPENAI_API_KEY` 环境变量 |
| `Model` | `gpt-4o-mini` | 留空则读 `OPENAI_MODEL` |
| `TimeoutSeconds` | `120` | 单次请求超时 |
| `Temperature` | `0.2` | 采样温度；`Agent:Temperature` 非空时以那个为准 |
| `MaxTokens` | 空 | 单次回复上限；`Agent:MaxTokens` 非空时以那个为准 |
| `IncludeUsageInStream` | `true` | 流式末尾附带 token 用量 |
| `Fallbacks` | 空 | 备用模型列表（数组），按顺序在主模型不可用时接管；每项含 `BaseUrl`、`ApiKey`、`Model`。只有限流（429）与服务端错误（5xx）触发切换，鉴权与参数错误不切换 |

`Fallbacks` 的配置形态：

```json
{
  "OpenAI": {
    "BaseUrl": "https://api.openai.com/v1",
    "Model": "gpt-4o-mini",
    "Fallbacks": [
      { "BaseUrl": "https://api.deepseek.com/v1", "ApiKey": "", "Model": "deepseek-chat" }
    ]
  }
}
```

`ApiKey` 留空时沿用主配置的凭据。流式调用只有在**尚未产出任何分片**时才会切换——
已经输出的内容无法撤回。

### Agent 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Mode` | `NativeToolCall` | `NativeToolCall` / `Textual` / `Auto` |
| `MaxIterations` | `12` | ReAct 循环上限 |
| `MaxModelRetries` | `2` | 模型调用重试次数（仅 429/5xx 生效） |
| `RetryBaseDelay` | `00:00:01` | 重试基准延迟（指数退避 + 抖动） |
| `Stream` | `true` | 是否流式 |
| `ParallelToolCalls` | `true` | 同轮多工具并行 |
| `MaxConsecutiveErrors` | `3` | 连续工具错误达该次数即终止 |
| `ToolTimeout` | `00:00:30` | 单次工具调用超时 |
| `MaxToolOutputChars` | `4000` | 工具输出截断长度 |
| `Temperature` | 空 | 采样温度；留空则沿用 `OpenAI:Temperature`。本键优先于 OpenAI 段 |
| `MaxTokens` | 空 | 单次回复上限；留空则沿用 `OpenAI:MaxTokens`。本键优先于 OpenAI 段 |
| `AgentName` | 空 | 本 Agent 的执行体名称，写入轨迹记录（`agentName` 字段）以区分归属；留空表示不命名，既有轨迹文件与控制台输出的形态因此不变。子代理自动取自己的注册名 |
| `SystemPrompt` | 空 | 自定义系统提示词（覆盖默认模板） |
| `EnableSessionMemory` | `true` | 是否启用会话记忆 |
| `TaskTimeout` | `00:05:00` | 单次任务总时长上限 |
| `MaxContextChars` | `0` | 单次请求允许携带的最大上下文字符数；`0` 表示不裁剪。超限时按"回合"丢弃最早的历史，系统提示词与当前这一轮永不裁剪 |
| `MaxContextTokens` | `0` | 单次请求允许携带的最大上下文 token 数；`0` 表示不按 token 裁剪。token 口径比字符口径贴近服务端上限（英文约 4 字符折 1 token，中文约 1 字折 1 token），与 `MaxContextChars` 同时生效 |
| `EnablePlanning` | `false` | 开启"先计划再执行"：模型先写编号计划，再逐步推进 |
| `EnableReflection` | `false` | 开启最终答案自检：收敛前先复核一次，有问题则采用改进后的答案（多一次模型调用） |
| `BlockedInputKeywords` | 空 | 禁止出现在用户输入中的关键词清单；命中任意一个即拒绝本次任务，模型不会被调用。只做关键词匹配，不做语义理解 |
| `MaxOutputChars` | `0` | 最终答案允许的最大字符数；`0` 表示不限制。超限时任务以护栏拒绝结束，不会返回被截断的答案 |
| `ResponseFormatType` | 空 | 结构化输出类型：`json_object` 或 `json_schema`；留空表示不施加约束 |
| `ResponseFormatSchema` | 空 | `json_schema` 模式下的 JSON Schema 文本；解析失败时放弃该约束而不中断请求 |

### Soul 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `true` | 是否注入智能体灵魂；关闭时系统提示词不含身份信息 |
| `Path` | 空 | 灵魂文件路径（`SOUL.md`）；指向目录时读取目录下的 `SOUL.md` |
| `MaxFileBytes` | `65536` | 灵魂文件大小上限（字节） |

详见 [第 6 章 智能体灵魂](#6-智能体灵魂soul)。

### Tracing 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Console` | `true` | 是否把轨迹输出到控制台 |
| `ShowTimeline` | `true` | 任务结束后是否输出轨迹时间轴 |
| `JsonlPath` | 空 | JSONL 轨迹文件路径；留空表示不写文件，父目录会自动创建 |
| `IncludeContentDeltas` | `false` | 是否把流式内容增量写入文件（分片多，会显著放大文件体积） |
| `MaxEventChars` | `4000` | 单条记录中文本字段的最大字符数，超出部分截断并标注原始长度 |
| `RedactSecrets` | `true` | 写入前是否脱敏疑似密钥的内容 |

开启 JSONL 后，同一条轨迹会同时输出到控制台与文件。文件每行一个 JSON 对象，
公共字段为 `schemaVersion`、`seq`（同一文件内连续递增）、`timestamp`、`type`：

- 步骤记录形如 `{"schemaVersion":1,"seq":3,"timestamp":"...","type":"step.action","iteration":0,"toolName":"read_file"}`；
- 事件记录形如 `{"schemaVersion":1,"seq":7,"timestamp":"...","type":"tool.result","iteration":0,"name":"read_file","durationMs":12.5,"isError":false}`；
- 内容增量记录形如 `{"schemaVersion":1,"seq":9,"timestamp":"...","type":"content.delta","delta":"..."}`（默认不写）；
- 会话摘要记录形如 `{"schemaVersion":1,"seq":10,"timestamp":"...","type":"session.summary","name":"会话标识","summary":"..."}`，
  用于复核历史压缩是否丢失关键事实；带费用估算的事件额外含 `"estimatedCost"`（美元）。

`type` 的取值：`step.*`（步骤）、`turn.start` / `turn.end`（轮次）、`model.call` / `model.retry`（模型调用与重试）、
`tool.call` / `tool.result`（工具调用与结果，按 `toolCallId` 配对）、`content.delta`（内容增量）、`error`（结构化错误）。

#### 多代理的来源标注

配置了 `SubAgents` 时，子代理的轨迹与主代理进入**同一条流**，记录上带 `agentName` 字段标明来源：

```json
{"schemaVersion":1,"seq":12,"timestamp":"...","type":"model.call","iteration":0,"agentName":"researcher","name":"gpt-4o-mini"}
```

- `agentName` 为空表示未归属：主代理默认不命名，既有轨迹文件的形态因此完全不变；
- 工具调用与结果的配对键是（`agentName`，`toolCallId`）：主代理与子代理各自可能产生 `call_1`，
  只按调用标识配对会跨代理串台；
- 内容增量不参与归属——增量通道没有执行体标识，子代理的流式文本不转发给宿主；
- 子代理的 token 用量记在它自己的记录里，不计入主代理的 `AgentResult.Usage`。

按来源过滤：

```bash
jq -c 'select(.agentName == "researcher")' trace.jsonl
```

可直接用 `jq` 离线分析，例如提取最终答案：

```bash
jq -c 'select(.finalAnswer) | .finalAnswer' trace.jsonl
```

统计工具耗时（毫秒）：

```bash
jq -c 'select(.type == "tool.result") | {name, durationMs, isError}' trace.jsonl
```

### 控制台时间轴

任务结束后，控制台会按真实时间输出一张时间轴：模型调用区分"等待首字"（`░`）与"解码生成"（`█`），
工具执行按成功（`█`）与失败（`▒`）区分，重试以 `◆` 标记。每段下方给出图例（起止时刻、耗时、首字延迟）。
时长未知的片段显示为 `—`，不会用零代替。

### Session 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Storage` | `Memory` | 存储方式：`Memory`（内存）或 `FileSystem`（落盘，跨进程可续接） |
| `StoragePath` | `./.sessions` | 文件存储的根目录；会话文件名由会话标识的摘要派生，不直接使用标识拼路径 |
| `MaxSessionFileBytes` | `5242880` | 单个会话文件大小上限，超限时写入失败并报错，不静默丢历史 |
| `LockTimeout` | `00:00:10` | 等待其它进程释放同一会话锁的最长时间；耗尽后抛出存储异常 |
| `MaxSessions` | `1000` | 同时保留的会话数量上限，超出后淘汰最久未更新的会话 |
| `MaxMessagesPerSession` | `500` | 单会话消息条数上限，超出后丢弃最早的消息 |
| `TimeToLive` | `1.00:00:00` | 会话存活时长，超时后下次访问视为新会话；`00:00:00` 表示永不过期 |
| `SummarizeAfterMessages` | `0` | 消息条数超过该值时触发滚动摘要；`0` 表示关闭 |
| `KeepRecentMessages` | `20` | 滚动摘要时保留的最近消息条数下限（实际可能略多，压缩点必须落在回合边界上） |
| `MaxSummaryChars` | `2000` | 单条摘要文本的最大字符数 |
| `KeepOriginalMessages` | `false` | 压缩后是否保留被摘要的原始消息（便于复核摘要是否失真，代价是上下文体积回升） |

> 会话存储默认是**进程内存**实现：会话只在同一个 CLI 进程内有效，
> 退出进程即丢失。交互模式用 `/session <标识>` 切换会话，
> 单次模式用 `--session <标识>` 指定。
> 改成 `Storage: FileSystem` 后会话落盘，进程重启可续接；
> 落盘目录已被 `.gitignore` 排除，但其中含有对话内容，请自行管理其可见范围。
> 每个会话旁边还有一个零字节的 `.lock` 文件用于跨进程互斥：
> 它**不会随会话删除而移除**（删除会让并发进程各自建出不同的锁文件，互斥随之失效），
> 体积可忽略，介意时可手动清理。

### Approval 段

| 键 | 默认 | 说明 |
|---|---|---|
| `RequireApproval` | `true` | 是否要求有副作用的工具在执行前获得人工确认（默认拒绝比默认放行更安全） |
| `ApprovalTimeout` | `00:01:00` | 外部确认器的单次等待时长，超时按拒绝处理 |
| `SuspendForApproval` | `false` | 服务宿主缺少交互式确认器时，是否挂起会话并等待 HTTP 客户端决策 |

> 开启后，只有风险等级高于只读的工具才会触发确认；
> 未声明风险等级的工具按有副作用处理（宁可多问一次）。
> 库内默认确认器一律拒绝：审批能力缺失不等于默认放行。服务宿主可开启 `SuspendForApproval`，
> 此时危险工具先挂起并将工具名与参数返回给前端；只有带匹配交互 ID 的明确批准才会执行原调用。
> CLI 只在交互式终端注册控制台确认器；输入被重定向（管道、CI）时沿用拒绝实现。
> 确认过的工具可以用 `/grant <工具名>` 在当前会话内授权，之后不再重复询问。

### Hooks 段

| 键 | 默认 | 说明 |
|---|---|---|
| `FailClosed` | `false` | 钩子抛出异常时是否按"拒绝"处理 |

> 钩子由宿主实现：CLI 自身不安装任何钩子，因此这个开关在 CLI 里没有实际效果，
> 它只对自行注册 `IAgentHooks` 的库宿主生效。
> 默认放行是刻意的：宿主代码的缺陷不应让 Agent 完全不可用；
> 需要严格拦截的场景（例如工具执行前必须经过审批）可显式打开。

### Tools 段

| 键 | 默认 | 说明 |
|---|---|---|
| `SandboxRoot` | `./.sandbox` | 文件工具根目录 |
| `AllowedHosts` | `[]` | HTTP 域名白名单（空 = 禁用 HTTP）；支持 `*.example.com` 子域通配 |
| `AllowedMethods` | `["GET","HEAD"]` | HTTP 允许的请求方法；写入类方法需显式放开，例如加上 `POST` |
| `EnableShellTool` | `false` | Shell 工具开关 |
| `EnableAskUserTool` | `true` | 提问工具开关；关闭后模型不能主动向用户提问（不会挂起任务） |
| `MaxFileSizeBytes` | `1048576` | 单文件大小上限 |
| `HttpTimeoutSeconds` | `30` | HTTP 超时 |
| `MaxHttpResponseChars` | `20000` | HTTP 响应截断 |
| `ShellTimeoutSeconds` | `30` | Shell 超时 |
| `ShellCommandBlacklist` | `rm`、`rmdir`、`del`、`format`、`mkfs`、`shutdown`、`reboot`、`halt`、`dd`、`chown`、`chmod`、`kill`、`killall`、`mv`、`curl`、`wget`，以及 `sh`、`bash`、`zsh`、`dash`、`ksh`、`csh`、`tcsh`、`env`、`xargs`、`nohup`、`setsid`、`sudo`、`doas`、`timeout`、`nice`、`ionice`、`eval`、`exec` | 按命令名匹配的黑名单，命中即拒绝执行 |
| `ShellAllowedCommands` | `[]` | Shell 命令允许列表；非空时启用**允许列表模式**（详见下方说明） |

> **Shell 命令列表的配置语义**：这两个列表都是**追加**而不是替换——
> 配置里的条目会追加到默认清单之后，默认项永远生效，配置无法把默认黑名单删掉。
>
> **黑名单的能力边界**：黑名单只看命令名（不含目录），因此：
>
> - 解释器与启动器已默认拦截（`sh -c "rm -rf /"`、`env FOO=1 rm x`、`xargs rm` 都会被告名单拒绝）；
> - 但**参数层面的破坏性用法挡不住**，例如 `find -delete`、`sed -i`、`python -c "..."`；
> - 需要这类约束时改用**允许列表模式**：把 `ShellAllowedCommands` 配成非空，
>   此时只有名单内的命令名可以执行，黑名单让位于这份显式授权。
>
> ```jsonc
> "Tools": {
>   "EnableShellTool": true,
>   "ShellAllowedCommands": [ "ls", "cat", "grep", "echo" ]
> }
> ```
>
> 允许列表模式更严，但也意味着**只能做名单里那几件事**。
> Shell 工具本身默认关闭，且每次执行都需要人工确认，两道关卡都不能省。

### Pricing 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Prices` | `{}` | 模型 token 单价表，键为模型标识，值为 `InputPerMillion` / `OutputPerMillion`（美元/百万 token） |

> 内置表覆盖 `gpt-4o`、`gpt-4o-mini`、`gpt-4.1`、`gpt-4.1-mini`、`o3-mini`，
> 配置里的条目会覆盖同名内置项。查不到单价时不给出费用估算（而不是报 0）。
> 估算值不含阶梯价与缓存折扣，只用于量级判断。

### Mcp 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `false` | MCP 总开关 |
| `Servers[]` | `[]` | 服务器列表 |

每个服务器条目：

```json
{
  "Name": "github",
  "Transport": "stdio",
  "Command": "npx",
  "Arguments": ["-y", "@modelcontextprotocol/server-github"],
  "Environment": { "GITHUB_TOKEN": "..." },
  "TimeoutSeconds": 30,
  "WorkingDirectory": "/tmp"
}
```

或使用 HTTP 传输：

```json
{ "Name": "remote", "Transport": "http", "Url": "http://localhost:8931/mcp" }
```

`Transport` 可选值：

| 值 | 含义 |
|---|---|
| `stdio` | 启动子进程，通过其 stdin/stdout 通信 |
| `http` / `https` | 自动探测：优先 Streamable HTTP，服务端不支持时回退 SSE |
| `streamable-http` | 强制使用 Streamable HTTP |
| `sse` | 强制使用旧版 SSE |

`TimeoutSeconds` 只作用于**建立连接与完成握手**；
单次工具调用的超时由 Agent 侧的 `Agent:ToolTimeout` 控制（默认 30 秒）。

HTTP 传输还可配置附加请求头、会话恢复与 OAuth：

```json
{
  "Name": "remote",
  "Transport": "https",
  "Url": "https://mcp.example.com/mcp",
  "Headers": { "X-Tenant": "team-a" },
  "SessionId": "上次会话返回的会话标识",
  "OAuth": {
    "ClientId": "demo-client",
    "ClientSecretEnvironmentVariable": "MCP_CLIENT_SECRET",
    "RedirectUri": "http://localhost:8931/callback",
    "Scopes": [ "mcp:read" ]
  }
}
```

> OAuth 的授权服务器由 MCP 端点按协议自动发现，不在配置中指定；
> `RedirectUri` 必填（授权码需要回传到该地址换取令牌）。
> `ClientSecretEnvironmentVariable` 指向存放密钥的环境变量，
> 配置文件里只留变量名；环境变量缺失时才回退到 `ClientSecret`。
> 地址只允许 `http`/`https`；协议不受支持时该服务器会被跳过并记录告警。

MCP 工具统一命名为 `mcp__{服务器}__{工具}`，例如 `mcp__github__create_issue`。
某个服务器不可用时只记录告警并跳过，不影响主流程。

### SubAgents 段

配置可被主代理委派或转交的子代理（数组）。每项声明名称、职责说明与系统提示词；
子代理实例在首次被委派时才创建。

```json
{
  "SubAgents": [
    {
      "Name": "researcher",
      "Description": "负责联网检索与资料整理",
      "SystemPrompt": "你是一名资料研究员，只输出查证过的事实。"
    },
    {
      "Name": "reviewer",
      "Description": "负责审阅文本，指出问题"
    }
  ]
}
```

要点：

- **职责说明决定委派准确度**：它会拼进委派工具的描述，模型据此选择子代理。
- **委派只允许一层**：子代理的工具集合不含委派与转交工具，避免互相委派导致成本无界。
- **委派按有副作用处理**：每次调用都会触发人工确认，可用 `/grant delegate_to_agent` 对当前会话授权。
- **转交会切换当前对话的代理**：交互模式下转交后，后续输入都发给目标代理。
- **子代理继承主 Agent 的运行参数**：规划（`Agent:EnablePlanning`）、自检（`Agent:EnableReflection`）、
  上下文预算、结构化输出（`Agent:ResponseFormatType`）、关键词拦截（`Agent:BlockedInputKeywords`）、
  输出长度上限（`Agent:MaxOutputChars`）对子代理同样生效；
  子代理只单独覆盖 `SystemPrompt`（留空时沿用主 Agent 的提示词）。
  子代理同样**不拥有**委派与转交工具。
- **子代理的轨迹可查**：子代理的步骤与事件进入同一条轨迹流，带 `agentName` 标明来源；
  控制台上子代理的行带 `[名字]` 前缀。详见「Tracing 段」的「多代理的来源标注」。

### Search 配置（搜索工具）

`web_search` 默认不注册：需要同时配置端点与域名白名单。

| 键 | 默认 | 说明 |
|---|---|---|
| `SearchEndpoint` | 空 | 搜索服务地址；留空表示不启用搜索工具 |
| `SearchApiKey` | 空 | 访问凭据；留空表示无需鉴权 |
| `SearchApiKeyHeader` | `X-API-Key` | 携带凭据的请求头名称 |
| `SearchApiKeyPrefix` | 空 | 凭据前缀（如 `Bearer `） |
| `SearchMaxResults` | `5` | 单次最多返回的结果条数 |
| `SearchTimeoutSeconds` | `15` | 搜索请求超时 |

端点域名必须在 `Tools:AllowedHosts` 白名单内，否则请求被拒绝。
请求会带上 `q` 与 `format=json` 两个查询参数；解析器兼容 `results` / `data` 等常见包裹结构。

> **重定向逐跳校验**：搜索端点返回 3xx 时逐跳重新校验域名白名单，
> 跳数上限与 HTTP 工具一致，命中白名单外即拒绝——凭据不会被带到白名单外的站点。
> 该保证依赖客户端关闭了自动重定向：`Tools` 装配的默认客户端已关闭；
> 宿主若自行构造 `WebSearchTool` 并传入开启了自动重定向的客户端，
> 这层保证会失效（逐跳校验拦不住客户端内部的跳转）。

重定向由工具**逐跳校验**：每一跳都在发出请求之前重新检查域名白名单与协议，
白名单外的目标连一次请求都收不到——搜索凭据挂在请求头上，自动跟随重定向会让它被带到白名单之外。
超过 5 跳的重定向不再跟随，最后一个 3xx 响应按原样返回。

### 长时任务

`run_shell` 支持后台执行：加 `"background": true` 会立即返回任务号，
之后用 `get_job_status` 查询进度与结果。

| 工具 | 参数 | 说明 |
|---|---|---|
| `get_job_status` | `jobId` | 查询后台任务的状态与输出 |

### Skills 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `false` | 技能总开关；关闭时模型看不到任何技能，提示词也不变 |
| `Directories[]` | `[]` | 扫描目录列表；每个目录的直接子目录含 `SKILL.md` 即为一个技能包 |
| `AllowedSkills[]` | `[]` | 技能名白名单；为空表示全部启用 |
| `MaxSkills` | `50` | 最多启用的技能数，超出截断 |
| `MaxBodyChars` | `8000` | 单个技能正文的字符上限，超出截断 |
| `ExposeResources` | `false` | 是否开放技能附带资源的读取 |
| `MaxResourcesPerSkill` | `20` | 单个技能最多登记的资源文件数 |

**目录路径怎么解析**（配置里的相对路径常常扫不到技能，规则在这里）：

1. **绝对路径**直接使用；
2. **`~` 开头的路径**展开为用户主目录后按绝对路径处理（如 `~/.agents/skills`）。

3. **其它相对路径**从当前工作目录开始**逐级向上**查找：每一级父目录都试一次该相对路径，
   第一个真实存在的目录胜出；全部找不到时再试应用目录（`AppContext.BaseDirectory`）。

   逐级向上查找与 Git 定位仓库根、包管理器定位依赖目录的做法一致，
   因此 `"./skills"` 这类配置在仓库的任意子目录下都能命中。

> 示例：从 `<repo>/src/ReActAgent.Cli` 启动时，`./skills` 会依次尝试
> `<repo>/src/ReActAgent.Cli/skills` → `<repo>/src/skills` → `<repo>/skills`，
> 都不存在时再试应用目录 `<repo>/src/ReActAgent.Cli/bin/Debug/net10.0/skills`（命中——
> 示例技能随应用分发，见 §5.2）。

目录不存在时**不会静默跳过**，日志会给出尝试过的全部绝对路径：

```
warn: 技能目录 './skills' 不存在（已尝试：/tmp/skills；.../bin/Debug/net10.0/skills），已跳过。
```

> 提示：Debug 构建下 `appsettings.Development.json` 会**覆盖** `appsettings.json` 的同名配置段；
> 在其中把 `Skills:Enabled` 置为 `false`，会让 `appsettings.json` 里的技能配置整体失效。

## 5. 技能（Skill）

技能是一份写给模型看的**操作说明**：模型先在系统提示词里看到技能的名称与用途，
判断适用时再调用 `load_skill` 工具把正文读回来，然后按说明行动。

采用**渐进式披露**——提示词里只有元数据，正文按需加载，避免一次性把全部技能正文塞进上下文。

### 5.1 技能包格式

一个技能 = 一个目录 + `SKILL.md`：

```
my-skill/
├── SKILL.md          # 必需：frontmatter + 正文
├── references/       # 可选：附带资源
└── scripts/          # 可选：附带资源
```

`SKILL.md` 的 frontmatter 用 YAML 描述元数据：

```markdown
---
name: my-skill
description: 一句话说明这个技能什么时候用
---

# 我的技能

具体步骤写在这里……模型读到后按步骤执行。
```

- `name`：技能标识，全局唯一，必须提供；
- `description`：何时该用它，**必须提供**——它是模型选择技能的唯一依据；
- 其它键会被忽略。

### 5.2 启用技能

```jsonc
// appsettings.json（或 appsettings.Development.json）
{
  "Skills": {
    "Enabled": true,
    "Directories": ["./skills", "~/.agents/skills"]
  }
}
```

也可用环境变量临时开启（**列表要用索引语法**，直接写 JSON 数组不生效）：

```bash
export Skills__Enabled=true
export Skills__Directories__0=./skills
export Skills__Directories__1=$HOME/.agents/skills
```

启用后：

- 系统提示词末尾出现"可用技能"清单；
- 模型可调用 `load_skill(name=...)` 读取技能正文；
- `--list-tools` 中会多出 `load_skill` 工具。

仓库内提供了一个开箱示例：`samples/skills/demo-skill/`，
构建时随应用分发到输出目录的 `skills/demo-skill/`（仓库内只保留这一份原件）。

### 5.3 安全约束

> **技能正文等同于可执行代码。** 请只装载自己审阅过的技能。

| 约束 | 说明 |
|---|---|
| 默认关闭 | 未经审阅的外部内容不应直接进入模型上下文 |
| 只从显式目录加载 | 不会扫描系统其它位置 |
| `load_skill` 只接受技能名 | 不接受任意路径，无法借此读取任意文件 |
| 清单是符号链接即拒绝 | 否则模型能借"技能"读到任意文件 |
| 附带资源默认关闭 | 开启后仍要求相对路径、位于技能目录内、拒绝符号链接 |
| 名称去重与数量上限 | 避免重名歧义与提示词膨胀 |

### 5.4 已知限制

| 限制 | 说明 |
|---|---|
| 技能只是说明，没有独立执行入口 | 模型读到说明后仍需借助其它工具完成实际操作 |
| 扫描结果在进程内固定 | 启动后新增的技能需要重启进程才能生效 |
| 资源不自动执行 | 资源文件只会被读取，不会被执行 |
| 正文会进入会话历史 | 技能正文作为工具观测写入上下文，多轮对话中会持续占用 |

## 6. 智能体灵魂（Soul）

灵魂是智能体**跨轮次稳定不变**的自我设定，回答"你是谁、你以什么姿态说话"，
与"怎么做事"（ReAct 流程、工具、技能）正交——技能教一件事怎么做，灵魂决定始终是谁。

灵魂刻意保持为**一段自由文本**：不拆成"身份/性格/语气/准则"等固定字段，
写什么就是什么。**名字也写在这段正文里**——想把智能体叫「小王」，
改人设文件里的第一句即可，不需要额外的配置项。

注入后的系统提示词长这样：

```
你是「小艺」，一个严谨、可靠的通用智能助理。

性格严谨、直接、审慎、有条理；表达简洁克制，先给结论再给依据，不夸大，也不铺陈情绪词。

行为准则：
- 先给结论，再给依据；依据不足时明说，不用猜测填补空白。
- ……

你是一个具备工具调用能力的智能体。
【工作准则】
1. ……
```

> 灵魂是**系统级**配置：同一套配置下的所有会话共享同一份人设，不随会话变化。
> 已在进行中的会话不会因为改了配置而换人设——会话里保存的系统消息优先沿用。

### 6.1 Soul 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `true` | 灵魂总开关；关闭时系统提示词不含任何身份信息 |
| `Path` | 空 | 灵魂文件路径；指向目录时读取该目录下的 `SOUL.md` |
| `MaxFileBytes` | `65536` | 灵魂文件大小上限（字节），超出则拒绝装载 |

> 名字不单独配置：它写在人设正文里（"你是「小艺」。"），换名字改文件即可。
>
> 两个人设相关的长度限制分工不同：`MaxFileBytes` 管**读文件**（不把异常大的文件读进内存），
> 人设正文另有 2000 字符上限（进提示词前截断）。真正影响提示词长度的是后者。

**来源优先级**（只有一段正文，来源只有一个）：

```
Path 指向的文件  >  内置人设
```

文件缺失、超过大小上限或读取失败时，会记录告警并**回落到内置人设**，
不会让宿主启动失败：

```
warn: 人设文件装载失败（文件不存在（已尝试：/path/to/SOUL.md）），已回落到内置人设。
```

关闭灵魂（`Soul:Enabled=false`）后，系统提示词与引入灵魂之前完全一致。
此时 `Path` 指向的文件不会被读取——两个键相互独立，关掉总开关即可忽略文件配置。

### 6.2 灵魂文件（SOUL.md）

灵魂文件是一个普通文本文件，**内容整体作为人设正文使用，不做任何解析**——
写 Markdown、纯散文、清单都行：

```markdown
你是「小艺」，一个严谨、可靠的通用智能助理。

性格严谨、直接、审慎、有条理；表达简洁克制，先给结论再给依据，不夸大，也不铺陈情绪词。

行为准则：
- 先给结论，再给依据；依据不足时明说。
- 涉及风险或不可逆操作时，先说明影响，必要时请求确认。
```

> 文件的第一句通常就是自我介绍（"你是「小艺」。"）。
> 要换成别的名字与口吻，改这里就行，没有额外的配置项。

启用方式：

```jsonc
{
  "Soul": {
    "Enabled": true,
    "Path": "./soul/SOUL.md"
  }
}
```

**路径解析**（与 `Skills:Directories` 同一套规则）：

1. **绝对路径**直接使用；
2. **`~` 开头的路径**展开为用户主目录后按绝对路径处理；
3. **其它相对路径**从当前工作目录开始**逐级向上**查找，每一级父目录都试一次，
   第一个真实存在的文件胜出；全部找不到时再试应用目录。

指向目录时读取该目录下的 `SOUL.md`。

> 逐级向上查找与 Git 定位仓库根、包管理器定位依赖目录的做法一致，
> 因此 `"./soul/SOUL.md"` 这类配置在仓库的任意子目录下、甚至从其它目录启动时都能命中
> 随应用分发的示例文件。

> 仓库内有一份可直接参考的示例：`samples/soul/SOUL.md`，
构建时随应用分发到输出目录的 `soul/SOUL.md`（仓库内只保留这一份原件）。
> 想换个名字与口吻，直接改这个文件——名字写在正文里，没有单独的 `Soul:Name` 配置。
>
> 示例文件的内容与内置人设**完全相同**（同一段文字的两处定义：示例供复制修改，
> 内置保证没有文件时也有稳定风格）。两者必须同步修改，
> `SoulSampleConsistencyTests` 会在漂移时直接失败。

### 6.3 作为库使用

宿主可以注册自己的 `ISoulProvider` 替换默认实现：

```csharp
services.AddSingleton<ISoulProvider>(new SoulProvider(
    new SoulOptions { Path = "./soul/SOUL.md" }));
```

实现必须线程安全且幂等；返回 `null` 表示"当前没有灵魂"，
此时系统提示词与未启用灵魂时逐字节相同。

### 6.4 已知限制

| 限制 | 说明 |
|---|---|
| 会话内换人设不生效 | 会话里保存的系统消息优先沿用，改配置后需要新建会话 |
| 灵魂不支持会话级 | 当前只有系统级人设；按会话切换需要扩展 `ISoulProvider` 契约 |
| 灵魂内容不可信 | 来自配置或外部文件，渲染时按 2000 字符上限截断 |

## 7. 内置工具清单

| 工具 | 参数 | 说明与约束 |
|---|---|---|
| `calculator` | `expression` | 算术求值，支持 `+ - * / % ^` 与括号；自实现解析器，不使用 `eval` |
| `current_time` | `timeZone?` | 当前时间，可指定 IANA 时区 |
| `read_file` | `path`, `maxChars?` | 读取沙箱内文件；越界路径被拒绝 |
| `write_file` | `path`, `content`, `append?` | 写入沙箱内文件；越界路径被拒绝 |
| `list_directory` | `path` | 列出沙箱内目录 |
| `http_request` | `url`, `method?`, `body?`, `headersJson?` | 仅白名单域名、仅 GET/HEAD |
| `run_shell` | `command` | **默认关闭**；命令黑名单；不过 shell，无管道与重定向 |
| `load_skill` | `name`, `resource?` | 加载技能正文；仅在 `Skills:Enabled=true` 时注册；正文只在当前任务内有效 |
| `ask_user` | `question` | 向用户提问；任务挂起等待人工回答，由宿主通过 `ResumeAsync` 续跑；可用 `Tools:EnableAskUserTool=false` 关闭 |
| `delegate_to_agent` | `agent`, `task` | 把任务委派给子代理，返回其结论；仅在配置了 `SubAgents` 时注册；按有副作用处理（需确认） |
| `handoff_to_agent` | `target`, `message` | 把后续对话转交给子代理；仅在配置了 `SubAgents` 时注册 |
| `web_search` | `query` | 检索外部资料；仅在配置了 `Tools:SearchEndpoint` 且域名命中白名单时注册（见「Search 配置」） |
| `get_job_status` | `jobId` | 查询后台任务的状态与输出；仅在宿主提供 `IJobRegistry` 时注册（见「长时任务」） |

## 8. 接入不同的服务商

协议是 OpenAI 标准协议，因此多数服务只需改两个值：

```bash
# DeepSeek
export OPENAI_BASE_URL=https://api.deepseek.com/v1
export OPENAI_MODEL=deepseek-chat

# 通义千问
export OPENAI_BASE_URL=https://dashscope.aliyuncs.com/compatible-mode/v1
export OPENAI_MODEL=qwen-plus

# 本地 Ollama
export OPENAI_BASE_URL=http://localhost:11434/v1
export OPENAI_MODEL=qwen2.5:7b
export OPENAI_API_KEY=ollama
```

模型不支持 function calling 时，把模式切到 `textual`：

```bash
dotnet run --project src/ReActAgent.Cli -- --mode textual --input "你的问题"
```

## 9. 作为库使用

```csharp
using ReActAgent.Core.Extensions;
using ReActAgent.OpenAI.Extensions;
using ReActAgent.Tools.Extensions;

var services = new ServiceCollection();

services.AddOpenAiChatModel(options =>
{
    options.BaseUrl = "https://api.deepseek.com/v1";
    options.ApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
    options.Model = "deepseek-chat";
});

services.AddBuiltInTools(options => options.AllowedHosts.Add("api.example.com"));

// 可选：向量化。使用独立的配置类型 OpenAiEmbeddingOptions（配置段 Embedding），
// 与聊天模型的 OpenAiOptions 分开，避免两者互相覆盖模型名。
// 本项目只提供"文本 → 向量"，不含文档切分、向量存储与相似度检索。
// services.AddOpenAiEmbeddingModel(options =>
// {
//     options.BaseUrl = "https://api.openai.com/v1";
//     options.ApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
//     options.Model = "text-embedding-3-small";
// });

// 可选：装载技能。启用后模型能看到技能清单并可调用 load_skill 读取正文。
services.AddSkills(options =>
{
    options.Enabled = true;
    options.Directories.Add("./skills");
});

services.AddReActAgent(options =>
{
    options.Mode = ReActMode.NativeToolCall;
    options.MaxIterations = 8;
});

// 其余配置段用 Configure<T> 传入（注册顺序在后者生效）：
services.Configure<SessionOptions>(options => options.Storage = SessionStorageMode.FileSystem);
services.Configure<ToolApprovalOptions>(options => options.RequireApproval = false);

// 可选：定制智能体灵魂。默认已启用内置人设（名字“小艺”），
// 这里只是覆盖名字与正文；Path 可指向自己的 SOUL.md 文件。
services.Configure<SoulOptions>(options =>
{
    options.Path = "./soul/SOUL.md";
});

var provider = services.BuildServiceProvider();

// 智能体是请求作用域对象：显式开一个作用域，别在根容器上解析。
using var scope = provider.CreateScope();
var agent = scope.ServiceProvider.GetRequiredService<IAgent>();

var result = await agent.RunAsync("帮我算一下 1+1");
Console.WriteLine(result.Content);
```

### 9.1 扩展新的 Agent 范式

`ReActAgent.Core.AgentBase` 提供与推理范式无关的执行骨架：任务预算与会话读写、
消息装配、上下文裁剪、结果组装、轨迹发射、钩子通知与重试包装。
继承它并在其 `RunAsync` / `ResumeAsync` 中调用 `ExecuteTaskAsync` 即可：

```csharp
public sealed class MyAgent : AgentBase
{
    public MyAgent(AgentOptions options, IToolRegistry tools, IPromptBuilder promptBuilder)
        : base(options, tools, promptBuilder, new ExponentialBackoffRetryPolicy(2, TimeSpan.FromSeconds(1)))
    {
    }

    public override Task<AgentResult> RunAsync(string userInput, CancellationToken ct = default) =>
        ExecuteTaskAsync(sessionId: null, userInput, ExecuteAsync, ct);

    public override Task<AgentResult> ResumeAsync(string sessionId, string userInput, CancellationToken ct = default) =>
        ExecuteTaskAsync(sessionId, userInput, ExecuteAsync, ct);

    private Task<AgentResult> ExecuteAsync(AgentRunContext scope, CancellationToken ct)
    {
        AppendMessage(scope, ChatMessage.Assistant("示例答案"));
        return Task.FromResult(BuildResult("示例答案", [], null, 1, scope.SessionId, null));
    }
}
```

基类成员为 `protected`：范式实现只在自己的类里使用它们。

新增消息经基类的 `AppendMessage(scope, message)` 追加：
`scope.Messages` 对外只读，直接改动会破坏会话提交的切分点。

### 9.2 注册护栏

护栏分两侧：输入侧在模型调用之前判定，输出侧在最终答案交付之前判定。
命中任一侧，任务以 `GuardrailViolationException` 终止。

```csharp
services.AddSingleton<IInputGuardrail>(new KeywordInputGuardrail(["违禁词"]));
services.AddSingleton<IOutputGuardrail>(new LengthLimitOutputGuardrail(2000));
```

内置两种最小实现：`KeywordInputGuardrail`（关键词准入）与
`LengthLimitOutputGuardrail`（输出长度上限）。同一语义也可以直接用配置表达：

```json
{
  "Agent": {
    "BlockedInputKeywords": ["违禁词"],
    "MaxOutputChars": 2000
  }
}
```

输出侧护栏判定的是**脱敏后**的文本：最终答案里的疑似密钥会先被替换成
`***REDACTED***`，再交给护栏判定。

### 9.3 离线评测（MiniEval）

`tests/ReActAgent.Eval` 提供离线评测骨架：JSONL 数据集 → 跑批 → 打分 → 报告。
打分支持“最终答案包含指定文本”“最终答案精确相等”“工具调用序列一致”三类期望。

```bash
# 离线自检：用桩模型跑内置数据集，验证评测工具自身可用
dotnet run --project tests/ReActAgent.Eval -- selfcheck

# 用真实模型跑自己的数据集
OPENAI_API_KEY=... OPENAI_MODEL=gpt-4o-mini \
  dotnet run --project tests/ReActAgent.Eval -- run --dataset datasets/sample.jsonl
```

数据集每行一个 JSON 对象：

```json
{"id":"greet","input":"你好","expectContains":"你好"}
{"id":"echo","input":"回显测试","expectTools":["echo"],"expectContains":"回显测试"}
```

进程退出码：全部通过为 `0`，存在失败为 `1`，可直接接入 CI。

### 9.4 处理模型的反问（挂起与恢复）

模型在信息不足时可以调用 `ask_user` 提问。此时任务会**挂起**，
`AgentResult.State` 为 `AgentRunState.Suspended`，`AgentResult.PendingQuestion` 给出问题：

```csharp
var result = await agent.RunAsync("生成一份报告");

while (result.State == AgentRunState.Suspended)
{
    var answer = AskUser(result.PendingQuestion!);

    // 回答会作为那次工具调用的结果回填，推理从挂起点继续。
    result = await agent.ResumeAsync(result.SessionId!, answer);
}
```

要点：

- 挂起状态存在会话里，因此**必须带会话标识**；未绑定会话时 Agent 会自动补建一个会话并回传 `SessionId`。
- 回答必须经 `ResumeAsync` 传入，不能当作新一轮提问：会话里已有一条等待结果的工具调用。
- 宿主不处理挂起状态时，任务会停在等待输入的状态，会话无法继续。

### 9.5 多代理编排

两种协作方式：**委派**（问一句答一句）与**转交**（把后续对话整体交给对方），
两者都以"子代理是另一个 `IAgent`"为基础。

```csharp
services.AddSubAgents(sp =>
[
    new SubAgentRegistration(
        "researcher",
        "负责联网检索",
        provider => BuildResearcherAgent(provider)),
]);

// 委派与转交工具放进独立注册表，宿主再并入主 Agent 的工具集合。
services.AddSubAgentTools();
```

主代理调用 `delegate_to_agent` 时，子代理的结论作为观测回喂；
调用 `handoff_to_agent` 时，本轮立即结束，`AgentResult.HandoffTarget` 给出目标代理，
宿主把下一轮输入路由给它。

此外，Core 提供三种编排模式（`ReActAgent.Core.Workflows`）：

| 模式 | 行为 |
|---|---|
| `SequentialWorkflow` | 节点依次执行，后一个接收前一个的输出 |
| `ConcurrentWorkflow` | 节点同时执行，接收同一份输入，输出合并 |
| `ConditionalWorkflow` | 执行第一个满足条件的节点，可配兜底节点 |

```csharp
var workflow = new SequentialWorkflow(
[
    new WorkflowStep { Name = "search", Agent = searchAgent },
    new WorkflowStep { Name = "write", Agent = writeAgent },
]);

var result = await workflow.RunAsync("写一篇调研简报");
```

### 9.6 改写最终答案

`IAgentHooks.OnRewriteFinalAnswerAsync` 允许宿主在答案交付前改写它，
返回 `null` 表示拒绝交付（任务以 `GuardrailViolationException` 结束）：

```csharp
public sealed class RedactHooks : IAgentHooks
{
    // 其余钩子方法省略。

    public Task<string?> OnRewriteFinalAnswerAsync(string answer, CancellationToken ct = default) =>
        Task.FromResult<string?>(answer.Replace("内部代号", "对外名称"));
}
```

改写范围**只限最终答案这一条消息**：带工具调用的 assistant 消息与工具结果消息不可改写，
否则会破坏"每个工具调用都有对应结果"的配对关系。

## 9.6 服务化宿主（HTTP + SSE）

HTTP 接口集中在 `src/ReActAgent.HttpApi`（Controller + DTO + SSE + Swagger），
`src/ReActAgent.Hosting` 只做进程装配与启动。两者的边界：**API 层定义契约，宿主只回答
"用什么模型、什么工具、怎么启动"**。

模型、工具来源、记忆、护栏、轨迹与配置段绑定的装配集中在
`src/ReActAgent.Hosting.Shared`，由 CLI 与服务宿主**共用一份**——
两个宿主跑的是同一套 Agent 能力，装配只写一次，新增配置项不会漏绑。

```bash
OPENAI_API_KEY=... OPENAI_MODEL=gpt-4o-mini \
  dotnet run --project src/ReActAgent.Hosting
```

启动档（`Properties/launchSettings.json`）已固定监听 `http://localhost:5000`
并把运行环境设为 `Development`——本地直接启动即可用上 Swagger，无需再加环境变量。
需要换端口时追加 `--urls` 即可。

| 端点 | 说明 |
|---|---|
| `POST /chat` | 同步返回最终答案、迭代轮数、token 用量与估算费用 |
| `POST /chat/stream` | SSE 推送：`delta`（内容增量）、`event`（轨迹事件）、`done`（最终结果） |
| `GET /health` | 存活检查 |

请求体：

```json
{ "input": "你好", "sessionId": "可选的会话标识" }
```

提交用户决策时使用交互返回的标识和值：

```json
{ "sessionId": "会话标识", "interactionId": "交互标识", "decision": "approve" }
```

问题交互可用 `decision` 提交回答文本；选择交互提交服务端返回的选项 `value`；授权交互只接受 `approve` 或 `reject`。

要点：

- **每个请求一个 Agent 实例**：智能体注册为请求作用域，流式响应需要按请求隔离的轨迹输出目标，
  否则并发请求的事件会互相串台。
- **增量实时到达**：`delta` 帧在模型生成过程中逐片推送，不等整轮跑完；
  `Agent:Stream=false` 时没有 `delta`，只剩 `event` 与 `done`。
- **请求级出口**：轨迹出口分两层——全局出口（落盘等）与请求级出口（SSE）；
  请求级出口在请求开始时挂载、结束时摘除，摘除后不再向已关闭的通道写入。
- **子代理的轨迹也进 SSE**：主代理委派给子代理时，子代理的事件以 `event` 帧推送，
  帧里的 `agentName` 标明是哪个子代理；子代理的内容增量不推送（增量没有执行体标识，
  转发会与主代理的输出交错）。
- **SSE 增量不做密钥脱敏**：与重构前行为一致；需要脱敏的场景靠上游网关或提示词约束。
- **失败不返回空成功**：输入为空返回 400，模型调用失败返回 502；
  失败一律用 ProblemDetails 描述原因。
- **两条路径字段形态一致**：同步响应与 SSE 结束事件共用同一套序列化约定
  （camelCase、不写 null 字段、枚举按名称输出），同一份结果不会出现两种表示。
- **挂起状态会透出**：模型反问或工具授权时 `state` 为 `suspended`，响应包含 `pendingInteraction`；
  带 `sessionId`、`interactionId` 与 `decision` 再次调用可恢复。自由文本旧格式仍可通过 `input` 回答。

### 9.6.1 配置文件

| 文件 | 是否入库 | 说明 |
|---|---|---|
| `src/ReActAgent.Hosting/appsettings.json` | 是 | 基线配置：`OpenAI` / `Agent` / `Soul` / `Session` / `Approval` / `Hooks` / `Pricing` / `Tools` / `Skills` / `Mcp` / `Tracing` 各段 |
| `src/ReActAgent.Hosting/appsettings.Development.json` | 否（`.gitignore` 排除） | 本机私有覆盖：模型服务地址、密钥、MCP 服务器等 |

配置从**程序目录**读取（内容根固定为 `AppContext.BaseDirectory`），
因此从任意工作目录执行 `dotnet run --project src/ReActAgent.Hosting` 都能读到配置；
若沿用默认的内容根（当前工作目录），从仓库根启动时配置文件会被静默忽略。

优先级：`环境变量 > appsettings.{Environment}.json > appsettings.json`。
模型服务的三项配置可由环境变量覆盖：

| 环境变量 | 对应配置键 |
|---|---|
| `OPENAI_API_KEY` | `OpenAI:ApiKey`（配置文件里必须留空，密钥只从环境变量读取） |
| `OPENAI_BASE_URL` | `OpenAI:BaseUrl` |
| `OPENAI_MODEL` | `OpenAI:Model` |

`Agent` 段控制 ReAct 循环参数（`MaxIterations`、`Stream`、`TaskTimeout` 等）；
`Tools` 段控制文件与网络工具的沙箱范围与白名单，取值含义见第 4 章的 `Tools 段`；
`Mcp` / `Skills` 段接入外部工具来源，取值含义见第 4 章的对应小节。

服务宿主与演示宿主共用同一套配置段：**配置里写了什么，宿主就会装配什么**。
只有两处差异：宿主没有控制台渲染器（轨迹改由 SSE 通道与 `Tracing:JsonlPath` 承担），
也没有人工确认通道（见下方审批提示）。

> **审批提示**：服务宿主没有交互终端，`Approval:RequireApproval` 为 `true`（默认）时，
> 有副作用的工具调用会被直接拒绝——未声明风险等级的 MCP 工具也按有副作用处理。
> 启动日志会显式提示这一点。无人值守场景需把 `Approval:RequireApproval` 设为 `false`。

### 9.6.2 Swagger 文档

Swagger 由 `Swashbuckle.AspNetCore`（MIT）生成，**只在 Development 环境挂载**：
文档会暴露接口结构，非开发环境一律不提供——文档地址返回 404，而不是暴露一个空页面。

```bash
# 启动档已把环境设为 Development，直接启动即可
dotnet run --project src/ReActAgent.Hosting
```

| 地址 | 说明 |
|---|---|
| `http://localhost:5000/swagger` | Swagger UI |
| `http://localhost:5000/swagger/v1/swagger.json` | OpenAPI 文档 |

判定依据是运行环境，不是配置项：`ASPNETCORE_ENVIRONMENT=Development` 即开启，
其余环境一律不挂载（启动日志会说明未挂载的原因）。
若启动方式绕过了启动档（例如直接运行 `bin/Debug/net10.0/ReActAgent.Hosting`），
需自行带上环境变量：

```bash
ASPNETCORE_ENVIRONMENT=Development ./bin/Debug/net10.0/ReActAgent.Hosting
```

## 9.7 可观测导出（OTLP）

`src/ReActAgent.OpenTelemetry` 把轨迹事件按 **OTLP/HTTP + JSON** 协议发往观测后端。
刻意不引入 OpenTelemetry SDK：协议只用到本项目需要的一小段，手写可以避免为一处导出
拖入整套依赖树。

```csharp
services.AddOtlpTraceExport(options =>
{
    options.Enabled = true;
    options.Endpoint = "http://127.0.0.1:4318/v1/traces";
    options.Headers["Authorization"] = "Bearer ...";
});
```

| 键 | 默认 | 说明 |
|---|---|---|
| `Enabled` | `false` | 是否启用导出 |
| `Endpoint` | `http://127.0.0.1:4318/v1/traces` | OTLP 接收端 |
| `Headers` | 空 | 附加请求头（如鉴权） |
| `TimeoutSeconds` | `10` | 单次请求超时 |
| `BatchSize` | `64` | 攒够多少个跨度发送一次 |
| `FlushIntervalMs` | `5000` | 最长攒批时长 |
| `ServiceName` | `react-agent` | 写入资源的 `service.name` |

要点：

- **只覆盖 span 导出**：不含 metrics、logs 与 gRPC 传输。
- **导出失败不影响主流程**：失败只记日志。
- **以 `TurnStart` 划分轨迹**：并发执行时建议为每次执行使用独立的输出目标。
- **来源标注**：跨度带 `agent_name` 属性，值为产生该记录的 Agent 名；
  未命名时不写该属性。键名用下划线分隔，与同一属性字典里的其余键
  （`tool_call_id`、`duration_ms` 等）风格一致。

## 9.8 宿主自定义实现与作用域

### 先注册者胜出

端口一律用 `TryAdd` 登记：**宿主自行注册的实现优先**，宿主未注册时才落回默认实现。
每个端口最终只有一个描述符。

| 端口 | 宿主未注册时的默认实现 |
|---|---|
| `IChatModel` | 协议适配器（OpenAI 兼容协议，含故障转移） |
| `ITraceSink` | `CompositeTraceSink`（汇总 `ITraceSinkContributor`） |
| `IPromptBuilder` | `SkillAwarePromptBuilder`（在内置提示词前拼技能清单） |
| `IToolRegistry` | `CompositeToolRegistry`（汇总各工具来源） |

```csharp
// 宿主自己的模型客户端优先于协议适配器。
services.AddSingleton<IChatModel>(new MyChatModel());
services.AddReActAgent();
```

### 作用域清单

| 请求作用域 | 单例 |
|---|---|
| `IAgent`、`IRequestTraceSink` | `ITraceSink`、`IPromptBuilder`、`IChatModel` |
| `IToolExecutor`、`IToolCallGuard` | 内置工具注册表、技能工具注册表、MCP 来源 |
| `IToolRegistry`（装 `Hosting.Shared` 时为组合注册表） | 会话存储的底层实现、任务登记表 |
| `ISessionStore`、`ISessionStoreFactory` | `IAgentHooks`、`IConfirmationProvider`、`ICostEstimator` |
| `IToolGrantStore`、`IRetryPolicy` | `IReasoningStrategy`、`ITerminationStrategy` |
| `ISubAgentRegistry`、`SubAgentFactory`、委派与转交工具 | |

只装 `ReActAgent.Tools`（如离线评测）时，`IToolRegistry` 是单例的内置工具注册表——
作用域可以依赖单例，反之不行。

### 解析位置的规矩

请求作用域的服务要从作用域里解析：

```csharp
using var scope = provider.CreateScope();
var agent = scope.ServiceProvider.GetRequiredService<IAgent>();
```

在根容器上解析不会立刻报错（默认 `ValidateScopes = false`），但拿到的是被根容器
捕获的实例：它绑定的是根作用域的轨迹出口，而不是某次请求的出口。
生产环境应开 `ValidateScopes = true`：

```csharp
using var provider = services.BuildServiceProvider(new ServiceProviderOptions
{
    ValidateScopes = true,
    ValidateOnBuild = true,
});
```

## 10. 排查

| 现象 | 排查方向 |
|---|---|
| `HTTP 401` | `OPENAI_API_KEY` 是否正确、是否有该模型权限 |
| `HTTP 404` | `OPENAI_BASE_URL` 是否包含 `/v1`、模型名是否存在 |
| `HTTP 429` | 触发限流；可调大 `RetryBaseDelay` 或降低 `MaxIterations` |
| 模型不调用工具 | 换用支持 function calling 的模型，或切 `--mode textual` |
| 工具报"超出沙箱范围" | 路径必须相对 `SandboxRoot`，不能包含 `..` |
| HTTP 工具被拒绝 | 目标域名需在 `Tools:AllowedHosts` 白名单内 |
| 迭代超限 | 调大 `MaxIterations`；或检查工具是否一直失败导致自我纠正循环 |
| 模型提示"当前没有可用技能" | `Skills:Enabled` 是否为 true；目录下的子目录是否含 `SKILL.md` |
| 模型看不到 MCP 工具 | `Mcp:Enabled` 是否为 true；`Mcp:Servers` 是否为空；服务宿主还需确认进程环境已加载 `appsettings.Development.json` |
| 工具调用被拒绝（`tool_denied_by_approval`） | 服务宿主没有人工确认通道，把 `Approval:RequireApproval` 设为 `false`，或注册自己的 `IConfirmationProvider` |
| 技能没出现在提示词里 | 检查 `SKILL.md` 是否有 `name` 与 `description`，缺任一项会被跳过 |
| 环境变量配目录不生效 | 列表要用索引语法：`Skills__Directories__0=路径` |
