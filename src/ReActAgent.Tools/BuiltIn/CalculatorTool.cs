using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 计算器工具的参数。
/// </summary>
public sealed record CalculatorParameters
{
    /// <summary>
    /// 获取要计算的算术表达式，例如 <c>(1+2)*3</c>。
    /// </summary>
    [Required]
    [Description("要计算的数学表达式，支持 + - * / % ^ 与括号")]
    public string Expression { get; init; } = string.Empty;
}

/// <summary>
/// 计算数学表达式求值结果的工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>无。工具只做纯计算，不读写任何外部资源。</para>
/// <para><b>失败条件：</b>表达式语法非法、含非法字符或除以零时抛出
/// <see cref="ToolExecutionException"/>，由执行器转为错误观测。</para>
/// </remarks>
[Tool]
public sealed class CalculatorTool : ToolBase<CalculatorParameters>, IToolRiskMetadata
{
    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "calculator";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "计算数学表达式的值。支持 + - * / % ^ 运算与括号，例如 (1+2)*3。表达式非法或除以零时返回错误说明。";

    /// <summary>
    /// 执行计算。
    /// </summary>
    /// <param name="parameters">工具参数，包含待计算的表达式。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>计算结果文本。</returns>
    /// <exception cref="ToolExecutionException">表达式非法时抛出。</exception>
    protected override Task<string> ExecuteAsync(CalculatorParameters parameters, CancellationToken ct)
    {
        try
        {
            var value = ExpressionEvaluator.Evaluate(parameters.Expression);
            return Task.FromResult(value.ToString("G17", CultureInfo.InvariantCulture));
        }
        catch (FormatException ex)
        {
            throw new ToolExecutionException($"表达式无法计算：{ex.Message}", ex) { ToolName = Name };
        }
        catch (OverflowException ex)
        {
            throw new ToolExecutionException($"表达式计算溢出：{ex.Message}", ex) { ToolName = Name };
        }
        catch (DivideByZeroException ex)
        {
            throw new ToolExecutionException("表达式计算出现除以零。", ex) { ToolName = Name };
        }
    }

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>只读工具恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

}
