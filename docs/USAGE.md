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
| `/session <标识>` | 切换或创建会话（后续提问带上历史） |
| `/new` | 开启不带历史的新会话 |

## 4. 配置项

配置文件：`src/ReActAgent.Cli/appsettings.json`（也支持 `appsettings.{Environment}.json`）。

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
| `Temperature` | `0.2` | 采样温度 |
| `MaxTokens` | 空 | 单次回复上限 |
| `IncludeUsageInStream` | `true` | 流式末尾附带 token 用量 |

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
| `SystemPrompt` | 空 | 自定义系统提示词（覆盖默认模板） |
| `EnableSessionMemory` | `true` | 是否启用会话记忆 |
| `TaskTimeout` | `00:05:00` | 单次任务总时长上限 |

### Tracing 段

| 键 | 默认 | 说明 |
|---|---|---|
| `Console` | `true` | 是否把轨迹输出到控制台 |
| `JsonlPath` | 空 | JSONL 轨迹文件路径；留空表示不写文件，父目录会自动创建 |

开启 JSONL 后，同一条轨迹会同时输出到控制台与文件。文件每行一个 JSON 对象：

- 内容增量记录形如 `{"delta":"..."}`；
- 步骤记录形如 `{"iteration":0,"phase":4,"finalAnswer":"..."}`。

可直接用 `jq` 离线分析，例如提取最终答案：

```bash
jq -c 'select(.finalAnswer) | .finalAnswer' trace.jsonl
```

### Session 段

| 键 | 默认 | 说明 |
|---|---|---|
| `MaxSessions` | `1000` | 同时保留的会话数量上限，超出后淘汰最久未更新的会话 |
| `MaxMessagesPerSession` | `500` | 单会话消息条数上限，超出后丢弃最早的消息 |
| `TimeToLive` | `1.00:00:00` | 会话存活时长，超时后下次访问视为新会话；`00:00:00` 表示永不过期 |

> 会话存储默认是**进程内存**实现：会话只在同一个 CLI 进程内有效，
> 退出进程即丢失。交互模式用 `/session <标识>` 切换会话，
> 单次模式用 `--session <标识>` 指定。

### Tools 段

| 键 | 默认 | 说明 |
|---|---|---|
| `SandboxRoot` | `./.sandbox` | 文件工具根目录 |
| `AllowedHosts` | `[]` | HTTP 域名白名单（空 = 禁用 HTTP）；支持 `*.example.com` 子域通配 |
| `AllowedMethods` | `["GET","HEAD"]` | HTTP 允许的请求方法；写入类方法需显式放开，例如加上 `POST` |
| `EnableShellTool` | `false` | Shell 工具开关 |
| `MaxFileSizeBytes` | `1048576` | 单文件大小上限 |
| `HttpTimeoutSeconds` | `30` | HTTP 超时 |
| `MaxHttpResponseChars` | `20000` | HTTP 响应截断 |
| `ShellTimeoutSeconds` | `30` | Shell 超时 |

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
  "TimeoutSeconds": 30
}
```

或使用 HTTP 传输：

```json
{ "Name": "remote", "Transport": "http", "Url": "http://localhost:8931/mcp" }
```

MCP 工具统一命名为 `mcp__{服务器}__{工具}`，例如 `mcp__github__create_issue`。
某个服务器不可用时只记录告警并跳过，不影响主流程。

## 5. 内置工具清单

| 工具 | 参数 | 说明与约束 |
|---|---|---|
| `calculator` | `expression` | 算术求值，支持 `+ - * / % ^` 与括号；自实现解析器，不使用 `eval` |
| `current_time` | `timeZone?` | 当前时间，可指定 IANA 时区 |
| `read_file` | `path`, `maxChars?` | 读取沙箱内文件；越界路径被拒绝 |
| `write_file` | `path`, `content`, `append?` | 写入沙箱内文件；越界路径被拒绝 |
| `list_directory` | `path` | 列出沙箱内目录 |
| `http_request` | `url`, `method?`, `body?`, `headersJson?` | 仅白名单域名、仅 GET/HEAD |
| `run_shell` | `command` | **默认关闭**；命令黑名单；不过 shell，无管道与重定向 |

## 6. 接入不同的服务商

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

## 7. 作为库使用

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

services.AddReActAgent(options =>
{
    options.Mode = ReActMode.NativeToolCall;
    options.MaxIterations = 8;
});

var provider = services.BuildServiceProvider();
var agent = provider.GetRequiredService<IAgent>();

var result = await agent.RunAsync("帮我算一下 1+1");
Console.WriteLine(result.Content);
```

## 8. 排查

| 现象 | 排查方向 |
|---|---|
| `HTTP 401` | `OPENAI_API_KEY` 是否正确、是否有该模型权限 |
| `HTTP 404` | `OPENAI_BASE_URL` 是否包含 `/v1`、模型名是否存在 |
| `HTTP 429` | 触发限流；可调大 `RetryBaseDelay` 或降低 `MaxIterations` |
| 模型不调用工具 | 换用支持 function calling 的模型，或切 `--mode textual` |
| 工具报"超出沙箱范围" | 路径必须相对 `SandboxRoot`，不能包含 `..` |
| HTTP 工具被拒绝 | 目标域名需在 `Tools:AllowedHosts` 白名单内 |
| 迭代超限 | 调大 `MaxIterations`；或检查工具是否一直失败导致自我纠正循环 |
