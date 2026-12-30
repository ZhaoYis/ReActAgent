using ReActAgent.Abstractions;
using ReActAgent.Core.Reasoning;

namespace ReActAgent.Cli;

/// <summary>
/// 命令行参数的解析结果。
/// </summary>
public sealed class CommandLineOptions
{
    /// <summary>
    /// 获取或设置是否输出帮助信息后退出。
    /// </summary>
    public bool ShowHelp { get; init; }

    /// <summary>
    /// 获取或设置单次提问的内容；为 <see langword="null"/> 时进入交互模式。
    /// </summary>
    public string? Input { get; init; }

    /// <summary>
    /// 获取或设置会话标识；提供后本次对话会带上历史上下文。
    /// </summary>
    /// <remarks>
    /// 未提供时由宿主自动生成，见 <see cref="ResolveSessionId"/>。
    /// </remarks>
    public string? SessionId { get; init; }

    /// <summary>
    /// 获取或设置推理模式名称。
    /// </summary>
    public string? Mode { get; init; }

    /// <summary>
    /// 获取或设置模型名。
    /// </summary>
    public string? Model { get; init; }

    /// <summary>
    /// 获取或设置服务基础地址。
    /// </summary>
    public string? BaseUrl { get; init; }

    /// <summary>
    /// 获取或设置是否关闭流式输出。
    /// </summary>
    public bool? NoStream { get; init; }

    /// <summary>
    /// 获取或设置是否只列出可用工具后退出。
    /// </summary>
    public bool ListTools { get; init; }

    /// <summary>
    /// 解析命令行参数。
    /// </summary>
    /// <param name="args">命令行参数数组。</param>
    /// <returns>解析结果。</returns>
    public static CommandLineOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? input = null;
        string? sessionId = null;
        string? mode = null;
        string? model = null;
        string? baseUrl = null;
        bool? noStream = null;
        var showHelp = false;
        var listTools = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-h" or "--help":
                    showHelp = true;
                    break;

                case "--input" or "-i":
                    input = NextValue(args, ref i);
                    break;

                case "--session" or "-s":
                    sessionId = NextValue(args, ref i);
                    break;

                case "--mode" or "-m":
                    mode = NextValue(args, ref i);
                    break;

                case "--model":
                    model = NextValue(args, ref i);
                    break;

                case "--base-url":
                    baseUrl = NextValue(args, ref i);
                    break;

                case "--no-stream":
                    noStream = true;
                    break;

                case "--stream":
                    noStream = false;
                    break;

                case "--list-tools":
                    listTools = true;
                    break;

                default:
                    // 未知参数按位置参数处理：直接当作要提问的内容。
                    input ??= args[i];
                    break;
            }
        }

        return new CommandLineOptions
        {
            ShowHelp = showHelp,
            Input = input,
            SessionId = sessionId,
            Mode = mode,
            Model = model,
            BaseUrl = baseUrl,
            NoStream = noStream,
            ListTools = listTools
        };
    }

    /// <summary>
    /// 解析推理模式名称。
    /// </summary>
    /// <param name="value">模式名称，大小写不敏感。</param>
    /// <returns>解析出的推理模式；名称非法时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 命令行使用短名 <c>native</c>，而枚举成员叫 <c>NativeToolCall</c>，
    /// 必须显式映射。
    /// </remarks>
    public static ReActMode? ParseMode(string? value)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "native":
            case "nativetoolcall":
                return ReActMode.NativeToolCall;

            case "textual":
                return ReActMode.Textual;

            case "auto":
                return ReActMode.Auto;

            default:
                return null;
        }
    }

    /// <summary>
    /// 输出帮助信息。
    /// </summary>
    public static void PrintHelp()
    {
        Console.WriteLine("ReAct Agent —— 通用推理-行动智能体");
        Console.WriteLine();
        Console.WriteLine("用法：");
        Console.WriteLine("  dotnet run --project src/ReActAgent.Cli -- [选项] [问题]");
        Console.WriteLine();
        Console.WriteLine("选项：");
        Console.WriteLine("  -i, --input <文本>    单次提问；不提供则进入交互模式");
        Console.WriteLine("  -s, --session <标识>  使用指定会话（自动带上历史上下文）；未提供时自动创建");
        Console.WriteLine("  -m, --mode <模式>    推理模式：native | textual | auto");
        Console.WriteLine("      --model <名称>   模型名，覆盖配置文件");
        Console.WriteLine("      --base-url <地址> 服务地址，覆盖配置文件");
        Console.WriteLine("      --no-stream       关闭流式输出");
        Console.WriteLine("      --list-tools      列出可用工具后退出");
        Console.WriteLine("  -h, --help            显示本帮助");
        Console.WriteLine();
        Console.WriteLine("环境变量：");
        Console.WriteLine("  OPENAI_API_KEY   访问凭据（优先用环境变量；不要写入入库的配置文件）");
        Console.WriteLine("  OPENAI_BASE_URL  服务基础地址");
        Console.WriteLine("  OPENAI_MODEL     模型名");
    }

    /// <summary>
    /// 解析本次运行使用的会话标识。
    /// </summary>
    /// <param name="sessionId">命令行或交互指令传入的会话标识；为空时自动生成。</param>
    /// <returns>去掉首尾空白后的已有标识，或新生成的会话标识。</returns>
    public static string ResolveSessionId(string? sessionId)
    {
        return string.IsNullOrWhiteSpace(sessionId) ? CreateSessionId() : sessionId.Trim();
    }

    /// <summary>
    /// 自动生成的会话标识长度。
    /// </summary>
    public const int SessionIdLength = 8;

    /// <summary>
    /// 生成一个新的会话标识。
    /// </summary>
    /// <returns>长度为 <see cref="SessionIdLength"/> 的十六进制会话标识。</returns>
    public static string CreateSessionId()
    {
        return Guid.NewGuid().ToString("N")[..SessionIdLength];
    }

    private static string? NextValue(string[] args, ref int index)
    {
        if (index + 1 >= args.Length)
        {
            return null;
        }

        index++;
        return args[index];
    }
}
