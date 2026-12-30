using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证请求级轨迹出口的转发与挂载行为。
/// </summary>
public sealed class RequestScopeTraceSinkTests
{
    [Fact]
    public void 挂载出口后推送增量_全局与请求级出口都收到()
    {
        var global = new MemoryTraceSink();
        var attached = new MemoryTraceSink();
        var sink = new RequestScopeTraceSink(global);

        sink.Attach(attached);
        sink.OnContentDelta("你好");

        global.Content.Should().Be("你好");
        attached.Content.Should().Be("你好");
    }

    [Fact]
    public void 未挂载出口_只转发给全局出口()
    {
        var global = new MemoryTraceSink();
        var sink = new RequestScopeTraceSink(global);

        sink.OnContentDelta("你好");

        global.Content.Should().Be("你好");
    }

    [Fact]
    public void 摘除出口后推送增量_请求级出口不再收到()
    {
        var global = new MemoryTraceSink();
        var attached = new MemoryTraceSink();
        var sink = new RequestScopeTraceSink(global);

        sink.Attach(attached);
        sink.Detach();
        sink.OnContentDelta("你好");

        global.Content.Should().Be("你好");
        attached.Content.Should().BeEmpty();
    }

    [Fact]
    public void 再次挂载出口_先前挂载的目标被替换()
    {
        var global = new MemoryTraceSink();
        var first = new MemoryTraceSink();
        var second = new MemoryTraceSink();
        var sink = new RequestScopeTraceSink(global);

        sink.Attach(first);
        sink.Attach(second);
        sink.OnContentDelta("你好");

        first.Content.Should().BeEmpty();
        second.Content.Should().Be("你好");
    }

    [Fact]
    public void 未挂载出口时摘除_不抛出异常()
    {
        var sink = new RequestScopeTraceSink(new MemoryTraceSink());

        var act = () => sink.Detach();

        act.Should().NotThrow();
    }

    [Fact]
    public void 挂载的目标抛异常_全局出口与主流程不受影响()
    {
        var global = new MemoryTraceSink();
        var sink = new RequestScopeTraceSink(global);

        sink.Attach(new ThrowingTraceSink());

        var act = () => sink.OnContentDelta("你好");

        act.Should().NotThrow();
        global.Content.Should().Be("你好");
    }

    [Fact]
    public void 全局出口抛异常_请求级出口仍收到轨迹()
    {
        var attached = new MemoryTraceSink();
        var sink = new RequestScopeTraceSink(new ThrowingTraceSink());

        sink.Attach(attached);
        sink.OnContentDelta("你好");

        attached.Content.Should().Be("你好");
    }

    [Fact]
    public void 推送步骤与事件_全局与请求级出口都收到()
    {
        var global = new MemoryTraceSink();
        var attached = new MemoryTraceSink();
        var sink = new RequestScopeTraceSink(global);

        sink.Attach(attached);
        sink.OnStep(new AgentStep { Iteration = 1, Phase = AgentStepPhase.FinalAnswer, FinalAnswer = "答案" });
        sink.OnEvent(new TraceEvent { Type = TraceEventType.ModelCall, Timestamp = DateTimeOffset.UtcNow });

        global.Steps.Should().HaveCount(1);
        attached.Steps.Should().HaveCount(1);
        global.Events.Should().HaveCount(1);
        attached.Events.Should().HaveCount(1);
    }

    [Fact]
    public void 构造时未提供全局出口_推送轨迹不抛出异常()
    {
        var sink = new RequestScopeTraceSink();

        var act = () => sink.OnContentDelta("你好");

        act.Should().NotThrow();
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
}
