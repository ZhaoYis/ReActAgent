# 第六轮整改计划

> 输入：对 `HEAD~25...HEAD`（25 次提交）做双轴代码评审的结果。
> 覆盖两批改动：第五轮整改（R1–R13）与轨迹来源标注（T1–T9）。
> 本计划只列**要改什么、怎么改、怎么验证**，不含实现代码。
>
> 与前几轮不同，本轮的问题多数不是"写错了"，而是**实现与计划对不上**：
> 计划要求"状态按执行体分桶"，但内容增量通道根本没有执行体标识——
> 两边对不上，去重就此失效。

## 0. 任务清单

| 序 | 任务 | 类别 | 影响面 | 严重度 | 状态 |
|---|---|---|---|---|---|
| F1 | 控制台的流式去重失效，最终答案被重复打印 | 功能回归 | 主代理与子代理共用的控制台输出 | **P0** | ✅ |
| F2 | 子代理的工具执行器装配与主代理不一致 | 配置失效 / 安全 | 钩子、审批策略、会话授权对子代理不生效 | **P0** | ✅ |
| F3 | OTLP 来源属性键名与四处文档不一致 | 文档一致性 | 导出端消费方按文档取不到属性 | P1 | ✅ |
| F4 | `Agent:AgentName` 配置项未进 USAGE.md | 文档一致性 | 用户配了却查不到说明 | P1 | ✅ |
| F5 | `HostAllowlist` 的 XML 文档把 `///` 写进了正文 | 注释规范 | 生成文档里出现字面 `///` | P1 | ✅ |
| F6 | 三处用例没有覆盖计划要求的断言 | 验收口径 | 计划标记 ✅ 的验收项实际未验 | P2 | ✅ |
| F7 | 提交 `0c412b0` 的信息不合 Conventional Commits | 提交规范 | 历史已推送，不改写 | P3 | ✅ |
| F8 | 三处坏味道（两套流式状态 / 公开构造器逃逸口 / 泛型打标） | 坏味道 | 见 §8 | P3 | ✅ |

> F1 与 F2 必须先做：前者让控制台输出失真，后者让子代理成为绕过审批与钩子的后门。

---

## 1. F1 控制台的流式去重失效

### 1.1 问题

`ConsoleRenderer.WriteFinalAnswer` 判定"答案已经流式输出过"时读的是**按执行体分桶**的标志：

```csharp
// src/ReActAgent.Cli/ConsoleRenderer.cs:225,229
var state = GetStream(AgentKey(step.AgentName));
var wasStreamed = state.HasStreamedContent;   // ← 桶内标志
```

但写增量的一侧写的是**全局**标志与**未归属**桶：

```csharp
// src/ReActAgent.Cli/ConsoleRenderer.cs:105-106
_hasStreamedContent = true;                    // ← 全局标志
GetStream(UnattributedKey).Streamed.Append(delta);
```

桶内标志 `StreamState.HasStreamedContent`（`:397`）**全代码库没有任何一处写 `true`**，
只有 `WriteFinalAnswer` 把它复位成 `false`。于是 `wasStreamed` 恒为 `false`，
去重分支恒不成立：**最终答案在流式输出之后被完整打印第二遍。**

改动前（`HEAD~25`）该方法读的是全局 `_hasStreamedContent`，去重是生效的——
因此这是 `b8f7283` 引入的**回归**，不是原有缺陷。

### 1.2 根因：计划 §4.3 的处方在增量通道上不可行

轨迹来源标注计划 §4.3 要求"状态改为按代理名分桶的字典"。这对**轮次序号**成立，
对**内容增量**不成立：`ITraceSink.OnContentDelta(string delta)` 的签名里没有执行体标识
（计划 §3.2 明确不改该接口），增量因此**无法按执行体归桶**。

实现只把"读"分了桶，"写"仍是全局的，两边对不上——这正是回归的来源。

### 1.3 改动

放弃对内容增量分桶，改为"**单一活动流 + 消费规则**"：

1. **恢复单一活动流**：`_streamed`（`StringBuilder`）+ `_hasStreamedContent`（`bool`），
   与改动前同形。删除 `StreamState`、`_streams`、`UnattributedKey`。
   `_lastIterations` **仍按执行体分桶**——轮次序号需要归属，增量不需要。
