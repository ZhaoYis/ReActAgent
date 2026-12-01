using System.Globalization;
using System.Text;
using ReActAgent.Core.Observability;

namespace ReActAgent.Cli;

/// <summary>
/// 把轨迹片段渲染成控制台时间轴。
/// </summary>
/// <remarks>
/// <para><b>用途：</b>回答"这段时间里时间花到哪儿去了"——
/// 模型在等首字还是在解码、工具占了多久、有没有在重试。</para>
/// <para><b>诚实性约束：</b>时长未知的片段只画起点标记，不补长度；
/// 没有数据的维度显示"—"，不用零代替。</para>
/// <para><b>呈现方式：</b>按类别分泳道，同一泳道内重叠的片段（并行工具）
/// 自动换行堆叠，保证不互相遮挡。</para>
/// </remarks>
internal static class ConsoleTimelineRenderer
{
    /// <summary>
    /// 时间轴的默认字符宽度。
    /// </summary>
    private const int DefaultWidth = 72;

    /// <summary>
    /// 时间轴的最小字符宽度。
    /// </summary>
    private const int MinWidth = 40;

    /// <summary>
    /// 时间轴的最大字符宽度。
    /// </summary>
    private const int MaxWidth = 100;

    /// <summary>
    /// 把轨迹片段渲染成时间轴文本行。
    /// </summary>
    /// <param name="segments">时间线片段。</param>
    /// <param name="width">字符宽度；小于等于 0 时自动选择。</param>
    /// <returns>渲染出的文本行。</returns>
    public static IReadOnlyList<string> Render(IReadOnlyList<TrajectorySegment> segments, int width = 0)
    {
        ArgumentNullException.ThrowIfNull(segments);

        var lines = new List<string>();

        if (segments.Count == 0)
        {
            lines.Add("时间轴  （本次任务没有可展示的时间线）");
            return lines;
        }

        var columnCount = ResolveWidth(width);
        var origin = segments.Min(s => s.StartedAt);
        var end = segments.Max(s => s.CompletedAt ?? s.StartedAt);
        var total = end - origin;

        lines.Add($"时间轴  总耗时 {ConsoleRenderer.FormatDuration(total)}");

        foreach (var lane in Lanes)
        {
            AppendLane(lines, lane.Key, lane.Title, segments.Where(s => lane.Matches(s)), origin, total, columnCount);
        }

        lines.Add(BuildAxis(total, columnCount));
        lines.Add(string.Empty);
        lines.AddRange(BuildLegend(segments, origin));

        return lines;
    }

    /// <summary>
    /// 泳道定义：按片段类别分组。
    /// </summary>
    private static readonly (string Key, string Title, Func<TrajectorySegment, bool> Matches)[] Lanes =
    [
        ("model", "模型", s => s.Kind == TrajectorySegmentKind.Model),
        ("tool", "工具", s => s.Kind == TrajectorySegmentKind.Tool),
        ("other", "其它", s => s.Kind is TrajectorySegmentKind.Retry or TrajectorySegmentKind.Error),
    ];

    /// <summary>
    /// 渲染单个泳道。
    /// </summary>
    private static void AppendLane(
        List<string> lines,
        string key,
        string title,
        IEnumerable<TrajectorySegment> segments,
        DateTimeOffset origin,
        TimeSpan total,
        int columnCount)
    {
        var laneSegments = segments.OrderBy(s => s.StartedAt).ToArray();

        if (laneSegments.Length == 0)
        {
            return;
        }

        var rows = PackRows(laneSegments, origin, total, columnCount);

        for (var row = 0; row < rows.Count; row++)
        {
            var builder = new StringBuilder();
            builder.Append("  ").Append(title).Append(' ');

            // 泳道名对齐到固定宽度，保证多条泳道的图形列对齐。
            while (builder.Length < 10)
            {
                builder.Append(' ');
            }

            builder.Append('│');

            foreach (var cell in rows[row])
            {
                builder.Append(cell ?? " ");
            }

            lines.Add(builder.ToString());
        }

        _ = key;
    }

    /// <summary>
    /// 把泳道内的片段打包到若干行，避免重叠片段互相遮挡。
    /// </summary>
    private static List<List<string?>> PackRows(
        IReadOnlyList<TrajectorySegment> segments,
        DateTimeOffset origin,
        TimeSpan total,
        int columnCount)
    {
        var rows = new List<List<string?>>();
        var rowEnds = new List<int>();

        foreach (var segment in segments)
        {
            var start = ToColumn(segment.StartedAt, origin, total, columnCount);
            var end = ToColumn(segment.CompletedAt ?? segment.StartedAt, origin, total, columnCount);

            if (end < start)
            {
                end = start;
            }

            var row = rowEnds.FindIndex(last => last < start);

            if (row < 0)
            {
                rows.Add(new List<string?>(new string?[columnCount]));
                rowEnds.Add(-1);
                row = rows.Count - 1;
            }

            var cells = rows[row];

            for (var column = start; column <= end && column < columnCount; column++)
            {
                cells[column] = CellChar(segment, column, start, end);
            }

            rowEnds[row] = end;
        }

        return rows;
    }

