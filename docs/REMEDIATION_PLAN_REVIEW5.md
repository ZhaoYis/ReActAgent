# 第五轮整改计划

> 输入：全项目走查（构建 / 测试 / 覆盖率 / 格式 / 资产入库 / 协议 / 并发 / 安全 / 文档一致性）
> 的结论，范围覆盖实现层、工具层、CLI 装配层、测试层与文档层。
> 本计划只列**要改什么、怎么改、怎么验证**，不含实现代码。
>
> 与前四轮不同，本轮的问题多数不是"写错了"，而是"后续演进时没跟上"：
> 新增配置项没被接线、新增工具没进清单、新增枚举成员没进映射表。

## 0. 任务清单

| 序 | 任务 | 类别 | 影响面 | 状态 |
|---|---|---|---|---|
| R1 | 评测数据集被 `.gitignore` 误排除，仓库里根本没有它 | 资产损坏 | 验收清单第 10 条在全新克隆上必然失败 | ✅ |
| R2 | `TerminationReason.Handoff` 没有对外标识，被记成 `none` | 数据损坏 | 轨迹与终止钩子无法区分"转交" | ✅ |
| R3 | Shell 后台执行先等退出再读管道，输出量大时死锁 | 并发正确性 | 后台任务永远停在运行中 | ✅ |
| R4 | 文档与实现不一致（工具清单 / 测试数量 / 技能默认状态） | 文档一致性 | 读者按文档找不到已实现的能力 | ✅ |
| R5 | 域名白名单匹配逻辑在两个工具里各写一份 | 重构 | 规则漂移的根源 | ✅ |
| R6 | `web_search` 自动跟随重定向，绕过域名白名单 | 安全 | 搜索凭据可能被带到白名单外的站点 | ✅ |
| R7 | 子代理不继承主 Agent 的规划 / 反思 / 护栏 / 结构化输出 | 配置失效 | 用户配了开关，子代理静默不生效 | ✅ |
| R8 | 转交路径不提交会话，转交那一轮在历史里消失 | 数据一致性 | 子代理接手后看到的历史缺一轮 | ✅ |
| R9 | `Hooks:FailClosed` 配置段从未被绑定 | 配置失效 | 配置项存在但无处生效 | ✅ |
| R10 | Shell 后台任务登记失败时进程泄漏 | 健壮性 | 残留孤儿进程 | ✅ |
| R11 | 默认黑名单缺 `eval` / `exec`，与优化计划记载不一致 | 文档一致性 | 计划与实现对不上 | ✅ |
| R12 | 测试用例改动进程级当前目录，与并行用例相互干扰 | 测试稳定性 | 偶发失败，根因在用例而非业务代码 | ✅ |
| R13 | 历史计划文档里的文件路径已随重构迁移 | 文档一致性 | 读者按路径找不到文件 | ✅ |

## 1. R1 评测数据集未入库

**问题**：`.gitignore` 用 `*.jsonl` 排除运行时轨迹文件，连带把
`tests/ReActAgent.Eval/datasets/sample.jsonl` 排除在外。但 `ReActAgent.Eval.csproj`
声明了 `CopyToOutputDirectory`，`Program.cs` 也从输出目录读它——文件却从未入库。

**实测**：把文件移走 → `dotnet run --project tests/ReActAgent.Eval -- selfcheck`
输出"内置数据集缺失"并以退出码 1 结束。

**改动**

- `.gitignore`：在 `*.jsonl` 之后加例外 `!tests/ReActAgent.Eval/datasets/*.jsonl`；
- 把 `tests/ReActAgent.Eval/datasets/sample.jsonl` 纳入版本控制。

**验收**：全新克隆后 `selfcheck` 退出码为 0，3 条样例用例全 PASS。

## 2. R2 转交终止原因丢失

**问题**：`TerminationReason` 有 `Handoff = 5`，但 `TerminationReasonExtensions.ToWireName`
的 switch 没有该分支，末尾的 `_ => "none"` 把它吞掉。

