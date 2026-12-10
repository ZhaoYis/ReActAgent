namespace ReActAgent.Tests.HttpApi;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Core;
using ReActAgent.Core.Extensions;
using ReActAgent.HttpApi.Agents;
using ReActAgent.HttpApi.Extensions;
using ReActAgent.Tests.Fakes;
using ReActAgent.Tools;

/// <summary>
/// 验证 API 层创建的 Agent 同样受护栏约束。
/// </summary>
/// <remarks>
/// API 层不解析容器里的 <c>IAgent</c>，而是按请求自行创建 Agent。
/// 这条路径原先没有装配护栏，关键词拦截与输出长度上限对它完全失效——
/// 同一套配置在两个入口下行为不一致。
/// </remarks>
public sealed class HttpApiGuardrailTests
{
    [Fact]
    public async Task 创建Agent_输入含违禁词_被输入护栏拒绝()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("回答");

        var factory = CreateFactory(model, options => options.BlockedInputKeywords = ["违禁词"]);

        var act = async () => await factory.Create().RunAsync("这个请求包含违禁词");

        await act.Should().ThrowAsync<GuardrailViolationException>();
    }

    [Fact]
    public async Task 创建Agent_回答超出长度上限_被输出护栏拒绝()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText(new string('长', 200));

        var factory = CreateFactory(model, options => options.MaxOutputChars = 32);

        var act = async () => await factory.Create().RunAsync("问题");

        await act.Should().ThrowAsync<GuardrailViolationException>();
    }

    [Fact]
    public async Task 创建Agent_未配置约束_正常返回答案()
    {
        var model = new ScriptedChatModel();
        model.EnqueueText("回答");

        var factory = CreateFactory(model, _ => { });

        var result = await factory.Create().RunAsync("问题");

        result.Content.Should().Be("回答");
    }

    /// <summary>
    /// 按给定的运行参数构造 Agent 工厂。
    /// </summary>
    /// <param name="model">模型替身。</param>
    /// <param name="configure">运行参数配置委托。</param>
    /// <returns>已就绪的 Agent 工厂。</returns>
    private static HttpApiAgentFactory CreateFactory(ScriptedChatModel model, Action<AgentOptions> configure)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton<IChatModel>(model);
        services.AddSingleton<IToolRegistry>(new ToolRegistry());
        services.AddOptions<AgentOptions>();
        services.Configure<AgentOptions>(configure);
        services.AddReActAgent();
        services.AddReActHttpApi();

        var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<HttpApiAgentFactory>();
    }
}
