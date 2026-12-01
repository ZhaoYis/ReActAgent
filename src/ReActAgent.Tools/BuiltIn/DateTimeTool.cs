using System.ComponentModel;
using System.Globalization;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;
namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 时间工具的参数。
/// </summary>
public sealed record DateTimeParameters
{
    /// <summary>
    /// 获取可选的时区标识，例如 <c>Asia/Shanghai</c> 或 <c>UTC</c>。
    /// </summary>
    [Description("可选的 IANA 时区标识或 UTC；留空则使用系统本地时区")]
    public string? TimeZone { get; init; }
}

/// <summary>
/// 查询当前时间的工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>无。只读取系统时钟，不写任何外部资源。</para>
/// <para><b>失败条件：</b>时区标识非法时抛出 <see cref="Abstractions.Exceptions.ToolExecutionException"/>。</para>
/// </remarks>
[Tool]
public sealed class DateTimeTool : ToolBase<DateTimeParameters>, IToolRiskMetadata
{
    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "current_time";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "获取当前的日期与时间。可传入 IANA 时区标识（如 Asia/Shanghai、UTC）指定时区，留空则使用系统本地时区。";

    /// <summary>
    /// 查询当前时间。
    /// </summary>
    /// <param name="parameters">工具参数，包含可选的时区标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>包含本地时间、UTC 时间与时区信息的文本。</returns>
    /// <exception cref="Abstractions.Exceptions.ToolExecutionException">时区标识非法时抛出。</exception>
    protected override Task<string> ExecuteAsync(DateTimeParameters parameters, CancellationToken ct)
    {
        TimeZoneInfo timeZone;

        if (string.IsNullOrWhiteSpace(parameters.TimeZone))
        {
            timeZone = TimeZoneInfo.Local;
        }
        else
        {
            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(parameters.TimeZone.Trim());
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                throw new Abstractions.Exceptions.ToolExecutionException(
                    $"无法识别的时区标识 '{parameters.TimeZone}'。请使用 IANA 时区标识，例如 Asia/Shanghai、UTC。", ex)
                {
                    ToolName = Name,
                };
            }
        }

        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone);

        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"当前时间：{now:yyyy-MM-dd HH:mm:ss zzz}（时区 {timeZone.Id}）{Environment.NewLine}"
            + $"UTC 时间：{now.ToUniversalTime():yyyy-MM-dd HH:mm:ss}");

        return Task.FromResult(text);
    }

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>只读工具恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

}
