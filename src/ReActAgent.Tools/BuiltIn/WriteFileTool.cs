using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Options;
namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 写入文件工具的参数。
/// </summary>
public sealed record WriteFileParameters
{
    /// <summary>
    /// 获取要写入的文件路径，相对于沙箱根目录。
    /// </summary>
    [Required]
    [Description("要写入的文件路径，相对于沙箱根目录，例如 notes/todo.md")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// 获取要写入的文本内容。
    /// </summary>
    [Required]
    [Description("要写入文件的文本内容")]
    public string Content { get; init; } = string.Empty;

    /// <summary>
    /// 获取是否追加到文件末尾而不是覆盖。
    /// </summary>
    [Description("为 true 时追加到文件末尾，否则覆盖整个文件")]
    public bool Append { get; init; }
}

/// <summary>
/// 向沙箱内文件写入内容的工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>有。会创建或修改沙箱内的文件。</para>
/// <para><b>权限与路径约束：</b>路径必须相对于沙箱根目录，
/// 规范化后越界或经由符号链接指向沙箱外时一律拒绝。</para>
/// <para><b>失败条件：</b>路径越界、目录不存在或写入失败时抛出
/// <see cref="ToolExecutionException"/>。</para>
/// </remarks>
[Tool]
public sealed class WriteFileTool : ToolBase<WriteFileParameters>, IToolRiskMetadata
{
    private readonly SandboxPathResolver _resolver;
    private readonly ToolOptions _options;

    /// <summary>
    /// 使用给定的工具配置初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供沙箱根目录与大小上限。</param>
    public WriteFileTool(ToolOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _resolver = new SandboxPathResolver(options.SandboxRoot);
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "write_file";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "向沙箱内的文本文件写入内容。路径必须相对于沙箱根目录，越界路径会被拒绝。";

    /// <summary>
    /// 写入文件内容。
    /// </summary>
    /// <param name="parameters">工具参数，包含路径、内容与追加标志。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>写入结果说明。</returns>
    /// <exception cref="ToolExecutionException">路径越界或写入失败时抛出。</exception>
    protected override async Task<string> ExecuteAsync(WriteFileParameters parameters, CancellationToken ct)
    {
        var path = _resolver.Resolve(parameters.Path);

        var content = parameters.Content;
        if (parameters.Append && File.Exists(path))
        {
            var existing = await File.ReadAllTextAsync(path, Encoding.UTF8, ct).ConfigureAwait(false);
            content = existing + content;
        }

        if (Encoding.UTF8.GetByteCount(content) > _options.MaxFileSizeBytes)
        {
            throw new ToolExecutionException(
                $"待写入内容超过上限 {_options.MaxFileSizeBytes} 字节，拒绝写入。");
        }

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(path, content, Encoding.UTF8, ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new ToolExecutionException($"写入文件失败：{ex.Message}", ex) { ToolName = Name };
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ToolExecutionException($"没有权限写入该文件。", ex) { ToolName = Name };
        }

        return $"已写入文件 {parameters.Path}，共 {content.Length} 个字符。";
    }
    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>写文件恒为 <see cref="ToolRisk.Mutating"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.Mutating;

}
