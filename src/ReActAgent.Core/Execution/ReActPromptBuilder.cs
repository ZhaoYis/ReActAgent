using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Execution;

/// <summary>
/// 默认的系统提示词构建器。
/// </summary>
public sealed class ReActPromptBuilder : IPromptBuilder
{
    private readonly ReActMode _mode;
    private readonly ISkillProvider? _skills;

    /// <summary>
    /// 使用运行参数中的推理模式初始化构建器。
    /// </summary>
    /// <param name="options">运行参数；推理模式决定提示词的内容形态。</param>
    /// <param name="skills">可选技能来源；提供技能时将技能清单并入系统提示词。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public ReActPromptBuilder(IOptions<AgentOptions> options, ISkillProvider? skills = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _mode = options.Value.Mode;
        _skills = skills;
    }

    /// <summary>
    /// 构建系统提示词。
    /// </summary>
    /// <param name="tools">本次任务可用的工具定义集合。</param>
    /// <returns>系统提示词文本。</returns>
    public string BuildSystemPrompt(IReadOnlyList<ToolDefinition> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);

        var builder = new StringBuilder();
        AppendRole(builder);
        AppendTextualFormat(builder);
        AppendWorkRules(builder);
        AppendTools(builder, tools);
        AppendSkills(builder);

        return builder.ToString().TrimEnd();
    }

    private void AppendRole(StringBuilder builder)
    {
        builder.AppendLine(_mode == ReActMode.Textual
            ? "你是一个遵循 ReAct 协议的智能体。请严格按照下面规定的格式回复，不要输出格式之外的内容。"
            : "你是一个具备工具调用能力的智能体。");
        builder.AppendLine();
    }

    private void AppendTextualFormat(StringBuilder builder)
    {
        if (_mode != ReActMode.Textual)
        {
            return;
        }

        // 文本协议下模型看不到 tools 字段，调用格式必须写进提示词。
        builder.AppendLine("【回复格式】");
        builder.AppendLine("Observation 由系统自动填入，你不需要输出。");
        builder.AppendLine("Thought: <你的思考>");
        builder.AppendLine("Action: <工具名>");
        builder.AppendLine("Action Input: <JSON 参数对象>");
        builder.AppendLine("Final Answer: <最终答案>");
        builder.AppendLine();
    }

    private void AppendWorkRules(StringBuilder builder)
    {
        builder.AppendLine("【工作准则】");

        // 共用准则放在前面：两种推理模式的差异只在"如何发起行动"，
        // 其余要求完全一致，分开写只会让措辞逐渐漂移。
        var rules = new List<string>
        {
            "需要外部信息或需要执行操作时，不要凭空猜测——先取得依据再回答。",
            "信息足够时直接给出最终答案，不要再发起工具调用。",
            "工具返回错误时，根据错误信息调整参数后重试；连续失败则向用户说明原因。",
        };

        rules.AddRange(_mode == ReActMode.Textual
            ?
            [
                "输出 Thought、Action、Action Input 三行后立即停止，等待系统回填 Observation。",
                "每次只调用一个工具；需要多个结果时按上述流程重复。",
                "Action Input 必须是合法 JSON 对象，字段名与工具参数定义一致。",
            ]
            : ["互相独立的工具可以在同一轮并行调用。"]);

        for (var i = 0; i < rules.Count; i++)
        {
            builder.AppendLine($"{i + 1}. {rules[i]}");
        }
    }

    private void AppendTools(StringBuilder builder, IReadOnlyList<ToolDefinition> tools)
    {
        if (_mode != ReActMode.Textual && tools.Count == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine();
        if (tools.Count == 0)
        {
            builder.AppendLine("（当前没有可用工具，请直接回答用户问题）");
        }

        builder.AppendLine("可用工具：");
        for (var i = 0; i < tools.Count; i++)
        {
            var tool = tools[i];
            builder.AppendLine($"{i + 1}. {tool.Function.Name} —— {tool.Function.Description}");
            builder.AppendLine($"   参数：{DescribeParameters(tool.Function.Parameters)}");
        }
    }

    private void AppendSkills(StringBuilder builder)
    {
        var skills = _skills?.List();
        if (skills is null || skills.Count == 0)
        {
            return;
        }

        var listedSkills = skills.Where(skill => !string.IsNullOrWhiteSpace(skill.Description)).ToArray();
        if (listedSkills.Length == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine();
        builder.AppendLine("可用技能：");
        for (var i = 0; i < listedSkills.Length; i++)
        {
            builder.AppendLine($"{i + 1}. {listedSkills[i].Name} —— {listedSkills[i].Description}");
        }

        builder.AppendLine("（需要某个技能的详细步骤时，调用 load_skill 工具并传入技能名。若已加载过，请直接按说明执行，不要重复调用。）");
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
            ? req.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString())
                .ToHashSet(StringComparer.Ordinal)
            : [];

        if (properties.ValueKind != JsonValueKind.Object || !properties.EnumerateObject().Any())
        {
            return "{}";
        }

        var parts = new List<string>();

        foreach (var property in properties.EnumerateObject())
        {
            var type = property.Value.TryGetProperty("type", out var typeElement) &&
                       typeElement.ValueKind == JsonValueKind.String
                ? typeElement.GetString()
                : "any";

            // 可选项显式标注："string?" 这种伪 schema 容易被模型当成字面量类型名。
            var typeText = required.Contains(property.Name) ? type : $"{type}（可选）";
            parts.Add($"\"{property.Name}\": \"{typeText}\"");
        }

        return "{ " + string.Join(", ", parts) + " }";
    }
}
