using ReActAgent.Core.Termination;

namespace ReActAgent.Tests.Core;

public sealed class TerminationTests
{
    [Fact]
    public void FinalAnswerTerminationStrategy_有最终答案_判定终止()
    {
        var strategy = new FinalAnswerTerminationStrategy();

        var decision = strategy.ShouldTerminate(new TerminationContext { Iteration = 0, HasFinalAnswer = true });

        decision.ShouldTerminate.Should().BeTrue();
        decision.Reason.Should().Be(TerminationReason.FinalAnswer);
    }

    [Fact]
    public void FinalAnswerTerminationStrategy_无最终答案_判定继续()
    {
        var strategy = new FinalAnswerTerminationStrategy();

        strategy.ShouldTerminate(new TerminationContext { Iteration = 0 }).ShouldTerminate.Should().BeFalse();
    }

    [Fact]
    public void MaxIterationsTerminationStrategy_达到上限_判定终止()
    {
        var strategy = new MaxIterationsTerminationStrategy(3);

        strategy.ShouldTerminate(new TerminationContext { Iteration = 2 }).ShouldTerminate.Should().BeFalse();
        strategy.ShouldTerminate(new TerminationContext { Iteration = 3 }).ShouldTerminate.Should().BeTrue();
    }

    [Fact]
    public void ConsecutiveErrorTerminationStrategy_连续错误达阈值_判定终止()
    {
        var strategy = new ConsecutiveErrorTerminationStrategy(2);

        strategy.ShouldTerminate(new TerminationContext { Iteration = 0, ConsecutiveErrors = 1 })
            .ShouldTerminate.Should().BeFalse();
        strategy.ShouldTerminate(new TerminationContext { Iteration = 0, ConsecutiveErrors = 2 })
            .ShouldTerminate.Should().BeTrue();
    }

    [Fact]
    public void ConsecutiveErrorTerminationStrategy_阈值为零_不触发()
    {
        var strategy = new ConsecutiveErrorTerminationStrategy(0);

        strategy.ShouldTerminate(new TerminationContext { Iteration = 0, ConsecutiveErrors = 99 })
            .ShouldTerminate.Should().BeFalse();
    }

    [Fact]
    public void CompositeTerminationStrategy_任一子策略命中_返回该子策略的判定()
    {
        var strategy = new CompositeTerminationStrategy(
        [
            new FinalAnswerTerminationStrategy(),
            new MaxIterationsTerminationStrategy(5),
        ]);

        var decision = strategy.ShouldTerminate(new TerminationContext { Iteration = 5, HasFinalAnswer = true });

        decision.ShouldTerminate.Should().BeTrue();
        decision.Reason.Should().Be(TerminationReason.FinalAnswer);
    }

    [Fact]
    public void CompositeTerminationStrategy_全部未命中_判定继续()
    {
        var strategy = new CompositeTerminationStrategy(
        [
            new FinalAnswerTerminationStrategy(),
            new MaxIterationsTerminationStrategy(5),
        ]);

        strategy.ShouldTerminate(new TerminationContext { Iteration = 1 }).ShouldTerminate.Should().BeFalse();
    }
}
