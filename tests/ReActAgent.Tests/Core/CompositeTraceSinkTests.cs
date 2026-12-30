using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证多个轨迹输出目标的汇聚行为。
/// </summary>
public sealed class CompositeTraceSinkTests
{
    [Fact]
    public void OnStep_广播给全部目标_每个目标都收到步骤()
    {
        var first = new MemoryTraceSink();
        var second = new MemoryTraceSink();
        var sink = new CompositeTraceSink([first, second]);

        sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer, FinalAnswer = "答案" });

        first.Steps.Should().HaveCount(1);
        second.Steps.Should().HaveCount(1);
        first.Steps[0].FinalAnswer.Should().Be("答案");
    }

    [Fact]
    public void OnStep_某个目标抛异常_其余目标仍收到步骤()
    {
        var failing = new ThrowingTraceSink();
        var working = new MemoryTraceSink();
        var sink = new CompositeTraceSink([failing, working]);

        var act = () => sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer });

        act.Should().NotThrow();
        working.Steps.Should().HaveCount(1);
    }

    [Fact]
    public void OnContentDelta_广播给全部目标_每个目标都收到增量()
    {
        var first = new MemoryTraceSink();
        var second = new MemoryTraceSink();
        var sink = new CompositeTraceSink([first, second]);

        sink.OnContentDelta("你好");

        first.Content.Should().Be("你好");
        second.Content.Should().Be("你好");
    }

    [Fact]
    public void OnContentDelta_内容为空_不广播()
    {
        var target = new MemoryTraceSink();
        var sink = new CompositeTraceSink([target]);

        sink.OnContentDelta(string.Empty);

        target.Content.Should().BeEmpty();
    }

    [Fact]
    public void 构造_目标列表为空_汇聚器不产生任何输出()
    {
        var sink = new CompositeTraceSink([]);

        sink.Count.Should().Be(0);

        var act = () => sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer });
        act.Should().NotThrow();
    }

    [Fact]
    public void OnEvent_广播给全部目标_每个目标都收到事件()
    {
        var first = new MemoryTraceSink();
        var second = new MemoryTraceSink();
        var sink = new CompositeTraceSink([first, second]);

        sink.OnEvent(new TraceEvent { Type = TraceEventType.ModelCall, Timestamp = DateTimeOffset.UtcNow });

        first.Events.Should().HaveCount(1);
        second.Events.Should().HaveCount(1);
    }

    [Fact]
    public void OnEvent_某个目标抛异常_其余目标仍收到事件()
    {
        var failing = new ThrowingTraceSink();
        var working = new MemoryTraceSink();
        var sink = new CompositeTraceSink([failing, working]);

        var act = () => sink.OnEvent(new TraceEvent { Type = TraceEventType.ModelCall, Timestamp = DateTimeOffset.UtcNow });

        act.Should().NotThrow();
        working.Events.Should().HaveCount(1);
    }

    [Fact]
    public void 未实现事件通道的目标_仍可正常工作()
    {
        // 事件通道是默认接口方法：旧的自定义输出目标无需改动即可继续使用。
        var legacy = new LegacyOnlyTraceSink();
        var sink = new CompositeTraceSink([legacy]);

        var act = () => sink.OnEvent(new TraceEvent { Type = TraceEventType.ModelCall, Timestamp = DateTimeOffset.UtcNow });

        act.Should().NotThrow();
        legacy.Steps.Should().BeEmpty();
    }

    /// <summary>
    /// 始终抛出异常的目标，用于验证故障隔离。
    /// </summary>
    private sealed class ThrowingTraceSink : ITraceSinkContributor
    {
        public bool IsEnabled => true;

        public void OnStep(AgentStep step)
        {
            throw new InvalidOperationException("写入失败");
        }

        public void OnContentDelta(string delta)
        {
            throw new InvalidOperationException("写入失败");
        }

        public void OnEvent(TraceEvent traceEvent)
        {
            throw new InvalidOperationException("写入失败");
        }
    }

    /// <summary>
    /// 只实现旧契约的目标，用于验证事件通道的向后兼容。
    /// </summary>
    private sealed class LegacyOnlyTraceSink : ITraceSinkContributor
    {
        public bool IsEnabled => true;

        public List<AgentStep> Steps { get; } = [];

        public void OnStep(AgentStep step)
        {
            Steps.Add(step);
        }

        public void OnContentDelta(string delta)
        {
            // 旧目标不关心增量。
        }
    }
}
