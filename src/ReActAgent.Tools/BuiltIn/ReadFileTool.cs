using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Options;
namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 读取文件工具的参数。
/// </summary>
public sealed record ReadFileParameters
{
    /// <summary>
    /// 获取要读取的文件路径，相对于沙箱根目录。
    /// </summary>
    [Required]
    [Description("要读取的文件路径，相对于沙箱根目录，例如 notes/todo.md")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// 获取可选的最大读取字符数。
    /// </summary>
    [Description("可选的最大读取字符数，超出部分会被截断")]
    public int? MaxChars { get; init; }
}

/// <summary>
/// 读取沙箱内文件内容的工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>只读。会打开并读取文件，但不会修改任何内容。</para>
/// <para><b>权限与路径约束：</b>路径必须相对于沙箱根目录，
/// 规范化后越界或经由符号链接指向沙箱外时一律拒绝。</para>
/// <para><b>失败条件：</b>文件不存在、超过大小上限或路径越界时抛出
/// <see cref="ToolExecutionException"/>。</para>
/// </remarks>
[Tool]
public sealed class ReadFileTool : ToolBase<ReadFileParameters>, IToolRiskMetadata
{
    private readonly SandboxPathResolver _resolver;
    private readonly ToolOptions _options;

    /// <summary>
    /// 使用给定的工具配置初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供沙箱根目录与大小上限。</param>
    public ReadFileTool(ToolOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _resolver = new SandboxPathResolver(options.SandboxRoot);
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "read_file";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "读取沙箱内的文本文件内容。路径必须相对于沙箱根目录，越界路径会被拒绝。";

    /// <summary>
    /// 读取文件内容。
    /// </summary>
    /// <param name="parameters">工具参数，包含文件路径与可选的截断长度。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>文件内容文本。</returns>
    /// <exception cref="ToolExecutionException">路径越界、文件不存在或读取失败时抛出。</exception>
    protected override async Task<string> ExecuteAsync(ReadFileParameters parameters, CancellationToken ct)
    {
        var path = _resolver.Resolve(parameters.Path);

        if (!File.Exists(path))
        {
            throw new ToolExecutionException($"文件不存在：{parameters.Path}");
        }

        var info = new FileInfo(path);
        if (info.Length > _options.MaxFileSizeBytes)
        {
            throw new ToolExecutionException(
                $"文件过大（{info.Length} 字节），超过上限 {_options.MaxFileSizeBytes} 字节，拒绝读取。");
        }

        string content;
        try
        {
            content = await File.ReadAllTextAsync(path, Encoding.UTF8, ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new ToolExecutionException($"读取文件失败：{ex.Message}", ex) { ToolName = Name };
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ToolExecutionException($"没有权限读取该文件。", ex) { ToolName = Name };
        }

        if (parameters.MaxChars is > 0 && content.Length > parameters.MaxChars)
        {
            content = string.Concat(content.AsSpan(0, parameters.MaxChars.Value), $"...[已截断，原始长度 {content.Length} 字符]");
        }

        return content;
    }

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>只读工具恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

}