2. **行动步骤是一次模型调用的终点**：`AgentStepPhase.Action` 表示这次模型调用
   产出的是工具调用而不是答案，其流式文本是中间产物。此时**清空活动流**。

   为什么用行动步骤而不是推理步骤：`ReActAgent.RecordReasoning` 在 `Thought` 为空时
   直接 return（`ReActAgent.cs:425-428`），而原生 function calling 模式下
   `ReasoningStep.Action(toolCalls, usage: usage)` **不带 Thought**
   （`NativeToolCallStrategy.cs:171-173`）——**原生模式下推理步骤根本不发射**。
   行动步骤则对每一次工具调用都会发射（`RecordActions`，`ReActAgent.cs:474-495`），
   是唯一可靠的边界标记。文本模式下两个步骤都会发射，清行动步骤同样成立。
3. **最终答案步骤消费活动流**：活动流文本与答案文本相等才判定"已流式输出过"，
   此时清空活动流并只补一行"已给出最终答案"；
   **不相等时不清空**——别人的收尾步骤无权消费流主人的缓冲。
   比对前先 `Trim()`：原生模式下"解析失败"分支（`ReasoningStepKind.Unknown`）
   只会产出空白内容，空白被 trim 掉后不影响比对。
4. `Reset()` 清空活动流；`StreamedContent` / `HasStreamedContent` 两个测试可见属性
   回到全局语义（它们本来就读全局标志）。

### 1.4 为什么这样能同时满足两个目标

| 场景 | 活动流状态 | 结果 |
|---|---|---|
| 主代理流式输出后给最终答案 | 文本相等 | 只补提示，不重复打印 ✓ |
| 子代理的最终答案先到 | 主代理的中间文本已在行动步骤清空，比对不相等 | 子代理答案完整打印，**且不消费活动流** ✓ |
| 主代理随后给最终答案 | 活动流仍是主代理自己那次调用的文本 | 正常去重 ✓ |
| 命名主代理（`Agent:AgentName`） | 活动流与归属无关 | 正常去重 ✓（分桶方案在此处必然失败） |
| 未开启流式 | 活动流为空 | 完整打印 ✓ |
| 子代理的答案文本与主代理的活动流**恰好相同** | 主代理的中间文本已在行动步骤清空，比对不相等 | 子代理答案完整打印 ✓（不会误去重） |

> 状态机已按上表五组场景推演验证：活动流唯一 + 行动步骤清空 + 比对成功才消费。
> 推演结果与上表一致。

原 bug（"子代理的收尾步骤会清掉主代理的流式缓冲"）由规则 3 的
"**不相等就不清空**"消除，不需要分桶。

### 1.5 与计划的偏离（须记入 TRACE_SOURCE_PLAN §6.2 偏离表）

| 偏离 | 原因 |
|---|---|
| §4.3 "状态改为按代理名分桶的字典" 只对**轮次序号**执行，内容增量不分桶 | 增量通道没有执行体标识（§3.2 已确定不改 `ITraceSink` 签名），分桶在数据上不可行；改为"活动流唯一 + 消费规则"，同样达成 §4.3 的目标（子代理的最终答案不导致主代理答案重复打印），且不需要破坏性接口变更 |

### 1.6 验收

- 新增用例：主代理流式输出与最终答案文本相同时，控制台出现"已给出最终答案"，
  且**答案正文只出现一次**；
- 新增用例：子代理给出最终答案后，主代理随后的最终答案仍能正确去重；
- 新增用例：命名主代理（`Agent:AgentName` 非空）同样正确去重；
- 既有 `ConsoleRendererTests` 全绿。

---

## 2. F2 子代理的工具执行器装配与主代理不一致

### 2.1 问题

子代理的工具执行器在 CLI 里手工拼装，只传了一个协作者：

```csharp
// src/ReActAgent.Cli/Program.cs:188-197
var executor = new ToolExecutor(
    tools,
    new ToolExecutionOptions { ... },
    collaborators: new ToolExecutionCollaborators(
        Confirmation: provider.GetService<IConfirmationProvider>()));
```

