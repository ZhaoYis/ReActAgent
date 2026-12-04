namespace ReActAgent.Tests.Core;

using ReActAgent.Abstractions;
using ReActAgent.Core.Workflows;
using ReActAgent.Tests.Fakes;

/// <summary>
/// 验证三种工作流编排模式：顺序、并行、条件。
/// </summary>
public sealed class WorkflowTests
{
    [Fact]
    public async Task 顺序编排_后一个节点收到前一个节点的输出()
    {
        var first = CreateAgent("第一步的结论");
        var second = CreateAgent("第二步的结论");

        var workflow = new SequentialWorkflow(
        [
            new WorkflowStep { Name = "first", Agent = first },
            new WorkflowStep { Name = "second", Agent = second },
        ]);

        var result = await workflow.RunAsync("原始输入");

        result.ExecutedSteps.Should().Equal("first", "second");
        result.Output.Should().Be("第二步的结论");

        // 第二个节点接到的应是第一个节点的输出，而不是原始输入。
        second.Inputs.Should().ContainSingle().Which.Should().Contain("第一步的结论");
    }

    [Fact]
    public async Task 顺序编排_输入映射生效_节点收到映射后的输入()
    {
        var second = CreateAgent("结论");

        var workflow = new SequentialWorkflow(
        [
            new WorkflowStep { Name = "first", Agent = CreateAgent("原始内容") },
            new WorkflowStep
            {
                Name = "second",
                Agent = second,
                InputMapper = (input, upstream) => $"基于[{upstream}]处理[{input}]",
            },
        ]);

        await workflow.RunAsync("用户问题");

        second.Inputs.Should().ContainSingle().Which.Should().Contain("基于[原始内容]处理[用户问题]");
    }

    [Fact]
    public async Task 并行编排_所有节点都执行_输出被合并()
    {
        var workflow = new ConcurrentWorkflow(
        [
            new WorkflowStep { Name = "a", Agent = CreateAgent("甲的结论") },
            new WorkflowStep { Name = "b", Agent = CreateAgent("乙的结论") },
        ]);

        var result = await workflow.RunAsync("同一个问题");

        result.ExecutedSteps.Should().BeEquivalentTo(["a", "b"]);
        result.Output.Should().Contain("甲的结论").And.Contain("乙的结论");
        result.StepOutputs.Should().ContainKey("a").And.ContainKey("b");
    }

    [Fact]
    public async Task 条件编排_命中条件_只执行匹配的节点()
    {
        var workflow = new ConditionalWorkflow(
        [
            new WorkflowStep
            {
                Name = "billing",
                Agent = CreateAgent("账单问题的结论"),
                Condition = input => input.Contains("账单"),
            },
            new WorkflowStep
            {
                Name = "technical",
                Agent = CreateAgent("技术问题的结论"),
                Condition = input => input.Contains("报错"),
            },
        ]);

        var result = await workflow.RunAsync("我的账单在哪里");

        result.ExecutedSteps.Should().Equal("billing");
        result.Output.Should().Be("账单问题的结论");
    }

    [Fact]
    public async Task 条件编排_没有命中_执行兜底节点()
    {
        var workflow = new ConditionalWorkflow(
        [
            new WorkflowStep
            {
                Name = "billing",
                Agent = CreateAgent("账单问题的结论"),
                Condition = input => input.Contains("账单"),
            },
        ],
        fallback: new WorkflowStep { Name = "general", Agent = CreateAgent("通用结论") });

        var result = await workflow.RunAsync("随便聊聊");

        result.ExecutedSteps.Should().Equal("general");
        result.Output.Should().Be("通用结论");
    }

    [Fact]
    public async Task 条件编排_没有命中也没有兜底_返回空输出()
    {
        var workflow = new ConditionalWorkflow(
        [
            new WorkflowStep
            {
                Name = "billing",
                Agent = CreateAgent("账单问题的结论"),
                Condition = input => input.Contains("账单"),
            },
        ]);

        var result = await workflow.RunAsync("随便聊聊");

        result.ExecutedSteps.Should().BeEmpty();
        result.Output.Should().BeEmpty();
    }

    [Fact]
    public void 节点集合为空_抛出参数异常()
    {
        var act = () => new SequentialWorkflow([]);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// 构造一个只会回答固定文本的代理。
    /// </summary>
    /// <param name="answer">固定回答。</param>
    /// <returns>代理实例。</returns>
    private static RecordingAgent CreateAgent(string answer) => new(answer);

    /// <summary>
    /// 记录输入并返回固定答案的代理替身。
    /// </summary>
    private sealed class RecordingAgent : IAgent
    {
        private readonly string _answer;

        public RecordingAgent(string answer)
        {
            _answer = answer;
        }

        public List<string> Inputs { get; } = [];

        public Task<Abstractions.Models.AgentResult> RunAsync(string userInput, CancellationToken ct = default)
        {
            Inputs.Add(userInput);

            return Task.FromResult(new Abstractions.Models.AgentResult { Content = _answer });
        }

        public Task<Abstractions.Models.AgentResult> ResumeAsync(
            string sessionId,
            string userInput,
            CancellationToken ct = default) =>
            RunAsync(userInput, ct);
    }
}
