using System.Text;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Observability;

namespace ReActAgent.Cli;

/// <summary>
/// 把 Agent 轨迹渲染到控制台的输出目标。
/// </summary>
/// <remarks>
/// <para><b>所在层：</b>控制台输出属于宿主职责，因此该实现放在 Cli 项目而非 Core：
/// 库层不直接写控制台，宿主层才可以决定呈现方式。</para>
/// <para><b>流式体验：</b>模型产出的内容增量会原样输出而不换行，
/// 让用户看到"正在生成"的效果；收到最终答案时不再重复打印同样的文本。</para>
/// </remarks>
public sealed class ConsoleRenderer : ITraceSink
{
    private const int MaxDisplayChars = 500;

    private readonly StringBuilder _streamed = new();
    private bool _hasStreamedContent;

    /// <summary>
    /// 记录一个轨迹步骤。
    /// </summary>
    /// <param name="step">轨迹步骤。</param>
    public void OnStep(AgentStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        switch (step.Phase)
        {
            case AgentStepPhase.Reasoning:
                EnsureLineStart();
                WriteLine(ConsoleColor.DarkGray, $"  思考  {step.Thought}");
                break;

            case AgentStepPhase.Action:
                EnsureLineStart();
                WriteLine(ConsoleColor.Cyan, $"  行动  {step.ToolName}({Truncate(step.ArgumentsJson, 200)})");
                break;

            case AgentStepPhase.Observation:
                EnsureLineStart();
                var color = step.IsError ? ConsoleColor.Red : ConsoleColor.DarkGreen;
                var label = step.IsError ? "错误" : "观测";
                WriteLine(color, $"  {label}  {step.ToolName} → {Truncate(step.Observation, MaxDisplayChars)}");
                break;

            case AgentStepPhase.FinalAnswer:
                EnsureLineStart();
                WriteFinalAnswer(step.FinalAnswer ?? string.Empty);
                break;

            default:
                break;
        }
    }

    /// <summary>
    /// 记录一段流式输出的内容增量。
    /// </summary>
    /// <param name="delta">内容增量片段。</param>
    public void OnContentDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta))
        {
            return;
        }

        _hasStreamedContent = true;
        _streamed.Append(delta);
        Console.Write(delta);
    }

    /// <summary>
    /// 清空上一次任务残留的渲染状态。
    /// </summary>
    /// <remarks>
    /// <para>渲染器在宿主进程内是单例，会被多次任务复用。
    /// 若上一次任务以异常结束（超时、迭代超限），它的流式内容仍留在缓冲区里，
    /// 会导致下一次任务拿旧内容与新答案做比较，判定失真；缓冲区也会持续增长。</para>
    /// <para>因此每次任务开始前必须调用本方法重置状态。</para>
    /// </remarks>
    public void Reset()
    {
        _streamed.Clear();
        _hasStreamedContent = false;
    }

    /// <summary>
    /// 获取当前缓冲的流式内容，供单元测试观察状态。
    /// </summary>
    internal string StreamedContent => _streamed.ToString();

    /// <summary>
    /// 获取当前是否已输出过流式内容，供单元测试观察状态。
    /// </summary>
    internal bool HasStreamedContent => _hasStreamedContent;

    /// <summary>
    /// 输出最终答案。
    /// </summary>
    /// <param name="answer">最终答案文本。</param>
    /// <remarks>
    /// 若答案已经通过流式增量输出过，则只补一个换行与提示，避免同一段文本出现两次。
    /// </remarks>
    private void WriteFinalAnswer(string answer)
    {
        var streamed = _streamed.ToString();
        _streamed.Clear();
        var wasStreamed = _hasStreamedContent;
        _hasStreamedContent = false;

        if (wasStreamed && string.Equals(streamed.Trim(), answer.Trim(), StringComparison.Ordinal))
        {
            Console.WriteLine();
            WriteLine(ConsoleColor.Green, "  结论  已给出最终答案");
            return;
        }

        WriteLine(ConsoleColor.Green, "  结论  " + answer);
    }

    private static void EnsureLineStart()
    {
        if (Console.CursorLeft > 0)
        {
            Console.WriteLine();
        }
    }

    private static void WriteLine(ConsoleColor color, string text)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }

    private static string Truncate(string? text, int maxChars)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var normalized = text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ');
        return normalized.Length <= maxChars
            ? normalized
            : string.Concat(normalized.AsSpan(0, maxChars), "…");
    }
}
