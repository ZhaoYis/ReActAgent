using Microsoft.Extensions.DependencyInjection;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Observability;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;
using ReActAgent.Tools;

namespace ReActAgent.Tests.Core;

/// <summary>
/// 验证依赖注入装配的结果。
/// </summary>
public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddReActAgent_解析智能体_全部协作者均可解析()
    {
        using var provider = new ServiceCollection()
            .AddSingleton<IChatModel>(new ScriptedChatModel())
            .AddSingleton<IToolRegistry>(ToolRegistryBuilder.Build(new RecordingTool()))
            .AddReActAgent()
            .BuildServiceProvider();

        provider.GetService<IAgent>().Should().NotBeNull();
        provider.GetService<IReasoningStrategy>().Should().NotBeNull();
        provider.GetService<ITerminationStrategy>().Should().NotBeNull();
        provider.GetService<IRetryPolicy>().Should().NotBeNull();
        provider.GetService<IPromptBuilder>().Should().NotBeNull();
        provider.GetService<ITraceSink>().Should().NotBeNull();
        provider.GetService<ToolExecutor>().Should().NotBeNull();
    }
}