主代理的执行器走 DI 注册，四个协作者与审批策略**全部**到位：

```csharp
// src/ReActAgent.Core/Extensions/ServiceCollectionExtensions.cs:178-191
var collaborators = new ToolExecutionCollaborators(
    provider.GetService<IAgentHooks>(),
    provider.GetRequiredService<IOptions<AgentHooksOptions>>().Value,
    provider.GetService<IConfirmationProvider>(),
    provider.GetService<IToolGrantStore>());
var approvalOptions = provider.GetRequiredService<IOptions<ToolApprovalOptions>>().Value;
return new ToolExecutor(registry, options, logger, collaborators, approvalOptions);
```

`ToolExecutionCollaborators` 的四个成员（`Hooks` / `HooksOptions` / `Confirmation` / `Grants`）
子代理只拿到第三个。后果：

| 缺什么 | 后果 |
|---|---|
| `IAgentHooks` | 宿主的工具级否决（`OnBeforeToolCallAsync`）对子代理不生效——宿主用它禁掉的工具，子代理仍能调用 |
| `AgentHooksOptions` | `Hooks:FailClosed` 对子代理不生效 |
| `IToolGrantStore` | 会话授权对子代理不生效——已授权的工具在子代理里仍要重新确认 |
| `ToolApprovalOptions` | `Approval` 段的配置对子代理不生效：子代理拿到默认值（`RequireApproval=true`、`ApprovalTimeout=60s`） |

`Program.cs:199` 的注释写着"护栏、钩子与费用估算器与主 Agent 同源"，
但钩子只在 `AgentCollaborators` 一侧生效，工具执行一侧没有——**注释与代码不符**。

### 2.2 改动

抽一条**共享的构造路径**，让两条装配路径不可能再漂移：

1. 新增 `src/ReActAgent.Core/Execution/ToolExecutorFactory.cs`：

   ```csharp
   public static class ToolExecutorFactory
   {
       public static ToolExecutor Create(
           IServiceProvider provider,
           IToolRegistry registry,
           ToolExecutionOptions options);
   }
   ```

   内部统一解析 `IAgentHooks` / `AgentHooksOptions` / `IConfirmationProvider` /
   `IToolGrantStore` / `ToolApprovalOptions`。

2. `Core/Extensions/ServiceCollectionExtensions.cs` 的 DI 注册改用它；
3. `Cli/Program.cs` 的 `CreateSubAgent` 改用它。

`ToolExecutionOptions` 仍由调用方给出：主代理用 `IOptions<ToolExecutionOptions>`
（它本身由 `AgentOptions` 派生，见 `ServiceCollectionExtensions.cs:57-62`），
子代理用克隆出来的 `AgentOptions` 拼装——两者语义一致。

### 2.3 验收

- 新增用例：宿主钩子否决某次工具调用时，**子代理**的工具调用同样被否决；
- 新增用例：子代理读到的 `ToolApprovalOptions` 与主代理相同
  （配置 `Approval:ApprovalTimeout` 后比对）；
- 新增用例：主代理获得的会话授权，子代理的同一次工具调用同样被放行。

---

## 3. F3 OTLP 来源属性键名与文档不一致

### 3.1 决定：保留 `agent_name`，改文档

`0c412b0` 把 OTLP 属性键从 `agent.name` 改成了 `agent_name`，但四处文档没跟上：
`docs/TRACE_SOURCE_PLAN.md:168,209,232` 与 `docs/DEVELOPMENT_PLAN-STATUS.md:822`。

**保留 `agent_name`**，理由：同一映射器里其余九个键全是 snake_case——
`iteration` / `name` / `tool_call_id` / `duration_ms` / `error_name` /
`termination_reason` / `prompt_tokens` / `completion_tokens` / `total_tokens`，
`agent.name` 是唯一的例外。OTLP 属性键允许点号，但本仓库的风格是 snake_case。

计划 §4.5 给出的理由"键名用点号分隔，与既有 `tool_call_id` 风格一致"**自相矛盾**
（点号分隔与 `tool_call_id` 不是一种风格），据此保留 `agent.name` 反而会让属性字典风格分裂。

### 3.2 改动

