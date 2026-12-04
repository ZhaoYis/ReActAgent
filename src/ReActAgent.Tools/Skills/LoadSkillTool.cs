using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Skills;

namespace ReActAgent.Tools.Skills;

/// <summary>
/// 加载技能说明的工具参数。
/// </summary>
public sealed record LoadSkillParameters
{
    /// <summary>
    /// 获取要加载的技能名称。
    /// </summary>
    [Required]
    [Description("要加载的技能名称，取自系统提示词中的可用技能清单")]
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// 获取可选的附带资源相对路径。
    /// </summary>
    /// <remarks>
    /// 留空表示只加载技能正文。资源读取默认关闭，开启后也只允许技能目录内的相对路径。
    /// </remarks>
    [Description("可选的技能附带资源相对路径，例如 references/api.md；默认只加载正文")]
    public string? Resource { get; init; }
}

/// <summary>
/// 加载指定技能的完整说明的工具。
/// </summary>
/// <remarks>
/// <para><b>作用：</b>系统提示词只包含技能的名称与用途说明（渐进式披露），
/// 正文按需通过本工具加载，避免一次性把全部技能正文塞进上下文。</para>
/// <para><b>副作用：</b>只读。会读取技能包内的文件，但不会修改任何内容。</para>
/// <para><b>权限与路径约束：</b>只接受**技能名称**，不接受任意路径；
/// 附带资源必须是相对路径且规范化后仍位于技能目录内，符号链接一律拒绝。</para>
/// <para><b>失败条件：</b>技能不存在、资源未开放、资源路径越界或读取失败时抛出
/// <see cref="ToolExecutionException"/>，由执行器转换为错误观测回喂模型。</para>
/// </remarks>
[Tool]
public sealed class LoadSkillTool : ToolBase<LoadSkillParameters>, ITransientObservationTool
{
    private const int MaxResourceBytes = 1024 * 1024;

    private readonly ISkillProvider _skills;
    private readonly SkillOptions _options;

    /// <summary>
    /// 使用给定的技能来源与配置初始化工具。
    /// </summary>
    /// <param name="skills">技能来源。</param>
    /// <param name="options">技能配置，提供资源开关与长度上限。</param>
    /// <exception cref="ArgumentNullException">任一参数为 <see langword="null"/> 时抛出。</exception>
    public LoadSkillTool(ISkillProvider skills, SkillOptions options)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(options);

        _skills = skills;
        _options = options;
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "load_skill";

    /// <summary>
    /// 获取该工具的观测是否只在本次任务内有效。
    /// </summary>
    /// <remarks>
    /// 技能正文体积大且只在当前任务里有意义：写进会话历史后，
    /// 它会在后续每一轮持续占用上下文，与滚动摘要的成本互相放大。
    /// 因此正文只在本次任务内可见，会话历史里只留占位说明，
    /// 模型需要时可再次调用本工具重新加载。
    /// </remarks>
    public bool KeepsObservationTransient => true;

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "加载指定技能的完整说明正文。技能清单在系统提示词中；当你判断某个技能适用于当前任务时，"
        + "用技能名称调用本工具获取详细步骤，然后按说明执行。";

    /// <summary>
    /// 加载技能说明。
    /// </summary>
    /// <param name="parameters">工具参数，包含技能名称与可选的资源相对路径。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>技能说明文本。</returns>
    /// <exception cref="ToolExecutionException">技能不存在、资源未开放、路径越界或读取失败时抛出。</exception>
    protected override Task<string> ExecuteAsync(LoadSkillParameters parameters, CancellationToken ct)
    {
        var name = parameters.Name?.Trim();

        if (string.IsNullOrEmpty(name))
        {
            throw new ToolExecutionException("技能名称不能为空。", null) { ToolName = Name };
        }

        var skill = _skills.Find(name);

        if (skill is null)
        {
            throw new ToolExecutionException(
                $"未找到技能 '{name}'。可用技能：{DescribeAvailable()}。", null)
            {
                ToolName = Name,
            };
        }

        if (string.IsNullOrWhiteSpace(parameters.Resource))
        {
            return Task.FromResult(FormatSkill(skill));
        }

        return Task.FromResult(LoadResource(skill, parameters.Resource.Trim()));
    }