**改动**

- `src/ReActAgent.Core/Termination/TerminationReasonExtensions.cs`：
  补 `TerminationReason.Handoff => "handoff"`，并显式列出 `None`；
- 补两条回归用例：逐成员映射断言；"新增成员必须有独立标识"断言。

**验收**：`dotnet build` 通过；新增用例全绿。

## 3. R3 Shell 后台执行管道死锁

**问题**：`ShellTool.CompleteBackgroundJobAsync` 先 `WaitForExitAsync()` 再读 stdout/stderr。
管道缓冲区有限（通常 64KB），子进程写满后阻塞在写上永不退出，
后台任务因此永远停在 `Running`。前台路径的写法是正确的（先启动读取任务再等待），
两条路径不一致本身就是信号。

**改动**：`src/ReActAgent.Tools/BuiltIn/ShellTool.cs` → 与前台路径对齐，
先启动两个 `ReadToEndAsync` 任务，再等待进程退出。

**验收**：新增回归用例"输出量超过管道缓冲区，任务仍能完成"；
改动前失败、改动后通过。

## 4. R4 文档一致性

**改动**

- `docs/USAGE.md` §7「内置工具清单」补 `web_search` / `sql_query` / `get_job_status`
  三行，并标注各自的注册条件；
- `docs/DEVELOPMENT_PLAN-STATUS.md` M10 行的单元测试数量改为实际值；
- 同文件技能小节的"默认状态"补一句：仓库自带的 `appsettings.json` 把它置为 `true`。

**验收**：纯文档变更，无需新增用例。

## 5. R5 抽取域名白名单匹配

**问题**：`HttpTool.IsHostAllowed` 与 `WebSearchTool.IsHostAllowed` 是两份几乎相同的实现
（精确域名 + `*.` 子域通配）。两份实现迟早会漂移，而白名单是安全边界，漂移即漏洞。

**改动**：新增 `src/ReActAgent.Tools/HostAllowlist.cs`（`internal static`），
提供 `IsAllowed(IReadOnlyList<string> patterns, string host)`；
两个工具改为调用它，删除各自的私有实现。

**不变**：匹配语义（大小写不敏感、`*.` 通配、空模式跳过、白名单为空即全部拒绝）完全一致。

**验收**：既有用例全绿；新增一条针对共享助手的用例，固定"空白名单拒绝一切"。

## 6. R6 `web_search` 重定向绕过白名单

**问题**：`AddBuiltInTools` 给 `WebSearchTool` 注册的是 `new HttpClient { ... }`，
其 `AllowAutoRedirect` 默认为 `true`。`HttpTool` 则专门用禁自动重定向的 handler
并逐跳重新校验域名、协议与方法（其注释明确写了"自动跟随会让白名单内的站点
把请求引到白名单之外"）。搜索工具没有这层保护：白名单内的端点一旦 302 到白名单外，
`X-API-Key` 头会被一并带过去。

**改动**

- `WebSearchTool`：改为手动跟随重定向，每一跳重新校验域名白名单；
  跳数上限与 `HttpTool` 一致；命中白名单外即拒绝并抛出 `ToolExecutionException`；
- `AddBuiltInTools`：给搜索工具注入禁自动重定向的客户端；
- 类注释补上"逐跳校验"的能力边界，与 `HttpTool` 对齐。

**不变**：搜索端点、参数与解析格式都不变；只增加重定向的逐跳校验。

**验收**：新增用例——搜索端点 302 到白名单外主机时请求被拒绝，且凭据头不出现在
发往白名单外主机的请求上。

## 7. R7 子代理继承主 Agent 配置