- 更新上述四处文档为 `agent_name`；
- 在 `docs/DEVELOPMENT_PLAN-STATUS.md` §23 补一句该决定与理由；
- **不改写历史**：`0c412b0` 已推送到 `origin/dev`，用后续提交同步文档即可。

---

## 4. F4 `Agent:AgentName` 未进 USAGE.md

`AgentOptions` 新增了 `AgentName`，`Agent` 段整段被绑定
（`Cli/Program.cs:444`），因此 `Agent:AgentName` 是一个**活的**配置键；
但 `docs/USAGE.md` 的「Agent 段」表（121-146 行）没有它。

**改动**：补一行。

| 键 | 默认 | 说明 |
|---|---|---|
| `AgentName` | 空 | 执行体名称，写入轨迹记录（`agentName` 字段）用于区分主代理与子代理；留空表示不命名，控制台与轨迹文件形态与未配置时一致 |

---

## 5. F5 `HostAllowlist` 的 XML 文档排版

`src/ReActAgent.Tools/HostAllowlist.cs:20` 把两个标签写在了同一行：

```csharp
/// <returns>命中返回 <see langword="true"/>。</returns>    /// <remarks>
```

生成的文档里会出现字面 `///`，且标签层级错位（AGENTS.md §5.11 / §5.13）。

**改动**：`</returns>` 与 `/// <remarks>` 分行。

---

## 6. F6 三处用例没有覆盖计划要求的断言

计划把若干验收项标成 ✅，但用例只断言了其中一半。

| 用例 | 计划要求的验收 | 实际断言 | 补什么 |
|---|---|---|---|
| `ConsoleRendererTests.cs:179` `OnStep_子代理给出最终答案_不影响主代理的流式去重` | §6.1「断言: 去重判定按代理分桶」 | 只断言 `HasStreamedContent` / `StreamedContent` 两个测试可见属性，**没断言"已给出最终答案"这条输出路径** | 断言主代理的最终答案正文只出现一次 |
| `LongRunningJobTests.cs:147` `Shell后台执行_任务登记失败_抛出工具执行异常` | §10「**且进程已被终止**」 | 只断言异常与消息 | 断言进程已退出（`HasExited` / 进程对象不可达） |
| `SubAgentWiringTests.cs:53` `创建子代理_继承主代理的运行参数` | §7「主 Agent 开启**规划 / 输出长度上限**后，子代理的运行参数与之相同」 | 设置了 `EnablePlanning` / `MaxOutputChars`，但只断言了关键词护栏拦截 | 断言子代理的规划开关与输出长度上限与主代理相同 |

第三条尤其要紧：它守的正是 F2 那类"新增字段没跟着继承"的回归。

---

## 7. F7 提交信息规范

`0c412b0 feat：rename...` 全角冒号、无 scope、占位标题、空正文，
不符合 AGENTS.md §10 的 Conventional Commits。

**处置**：该提交已推送到 `origin/dev`，**不改写历史**（强推的代价大于收益）。
本轮后续提交一律按 Conventional Commits 写；把"提交前核对提交信息格式"
补进 `docs/REVIEW_CHECKLIST.md` 的自检项，避免再次发生。

---

## 8. F8 三处坏味道（judgement call）

| 项 | 处置 | 理由 |
|---|---|---|
| `ConsoleRenderer` 两套"已流式输出"状态（全局标志 vs 桶内标志）+ 两种分桶键构造 | **随 F1 一并消除** | F1 的改法删掉桶内状态与 `AgentKey`/`UnattributedKey` 两种键构造，只留 `_lastIterations` 一种 |
| `WebSearchTool` 公开构造器接受任意 `HttpClient`，"必须关闭自动重定向"只是文档约定 | **接受现状，登记为已知限制** | 与 `HttpTool` 完全同形（`:103`），是仓库既有约定；两个工具都已提供 `internal static bool SharedClientAutoRedirects` 供用例断言。真正的逃逸口是"调用方自建客户端"，把构造器改成 internal 会破坏宿主扩展点 |
| `AgentBase.Stamp<T>` 泛型 + 回调 | **保留** | `TraceEvent` 与 `AgentStep` 没有共同接口，"已有来源名不覆盖"这条规则需要写在一处；泛型在此表达的是"一条规则、两个调用点"，不是多余的抽象 |

