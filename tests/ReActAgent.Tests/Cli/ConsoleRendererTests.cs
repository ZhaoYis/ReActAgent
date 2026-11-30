using ReActAgent.Cli;

namespace ReActAgent.Tests.Cli;

/// <summary>
/// 验证控制台轨迹渲染器的状态管理。
/// </summary>
/// <remarks>
/// 渲染器在宿主进程内是单例并被多次任务复用：上一次任务若以异常结束，
/// 它的流式内容会残留并影响下一次任务的判定，因此必须支持显式重置。
/// </remarks>
public sealed class ConsoleRendererTests
{
    [Fact]
    public void OnContentDelta_记录增量_缓冲区保留已输出内容()
    {
        var renderer = new ConsoleRenderer();

        renderer.OnContentDelta("你好");

        renderer.HasStreamedContent.Should().BeTrue();
        renderer.StreamedContent.Should().Be("你好");
    }

    [Fact]
    public void Reset_清空流式内容与标记_状态回到初始态()
    {
        var renderer = new ConsoleRenderer();
        renderer.OnContentDelta("上一次任务的内容");

        renderer.Reset();

        renderer.HasStreamedContent.Should().BeFalse();
        renderer.StreamedContent.Should().BeEmpty();
    }

    [Fact]
    public void Reset_多次调用_不抛异常且状态保持为空()
    {
        var renderer = new ConsoleRenderer();
        renderer.OnContentDelta("内容");

        renderer.Reset();
        renderer.Reset();

        renderer.HasStreamedContent.Should().BeFalse();
        renderer.StreamedContent.Should().BeEmpty();
    }

    [Fact]
    public void OnContentDelta_内容为空_不改变状态()
    {
        var renderer = new ConsoleRenderer();

        renderer.OnContentDelta(string.Empty);

        renderer.HasStreamedContent.Should().BeFalse();
        renderer.StreamedContent.Should().BeEmpty();
    }
}
