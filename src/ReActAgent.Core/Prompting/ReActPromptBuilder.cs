using System.Text;
using System.Text.Json;
using ReActAgent.Abstractions.Models;
using ReActAgent.Core.Reasoning;

namespace ReActAgent.Core.Prompting;

/// <summary>
/// 默认的系统提示词构建器。
/// </summary>
/// <remarks>
/// 提示词随推理模式而变：原生工具调用模式下工具清单由协议字段传递，
/// 提示词只需说明工作准则；文本协议模式下工具清单与调用格式必须写进提示词，
/// 因为模型只能看到纯文本。
/// </remarks>
public sealed class ReActPromptBuilder : IPromptBuilder
{
    private readonly ReActMode _mode;

    /// <summary>
    /// 使用给定的推理模式初始化构建器。
    /// </summary>
    /// <param name="mode">推理模式，决定提示词的内容形态。</param>
    public ReActPromptBuilder(ReActMode mode)
    {
        _mode = mode;
    }

    /// <summary>
    /// 构建系统提示词。
    /// </summary>
    /// <param name="tools">本次任务可用的工具定义集合。</param>
    /// <returns>系统提示词文本。</returns>
    public string BuildSystemPrompt(IReadOnlyList<ToolDefinition> tools)
    {
        var builder = new StringBuilder();

        if (_mode == ReActMode.Textual)
        {
            builder.AppendLine("你是一个遵循 ReAct 协议的智能体。请严格按照下面规定的格式回复，不要输出格式之外的内容。");
            builder.AppendLine();
            builder.AppendLine("可用工具：");
            builder.AppendLine(DescribeTools(tools));
            builder.AppendLine();
            builder.AppendLine("回复格式（Observation 由系统自动填入，你不需要输出）：");
            builder.AppendLine("Thought: <你的思考>");
            builder.AppendLine("Action: <工具名>");
            builder.AppendLine("Action Input: <JSON 参数对象>");
            builder.AppendLine("Final Answer: <最终答案>");
            builder.AppendLine();
            builder.AppendLine("规则：");
            builder.AppendLine("1. 需要外部信息或需要执行操作时，输出 Thought、Action、Action Input 三行后立即停止，等待系统回填 Observation。");
            builder.AppendLine("2. 信息足够时，只输出 Final Answer 一行，不要再输出 Action。");
            builder.AppendLine("3. 每次只调用一个工具；需要多个结果时按上述流程重复。");
            builder.AppendLine("4. Action Input 必须是合法 JSON 对象，字段名与工具参数定义一致。");
            builder.AppendLine("5. 工具返回错误时，请根据错误信息修正参数后重试；连续失败则在 Final Answer 中说明原因。");
        }
        else
        {
            builder.AppendLine("你是一个具备工具调用能力的智能体。");
            builder.AppendLine();
            builder.AppendLine("工作准则：");
            builder.AppendLine("1. 需要外部信息或需要执行操作时，直接发起工具调用，不要凭空猜测。");
            builder.AppendLine("2. 互相独立的工具可以在同一轮并行调用。");
            builder.AppendLine("3. 信息足够时直接给出最终答案，不要再发起工具调用。");
            builder.AppendLine("4. 工具返回错误时，根据错误信息调整参数后重试；连续失败则向用户说明原因。");
        }

        // 文本模式的工具清单已在上面写入，此处不再重复：
        // 同一份清单写两遍既白白消耗上下文 token，也会让模型看到两个工具列表。
        if (_mode != ReActMode.Textual && tools.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("可用工具：");
            builder.Append(DescribeTools(tools));
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// 把工具定义渲染为提示词中的清单文本。
    /// </summary>
    /// <param name="tools">工具定义集合。</param>
    /// <returns>渲染后的清单文本。</returns>
    private static string DescribeTools(IReadOnlyList<ToolDefinition> tools)
    {
        if (tools.Count == 0)
        {
            return "（当前没有可用工具，请直接回答用户问题）";
        }

        var builder = new StringBuilder();

        for (var i = 0; i < tools.Count; i++)
        {
            var tool = tools[i];
            builder.AppendLine($"{i + 1}. {tool.Function.Name} —— {tool.Function.Description}");
            builder.AppendLine($"   参数：{DescribeParameters(tool.Function.Parameters)}");
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// 把参数的 JSON Schema 压缩为紧凑的一行文本。
    /// </summary>
    /// <param name="schema">参数的 JSON Schema。</param>
    /// <returns>压缩后的参数字符串。</returns>
    /// <remarks>
    /// 提示词是逐 token 计费的，压缩后的 schema 能显著降低上下文开销，
    /// 同时仍保留参数名与必填项这些模型真正需要的信息。
    /// </remarks>
    private static string DescribeParameters(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return "{}";
        }

        var properties = schema.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object
            ? props
            : default;

        var required = schema.TryGetProperty("required", out var req) && req.ValueKind == JsonValueKind.Array
            ? req.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()).ToHashSet(StringComparer.Ordinal)
            : [];

        if (properties.ValueKind != JsonValueKind.Object || properties.EnumerateObject().Count() == 0)
        {
            return "{}";
        }

        var parts = new List<string>();

        foreach (var property in properties.EnumerateObject())
        {
            var type = property.Value.TryGetProperty("type", out var typeElement) && typeElement.ValueKind == JsonValueKind.String
                ? typeElement.GetString()
                : "any";

            var flag = required.Contains(property.Name) ? string.Empty : "?";
            parts.Add($"\"{property.Name}\": \"{type}{flag}\"");
        }

        return "{ " + string.Join(", ", parts) + " }";
    }
}
