using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core;
using ReActAgent.Core.Execution;
using ReActAgent.Core.Extensions;
using ReActAgent.Core.Prompting;
using ReActAgent.Core.Reasoning;
using ReActAgent.Core.Resilience;
using ReActAgent.Core.Termination;
using ReActAgent.OpenAI.Extensions;
using ReActAgent.Tools;
using ReActAgent.Tools.Extensions;

namespace ReActAgent.Eval;

/// <summary>
/// 评测工具的命令行入口。
/// </summary>
/// <remarks>
/// <para>提供两个子命令：</para>
/// <list type="bullet">
/// <item><c>selfcheck</c>：用桩模型与内置数据集离线跑一遍，验证评测骨架自身可用。</item>
/// <item><c>run</c>：用真实模型跑指定数据集，需要环境变量提供地址、密钥与模型名。</item>
/// </list>
/// </remarks>
internal static class Program
{
    /// <summary>
    /// 程序入口。
    /// </summary>
    /// <param name="args">命令行参数。</param>
    /// <returns>进程退出码：0 表示全部通过，1 表示存在失败或参数错误。</returns>
    private static async Task<int> Main(string[] args)
    {
        var command = args.Length > 0 ? args[0] : "selfcheck";

        return command switch
        {
            "selfcheck" => await SelfCheckAsync().ConfigureAwait(false),
            "run" => await RunAsync(args.Skip(1).ToArray()).ConfigureAwait(false),
            _ => PrintUsage(),
        };
    }

    /// <summary>
    /// 离线自检：用桩模型跑内置数据集。
    /// </summary>
    /// <returns>进程退出码。</returns>
    private static async Task<int> SelfCheckAsync()
    {
        var datasetPath = Path.Combine(AppContext.BaseDirectory, "datasets", "sample.jsonl");

        if (!File.Exists(datasetPath))
        {
            Console.Error.WriteLine($"内置数据集缺失：{datasetPath}");
            return 1;
        }

        var cases = EvalDataset.Load(datasetPath);
        var model = new StubEvalModel(cases);

        var registry = new ToolRegistry();
        registry.Register(new EvalEchoTool());

        var agent = CreateAgent(model, registry, ReActMode.NativeToolCall);

        var report = new EvalReport(await new EvalRunner(agent).RunAsync(cases).ConfigureAwait(false));

        Console.WriteLine(report.Render("MiniEval 离线自检"));

        return report.Failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// 用真实模型跑指定数据集。
    /// </summary>
    /// <param name="args">命令行参数；支持 <c>--dataset &lt;路径&gt;</c> 与 <c>--mode native|textual</c>。</param>
    /// <returns>进程退出码。</returns>
    private static async Task<int> RunAsync(string[] args)
    {
        string? datasetPath = null;
        var mode = ReActMode.NativeToolCall;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--dataset" when i + 1 < args.Length:
                    datasetPath = args[++i];
                    break;

                case "--mode" when i + 1 < args.Length:
                    var value = args[++i];

                    if (!Enum.TryParse<ReActMode>(value, ignoreCase: true, out mode))
                    {
                        Console.Error.WriteLine($"未知的推理模式：{value}。");
                        return 1;
                    }

                    break;

                default:
                    Console.Error.WriteLine($"无法识别的参数：{args[i]}");
                    return 1;
            }
        }

        if (string.IsNullOrWhiteSpace(datasetPath))
        {
            Console.Error.WriteLine("缺少 --dataset 参数。");
            return 1;
        }

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var baseUrl = Environment.GetEnvironmentVariable("OPENAI_BASE_URL");
        var modelName = Environment.GetEnvironmentVariable("OPENAI_MODEL");

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(modelName))
        {
            Console.Error.WriteLine(
                "缺少 OPENAI_API_KEY 或 OPENAI_MODEL 环境变量：真实模型评测无法进行。"
                + "离线自检请执行 selfcheck 子命令。");
            return 1;
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenAiChatModel(options =>
        {
            options.ApiKey = apiKey;
            options.Model = modelName;

            if (!string.IsNullOrWhiteSpace(baseUrl))
            {
                options.BaseUrl = baseUrl;
            }
        });
        services.AddBuiltInTools();
        services.AddReActAgent(options => options.Mode = mode);

        await using var provider = services.BuildServiceProvider();

        // 智能体注册为请求作用域：显式开一个长生命周期作用域，避免在根容器上解析作用域服务。
        using var scope = provider.CreateScope();
        var agent = scope.ServiceProvider.GetRequiredService<IAgent>();
        var cases = EvalDataset.Load(datasetPath);

        var report = new EvalReport(await new EvalRunner(agent).RunAsync(cases).ConfigureAwait(false));

        Console.WriteLine(report.Render($"MiniEval：{Path.GetFileName(datasetPath)}"));

        return report.Failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// 构造被评测的 Agent。
    /// </summary>
    /// <param name="model">模型客户端。</param>
    /// <param name="registry">工具注册表。</param>
    /// <param name="mode">推理模式。</param>
    /// <returns>构造好的 Agent。</returns>
    private static ReActAgent.Core.ReActAgent CreateAgent(IChatModel model, IToolRegistry registry, ReActMode mode)
    {
        var options = new AgentOptions { Mode = mode };

        // 统一用同一个参数视图装配策略与执行器，避免各协作者读到不同的运行参数。
        var optionsAccessor = Options.Create(options);

        var executor = new ToolExecutor(
            registry,
            Options.Create(new ToolExecutionOptions
            {
                Timeout = options.ToolTimeout,
                AllowParallel = options.ParallelToolCalls,
                MaxOutputChars = options.MaxToolOutputChars,
            }),
            new ToolCallGuard(null, null, null, null, null));

        return new ReActAgent.Core.ReActAgent(
            new ReasoningStrategyFactory(
                [
                    new NativeToolCallStrategy(model, optionsAccessor),
                    new TextualReasoningStrategy(model, optionsAccessor),
                ],
                optionsAccessor,
                model),
            registry,
            new DefaultTerminationStrategy(optionsAccessor),
            executor,
            new ReActPromptBuilder(optionsAccessor),
            new ExponentialBackoffRetryPolicy(optionsAccessor),
            optionsAccessor);
    }

    /// <summary>
    /// 打印用法说明。
    /// </summary>
    /// <returns>进程退出码 1。</returns>
    private static int PrintUsage()
    {
        Console.WriteLine("用法：");
        Console.WriteLine("  ReActAgent.Eval selfcheck                      离线自检（桩模型 + 内置数据集）");
        Console.WriteLine("  ReActAgent.Eval run --dataset <路径> [--mode native|textual]   用真实模型评测");
        Console.WriteLine();
        Console.WriteLine("真实模型评测需要环境变量 OPENAI_API_KEY、OPENAI_MODEL（可选 OPENAI_BASE_URL）。");

        return 1;
    }
}