**问题**：`ReActAgent.Cli` 的 `CreateSubAgent` 手工逐字段复制 `AgentOptions`，
新加的字段没有跟着复制：`EnablePlanning`、`EnableReflection`、`MaxOutputChars`、
`BlockedInputKeywords`、`ResponseFormatType`、`ResponseFormatSchema` 全部丢失。
同时子代理没有装配护栏、钩子与费用估算器。

**改动**

- `src/ReActAgent.Core/AgentOptions.cs`：新增 `Clone()`，返回逐字段复制的副本
  （集合字段复制内容而非引用），并补 XML 文档；
- `src/ReActAgent.Cli/Program.cs`：`CreateSubAgent` 改为
  `var options = agentOptions.Clone();` 再覆盖 `SystemPrompt`，
  不再逐字段手抄——新增字段从此自动继承；
- `src/ReActAgent.Cli/Program.cs`：为子代理装配与主 Agent 同源的护栏
  （关键词拦截、输出长度上限）、钩子与费用估算器。

**不变**：子代理仍然**不拥有**委派与转交工具（只允许一层委派）；
子代理的工具集合与主 Agent 保持一致。

**验收**：新增用例——主 Agent 开启规划 / 输出长度上限后，子代理的运行参数与之相同。

## 8. R8 终止路径补会话提交

**问题**：两条终止路径直接返回，没有调用 `CommitSessionAsync`：

- 转交分支：助手消息与工具结果已回填进内存上下文，却没有落进会话存储，
  转交那一轮在会话历史里凭空消失，子代理接手后看到的历史缺一轮；
- 迭代上限分支：以 `MaxIterationsExceededException` 收敛时同样没有提交，
  用户这一轮的输入与中间过程一并丢失。

**改动**：`src/ReActAgent.Core/ReActAgent.cs` → 两条路径在结束前提交会话。

**约束**：观测已成对回填（助手工具调用 + 工具结果），提交不会破坏协议配对关系；
没有会话时 `CommitSessionAsync` 本就空转，不改变"无会话即无记忆"的语义。

**验收**：新增两条用例——发生转交后会话里能查到助手消息与对应的工具结果消息；
迭代超限后会话里能查到用户输入与已产生的工具消息。两条用例在改动前均失败。

## 9. R9 `Hooks` 配置段绑定

**问题**：`AgentHooksOptions` 定义了 `SectionName = "Hooks"`，Core 注册了
`services.AddOptions<AgentHooksOptions>()`，但没有任何地方绑定配置源；
CLI 的 `Program.cs` 也没绑。这一段配置因此永远取默认值。

**改动**

- `src/ReActAgent.Cli/Program.cs`：绑定 `Hooks` 段；
- `docs/USAGE.md`：补 `Hooks` 段配置表，并写明 CLI 自身不安装钩子实现，
  该开关只对自行注册 `IAgentHooks` 的库宿主生效。

**验收**：新增用例——配置 `Hooks:FailClosed=true` 后，
`IOptions<AgentHooksOptions>` 的值为 `true`。

## 10. R10 后台任务登记失败时回收进程

**问题**：`ShellTool.StartBackgroundAsync` 先 `process.Start()` 再登记任务。
登记抛异常时，进程既不会被终止也不会被释放，成为孤儿进程。

**改动**：`src/ReActAgent.Tools/BuiltIn/ShellTool.cs` → 登记失败时终止进程、
释放资源，并把异常转成 `ToolExecutionException`。

**验收**：新增用例——登记表登记失败时抛出工具执行异常，且进程已被终止。

## 11. R11 默认黑名单补齐

**问题**：`docs/OPTIMIZATION_PLAN.md` T2 写明默认黑名单补充 `eval`、`exec`，
实际 `ToolOptions.ShellCommandBlacklist` 里没有这两项。

**改动**：二选一——本轮选择**补进实现**，让代码与计划记载一致。
两者都是 shell 内建、并非可独立启动的可执行文件，补入不改变实际拦截效果，
只是让"黑名单覆盖了解释器与启动器"这句话成立。

