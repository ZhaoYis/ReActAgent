# MiniEval —— 离线评测骨架

> 单元测试回答"某个函数返回了什么"；本工具回答"**Agent 的行为**是否还对"。
> 两者互补：前者防回归，后者防"改完看着还行、实际变差了"。

## 快速开始

```bash
# 离线自检：桩模型 + 内置数据集，验证评测工具自身可用（无需网络与密钥）
dotnet run --project tests/ReActAgent.Eval -- selfcheck

# 用真实模型跑自己的数据集
OPENAI_API_KEY=... OPENAI_MODEL=gpt-4o-mini \
  dotnet run --project tests/ReActAgent.Eval -- run --dataset datasets/sample.jsonl
```

退出码：全部通过为 `0`，存在失败为 `1`，可直接接入 CI。

## 数据集格式

JSONL，每行一个用例：

```json
{"id":"greet","input":"你好","expectContains":"你好"}
{"id":"echo","input":"回显测试","expectTools":["echo"],"expectContains":"回显测试"}
```

| 字段                      | 含义                   |
|-------------------------|----------------------|
| `id`                    | 用例标识，同一数据集内唯一（必填）    |
| `input`                 | 送入 Agent 的用户输入（必填）   |
| `expectContains`        | 期望最终答案包含的文本          |
| `expectExact`           | 期望最终答案的精确文本          |
| `expectTools`           | 期望按顺序执行的工具名序列        |
| `requireNonEmptyAnswer` | 是否要求最终答案非空，默认 `true` |
| `note`                  | 备注，仅供人工阅读            |

三类期望同时生效，任一不满足即判定失败。

## 结构

| 文件                 | 职责                        |
|--------------------|---------------------------|
| `EvalCase.cs`      | 用例模型                      |
| `EvalDataset.cs`   | JSONL 读写                  |
| `EvalScorer.cs`    | 打分口径                      |
| `EvalRunner.cs`    | 跑批（只调 `IAgent`，不重复实现推理逻辑） |
| `EvalReport.cs`    | 汇总与报告渲染                   |
| `StubEvalModel.cs` | 离线自检用的桩模型                 |
| `EvalEchoTool.cs`  | 离线自检用的回显工具                |

## 扩展打分器

`EvalScorer` 是静态类，新增判据时加一个分支即可；
需要 LLM-as-judge 时另起一个实现，不要塞进现有打分器——
裁判模型本身要有密钥与成本，混在一起会让离线自检不再离线。