---

## 9. 已知限制（写入文档）

1. **内容增量无法归属**：控制台的流式文本只有一条。子代理的增量被 `FilteringTraceSink`
   挡在渲染器之外，因此不会与主代理交错——代价是子代理的流式文本在控制台上看不到。
2. **文本模式下模型输出无法解析时不去重**：文本协议解析失败会产生
   `ReasoningStepKind.Unknown`，既没有工具调用也没有行动步骤，活动流不会被清空，
   最终答案与活动流文本不相等 → 答案会被完整打印一次，可能与已流式输出的内容重复。
   **改动前同样如此**，本轮不修（原生模式不受影响：解析失败只可能是空白内容）。
3. **委派仍只有一层**：来源标注只需一级，不需要路径表达。

---

## 10. 提交划分

> 遵循 AGENTS.md §10：一次提交只做一件事。

| 提交 | 任务 |
|---|---|
| `fix(cli): 恢复控制台流式去重并让收尾步骤不消费他人的流` | F1 |
| `fix(cli): 子代理的工具执行器与主代理走同一套装配路径` | F2 |
| `docs(observability): 统一 OTLP 来源属性键名为 agent_name` | F3 |
| `docs: 补 Agent 段的 AgentName 配置说明` | F4 |
| `fix(tools): 修正 HostAllowlist 的 XML 文档排版` | F5 |
| `test(core): 补后台任务登记失败时进程已回收的断言` | F6（其一） |
| `test(cli): 补子代理继承规划开关与输出长度上限的断言` | F6（其二） |
| `docs: 记录第六轮整改的执行结果` | F7 + F8 + 状态文档同步 |

F2 会新增一个 `Core` 的公开类型（`ToolExecutorFactory`），
但它是**新增**而非签名变更，与调用点改动同提交即可，不构成破坏性变更。

---

## 11. 门禁（每项完成后执行）

```bash
dotnet build                            # 0 警告 0 错误
dotnet test                             # 全绿
dotnet format --verify-no-changes       # 格式合规
bash scripts/check-coverage.sh          # 覆盖率达标
bash scripts/check-secrets.sh           # 无密钥
```

F1 触及控制台状态，全量测试**连跑 5 次**无失败。

---

## 12. 遗留

| 项 | 说明 |
|---|---|
| `SessionOptions` 的 `SummarizeAfterMessages` 等摘要相关项 | 与本轮无关，现状正常 |
| 控制台渲染器的多代理来源前缀 | 当前只有行首 `[名字]`，未区分步骤类型；本轮不动 |

---

## 13. 实施记录

| 序 | 提交 |
|---|---|
| F1 | `fix(cli): 恢复控制台流式去重并让收尾步骤不消费他人的流` |
| F2 | `fix(cli): 子代理的工具执行器与主代理走同一套装配路径` |
| F3 | `docs(observability): 统一 OTLP 来源属性键名为 agent_name` |
| F4 | `docs: 补 Agent 段的 AgentName 配置说明` |
| F5 | `fix(tools): 修正 HostAllowlist 的 XML 文档排版` |
| F6 | `test(core): 补后台任务登记失败时进程已回收的断言`、`test(cli): 补子代理继承规划开关与输出长度上限的断言` |
| F7 | `docs: 记录第六轮整改的执行结果`（提交信息自检项写进 `docs/REVIEW_CHECKLIST.md`） |
| F8 | `docs: 记录第六轮整改的执行结果`（公开构造器逃逸口写进 USAGE.md 的已知限制） |

### 验证结果

- 构建零警告；`dotnet format --verify-no-changes` 与
  `dotnet format analyzers --verify-no-changes` 均通过；密钥扫描无命中。
- 单元测试由 733 增至 745；集成测试 8 条全绿。
- 三条新用例逐条验证过“去掉修复就失败”：
  子代理的工具执行器（去掉工厂即回落）、后台任务的进程回收
  （去掉 `TryKill` 即失败）、子代理的参数继承
  （去掉 `Clone` 里两个字段的复制即失败）。