**验收**：`ShellToolTests` 补一条——`eval` 与 `exec` 命中黑名单。

## 12. R12 测试用例的进程级副作用

**问题**：`SkillDirectoryResolverTests` 用 `Directory.SetCurrentDirectory` 改进程级当前目录。
xUnit 默认并行执行测试类，于是这个用例与其它用例并发时，
后者读到的当前目录会被改掉——`HostingEndpointTests` 用
`WebApplication.CreateBuilder()`（内容根默认取当前目录），因此偶发失败。

**改动**

- `tests/ReActAgent.Tests/Hosting/HostingEndpointTests.cs`：
  `WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory })`，
  固定内容根，不再依赖当前目录；
- `tests/ReActAgent.Tests/Tools/SkillDirectoryResolverTests.cs`：
  改用 `SkillDirectoryResolver.TryResolve` 的显式起点目录重载
  （该重载本就为此而设），不再改进程级当前目录。

**验收**：全量测试连跑 10 次无失败；全仓库不再有改动进程级当前目录的用例。

## 13. R13 计划文档的路径快照说明

**问题**：`docs/IMPLEMENTATION_PLAN_CURRENT_SCOPE.md`、`docs/REMEDIATION_PLAN.md`、
`docs/REMAINING_ITEMS_PLAN.md` 里引用的若干文件路径已随重构迁移
（如 `Core/Observability/TraceEvent.cs` → `Abstractions/Models/TraceEvent.cs`）。

**改动**：**不改历史计划文档本身**——它们是整改过程的审计证据，
改写会破坏追溯链。改为在 `docs/DEVELOPMENT_PLAN-STATUS.md` 的历史评审记录索引处
补一句说明：计划文档中的路径为当时快照。

**验收**：纯文档变更。

## 14. 门禁（每项完成后执行）

```bash
dotnet build                            # 0 警告 0 错误
dotnet test                             # 全绿
dotnet format --verify-no-changes       # 格式合规
bash scripts/check-coverage.sh          # 覆盖率达标
bash scripts/check-secrets.sh           # 无密钥
```

提交遵循 AGENTS.md §10：一项任务一个提交，Conventional Commits。

## 15. 实施记录

| 序 | 提交 |
|---|---|
| R1 | `fix(eval): 评测数据集纳入版本控制` |
| R2 | `fix(core): 补齐转交的终止原因对外标识` |
| R3 | `fix(tools): 修复 Shell 后台执行的管道死锁` |
| R4 | `docs: 补齐工具清单并更正过期的进度数据` |
| R5 | `refactor(tools): 抽取域名白名单匹配到共享助手` |
| R6 | `fix(tools): 搜索工具逐跳校验重定向的域名白名单` |
| R7 | `feat(core): 子代理继承主 Agent 的运行参数与护栏` |
| R8 | `fix(core): 转交与迭代超限两条终止路径补齐会话提交` |
| R9 | `fix(cli): 绑定此前从未生效的 Hooks 配置段` |
| R10 | `fix(tools): 后台任务登记失败时回收已启动的进程` |
| R11 | `fix(tools): 默认黑名单补齐 eval 与 exec` |
| R12 | `test: 去掉用例对进程级当前目录的依赖` |
| R13 | `docs: 记录第五轮整改的执行结果`（本节与状态文档 §22） |

### 遗留（本轮未做，需单独决策）

| 项 | 说明 |
|---|---|
| 子代理的轨迹不落盘 | `TraceEvent` / `AgentStep` 没有"来源代理"字段，子代理事件与主代理事件无法区分，因此子代理暂不接入轨迹输出。**已出方案**：[TRACE_SOURCE_PLAN.md](TRACE_SOURCE_PLAN.md)（需给轨迹模型加判别字段，属 Abstractions 的公开契约变更） |
| `SessionOptions` 的 `SummarizeAfterMessages` 等摘要相关项 | 与本轮无关，现状正常 |