    /// <summary>
    /// 计算某一列应显示的字符。
    /// </summary>
    /// <param name="segment">片段。</param>
    /// <param name="column">当前列号。</param>
    /// <param name="startColumn">片段起始列号。</param>
    /// <param name="endColumn">片段结束列号。</param>
    /// <remarks>
    /// 模型调用区分"等待首字"与"解码生成"两段：
    /// 这两段的含义完全不同，混在一起看不出模型是在排队还是在思考。
    /// </remarks>
    private static string CellChar(TrajectorySegment segment, int column, int startColumn, int endColumn)
    {
        return segment.Kind switch
        {
            TrajectorySegmentKind.Model => ModelCellChar(segment, column, startColumn, endColumn),
            TrajectorySegmentKind.Tool => segment.IsError ? "▒" : "█",
            TrajectorySegmentKind.Retry => "◆",
            TrajectorySegmentKind.Error => "✗",
            _ => "█",
        };
    }

    private static string ModelCellChar(TrajectorySegment segment, int column, int startColumn, int endColumn)
    {
        var duration = segment.Duration ?? TimeSpan.Zero;

        if (segment.TimeToFirstToken is null || duration <= TimeSpan.Zero)
        {
            return "█";
        }

        var span = endColumn - startColumn;

        // 片段过短时画不出分段，只能整段实心。
        if (span < 2)
        {
            return "█";
        }

        var ratio = Math.Clamp(segment.TimeToFirstToken.Value / duration, 0, 1);
        var marker = startColumn + (int)Math.Round(ratio * span);

        return column < marker ? "░" : column == marker ? "┃" : "█";
    }

    /// <summary>
    /// 把时刻换算成列号。
    /// </summary>
    private static int ToColumn(DateTimeOffset moment, DateTimeOffset origin, TimeSpan total, int columnCount)
    {
        if (total <= TimeSpan.Zero)
        {
            return 0;
        }

        var offset = moment - origin;
        var ratio = offset.TotalMilliseconds / total.TotalMilliseconds;
        return Math.Clamp((int)Math.Round(ratio * (columnCount - 1)), 0, columnCount - 1);
    }

    /// <summary>
    /// 生成时间轴刻度行。
    /// </summary>
    private static string BuildAxis(TimeSpan total, int columnCount)
    {
        var builder = new StringBuilder();
        builder.Append(new string(' ', 10)).Append('│');

        var ticks = 4;
        for (var tick = 0; tick <= ticks; tick++)
        {
            var position = (int)Math.Round(tick * (columnCount - 1) / (double)ticks);
            var label = ConsoleRenderer.FormatDuration(total * tick / ticks);
            var padding = position - builder.Length + 11;

            if (padding > 0)
            {
                builder.Append(new string(' ', padding));
            }

            builder.Append(label);
        }

        return builder.ToString();
    }

    /// <summary>
    /// 生成逐条图例。
    /// </summary>
    private static IEnumerable<string> BuildLegend(IReadOnlyList<TrajectorySegment> segments, DateTimeOffset origin)
    {
        foreach (var segment in segments)
        {
            var kind = segment.Kind switch
            {
                TrajectorySegmentKind.Model => "模型",
                TrajectorySegmentKind.Tool => "工具",
                TrajectorySegmentKind.Retry => "重试",
                _ => "错误",
            };

            var duration = segment.Duration is null ? "—" : ConsoleRenderer.FormatDuration(segment.Duration.Value);
            var ttft = segment.TimeToFirstToken is null
                ? string.Empty
                : $"（首字 {ConsoleRenderer.FormatDuration(segment.TimeToFirstToken.Value)}）";
            var label = segment.Label is null ? string.Empty : $" {segment.Label}";

            yield return string.Format(
                CultureInfo.InvariantCulture,
                "  #{0} {1}{2}  {3} → {4}  {5}{6}",
                segment.Index,
                kind,
                label,
                ConsoleRenderer.FormatDuration(segment.StartedAt - origin),
                ConsoleRenderer.FormatDuration((segment.CompletedAt ?? segment.StartedAt) - origin),
                duration,
                ttft);
        }
    }

    /// <summary>
    /// 解析时间轴宽度。
    /// </summary>
    /// <remarks>
    /// 终端宽度不可用时（重定向到文件、CI 环境）退回默认宽度，
    /// 不能因为拿不到宽度就让整个渲染失败。
    /// </remarks>
    private static int ResolveWidth(int width)
    {
        if (width > 0)
        {
            return Math.Clamp(width, MinWidth, MaxWidth);
        }

        try
        {
            var consoleWidth = Console.WindowWidth;
            return consoleWidth > 0
                ? Math.Clamp(consoleWidth - 12, MinWidth, MaxWidth)
                : DefaultWidth;
        }
        catch (IOException)
        {
            return DefaultWidth;
        }
        catch (PlatformNotSupportedException)
        {
            return DefaultWidth;
        }
    }
}
