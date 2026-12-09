# REVIEW_CHECKLIST.md — AI 评审执行清单

> 本文件是**给 AI 评审者（子代理 / claude code / workbuddy / code-review 技能）**的独立执行指令。
> 评审前先读 `REVIEW.md`（规则）与 `AGENTS.md`（规范），再按本清单执行。
> 可用 `bash scripts/ai-review.sh <基准>` 生成评审上下文（`.sandbox/ai-review-context.md`）。

---

## 0. 评审前置

- [ ] 确认基准点可解析、diff 非空（`git diff <base>...HEAD` 有内容）
- [ ] 读取 `REVIEW.md`（失败红线 F1-F6 + 必审区域 + 分档输出）
- [ ] 读取 `AGENTS.md`（分层依赖 / 禁止项 / 5.13 注释检查 / 5.14 正反例）
- [ ] 读取 `docs/DEVELOPMENT_PLAN-STATUS.md` 第 3 节（历史缺陷清单——检查同类问题是否复发）

## 1. 双轴评审

### Standards 轴（代码规范）
- [ ] 分层依赖合规：`Core` 不引用 `OpenAI/Tools/Mcp/Cli`；`Abstractions` 零第三方包；实现层互不引用
- [ ] 无厂商 SDK 引入；MCP 只使用官方 `ModelContextProtocol` SDK，且 SDK 类型不越过 `ReActAgent.Mcp` 的边界
- [ ] 编译期约束未被绕过（TreatWarningsAsErrors、CS1591 文档强制）
- [ ] 代码坏味道（Fowler 基线）：Mysterious Name / Duplicated Code / Feature Envy / Data Clumps / Primitive Obsession / Repeated Switches / Shotgun Surgery / Divergent Change / Speculative Generality / Message Chains / Middle Man / Refused Bequest
- [ ] 注释质量（AGENTS.md 5.13 逐条核对）
- [ ] 提交信息符合 Conventional Commits（AGENTS.md §10）：`type(scope): 中文标题`，scope 用项目名，正文说明动机与影响。全角冒号、缺 scope、占位符标题（如 `feat：rename...`）一律记为问题

### Spec 轴（是否做了该做的事）
- [ ] 提交信息声明的目标是否达成
- [ ] 有无范围蔓延（没被要求的改动混进来）
- [ ] 实现了但实现方式错误的部分

## 2. 必查项（历史缺陷回归检查）

每一条都是真实发生过的缺陷，评审时必须确认同类问题**没有复发**：

| # | 检查点 | 历史缺陷 |
|---|--------|---------|
| 1 | Schema 属性名与反序列化字段名一致（PascalCase vs camelCase） | Schema 字段名不匹配 |
| 2 | 沙箱路径先 `Path.GetFullPath` 规范化再校验前缀，处理符号链接（macOS `/tmp→/private/tmp`） | 沙箱误判越界 |
| 3 | 新增配置项真正接线（DI 注册 + 实际读取，`GetService` 不为 null） | A1 会话记忆失效 / A2 轨迹不落盘 |
| 4 | MCP 读取循环先于请求启动，无握手死锁 | MCP 握手必然死锁 |
| 5 | 流式 tool_call 参数聚合完整才执行工具 | 半截 JSON 执行 |
| 6 | 工具失败转为错误观测回喂，不中断 | — |
| 7 | 超时与用户中断可区分（`AgentTimeoutException` vs `OperationCanceledException`） | A4 无法区分 |
| 8 | HTTP 写入类方法走 `AllowedMethods` 白名单，Body/Header 真正发送 | A3 Body 从未生效 |
| 9 | 密钥运行时拼接 / 环境变量读取，不入库 | 测试样本密钥被拦 |
| 10 | 中文转义：JSON 序列化不产生 `\uXXXX`（模型读不懂） | Schema 中文转义 |
| 11 | 双模式行为一致：同样的异常输入在原生与文本模式下走同一条路（用量、格式纠正、终止语义） | 文本模式丢 token 用量 / 原生模式把空回复当成最终答案 |
| 12 | 配置项真正接线：生产装配路径与测试路径走同一套构造逻辑（如 MCP 握手超时） | 工厂路径不传超时，配置静默失效 |

## 3. 输出格式

```markdown
## 评审汇总
- 问题总数: N（Important: X / Nit: Y / Pre-existing: Z）
- 红线违反: 无 / 有（列出 F 编号）

## Important（必须修复）
- `src/ReActAgent.Core/xxx.cs:42` — 描述问题 + 违反的规则编号 + 修复建议

## Nit（不阻塞）
- `src/ReActAgent.Tools/xxx.cs:77` — 描述

## Pre-existing（非本次引入）
- `src/ReActAgent.OpenAI/xxx.cs:120` — 描述
```

要求：
- 每条 finding 必须带 **文件:行号**，禁止"那个工具类里"这类模糊引用
- Important 必须引用规则（如"违反 REVIEW.md F2"或"违反 AGENTS.md 3.1 禁止项"）
- 若无问题，明确写"无问题"

## 4. 收敛规则

- 最多 3 轮评审；3 轮后只要求重新评估方案
- 后续轮次只审**新 diff**
- 已报告过的问题不重复提
- 报告问题应**按类合并**（"这类问题共 3 处"），避免碎片化