    /// <summary>
    /// 渲染技能说明。
    /// </summary>
    /// <param name="skill">技能。</param>
    /// <returns>面向模型的说明文本。</returns>
    private static string FormatSkill(AgentSkill skill)
    {
        var builder = new StringBuilder();

        builder.Append("# 技能：").Append(skill.Name).AppendLine();
        builder.Append(skill.Description).AppendLine();
        builder.AppendLine();

        if (skill.Body.Length > 0)
        {
            builder.Append(skill.Body);
        }
        else
        {
            builder.Append("（该技能没有额外的说明正文）");
        }

        if (skill.Resources.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine();
            builder.Append("该技能附带的资源文件：");
            foreach (var resource in skill.Resources)
            {
                builder.Append("- ").AppendLine(resource);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// 读取技能的附带资源。
    /// </summary>
    /// <param name="skill">技能。</param>
    /// <param name="resource">资源相对路径。</param>
    /// <returns>资源内容文本。</returns>
    /// <exception cref="ToolExecutionException">资源未开放、路径非法、越界或读取失败时抛出。</exception>
    private string LoadResource(AgentSkill skill, string resource)
    {
        if (!_options.ExposeResources)
        {
            throw new ToolExecutionException(
                "技能附带资源的读取当前处于关闭状态，只能加载技能正文。", null)
            {
                ToolName = Name,
            };
        }

        if (skill.SourcePath is null)
        {
            throw new ToolExecutionException($"技能 '{skill.Name}' 没有可用的来源路径。", null) { ToolName = Name };
        }

        if (Path.IsPathRooted(resource))
        {
            throw new ToolExecutionException(
                $"只允许使用相对于技能目录的资源路径，收到绝对路径 '{resource}'。", null)
            {
                ToolName = Name,
            };
        }

        var skillDirectory = Path.GetDirectoryName(skill.SourcePath)!;
        var target = Path.GetFullPath(Path.Combine(skillDirectory, resource));
        var realDirectory = PathSafety.ResolveRealPath(skillDirectory);

        if (!PathSafety.IsInsideRoot(target, skillDirectory) || !PathSafety.IsInsideRoot(PathSafety.ResolveRealPath(target), realDirectory))
        {
            throw new ToolExecutionException(
                $"资源路径 '{resource}' 超出技能 '{skill.Name}' 的目录范围，已被拒绝。", null)
            {
                ToolName = Name,
            };
        }

        if (PathSafety.IsSymbolicLink(target))
        {
            throw new ToolExecutionException(
                $"资源路径 '{resource}' 是符号链接，已被拒绝。", null)
            {
                ToolName = Name,
            };
        }

        if (!File.Exists(target))
        {
            throw new ToolExecutionException(
                $"资源 '{resource}' 不存在。可用资源：{string.Join("、", skill.Resources)}。", null)
            {
                ToolName = Name,
            };
        }

        var info = new FileInfo(target);

        if (info.Length > MaxResourceBytes)
        {
            throw new ToolExecutionException(
                $"资源 '{resource}' 超过 {MaxResourceBytes} 字节，拒绝读取。", null)
            {
                ToolName = Name,
            };
        }

        string content;

        try
        {
            content = File.ReadAllText(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ToolExecutionException($"读取资源 '{resource}' 失败：{ex.Message}", ex) { ToolName = Name };
        }

        var builder = new StringBuilder();
        builder.Append("# 技能资源：").Append(skill.Name).Append(" / ").AppendLine(resource);
        builder.Append(content);

        return builder.ToString();
    }

    /// <summary>
    /// 描述当前可用的技能，供错误信息使用。
    /// </summary>
    /// <returns>技能名清单；没有技能时返回提示语。</returns>
    private string DescribeAvailable()
    {
        var skills = _skills.List();

        return skills.Count == 0
            ? "（当前没有可用技能）"
            : string.Join("、", skills.Select(skill => skill.Name));
    }
}
