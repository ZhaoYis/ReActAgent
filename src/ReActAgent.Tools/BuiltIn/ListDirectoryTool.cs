using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Exceptions;
using ReActAgent.Abstractions.Models;
using ReActAgent.Tools.Options;
namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 列目录工具的参数。
/// </summary>
public sealed record ListDirectoryParameters
{
    /// <summary>
    /// 要列出的目录路径，相对于沙箱根目录。
    /// </summary>
    [Required]
    [Description("要列出的目录路径，相对于沙箱根目录，留空表示根目录")]
    public string Path { get; init; } = string.Empty;
}

/// <summary>
/// 列出沙箱内目录内容的工具。
/// </summary>
/// <remarks>
/// <para><b>副作用：</b>无。只读取目录项，不修改任何内容。</para>
/// <para><b>权限与路径约束：</b>路径必须相对于沙箱根目录，越界一律拒绝。</para>
/// <para><b>失败条件：</b>目录不存在或路径越界时抛出 <see cref="ToolExecutionException"/>。</para>
/// </remarks>
[Tool]
public sealed class ListDirectoryTool : ToolBase<ListDirectoryParameters>, IToolRiskMetadata
{
    private readonly SandboxPathResolver _resolver;

    /// <summary>
    /// 使用给定的工具配置初始化工具。
    /// </summary>
    /// <param name="options">工具配置，提供沙箱根目录。</param>
    public ListDirectoryTool(ToolOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _resolver = new SandboxPathResolver(options.SandboxRoot);
    }

    /// <summary>
    /// 获取工具名称。
    /// </summary>
    public override string Name => "list_directory";

    /// <summary>
    /// 获取工具用途说明。
    /// </summary>
    public override string Description =>
        "列出沙箱内某个目录下的文件与子目录。路径必须相对于沙箱根目录，越界路径会被拒绝。";

    /// <summary>
    /// 列出目录内容。
    /// </summary>
    /// <param name="parameters">工具参数，包含目录路径。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>目录内容清单文本。</returns>
    /// <exception cref="ToolExecutionException">目录不存在或路径越界时抛出。</exception>
    protected override Task<string> ExecuteAsync(ListDirectoryParameters parameters, CancellationToken ct)
    {
        var path = _resolver.Resolve(parameters.Path);

        if (!Directory.Exists(path))
        {
            throw new ToolExecutionException($"目录不存在：{parameters.Path}");
        }

        var entries = Directory.GetFileSystemEntries(path)
            .OrderBy(entry => Path.GetFileName(entry), StringComparer.Ordinal)
            .Select(entry => Directory.Exists(entry)
                ? $"[目录] {Path.GetFileName(entry)}"
                : $"[文件] {Path.GetFileName(entry)}（{new FileInfo(entry).Length} 字节）");

        var text = string.Join(Environment.NewLine, entries);
        return Task.FromResult(string.IsNullOrEmpty(text) ? "（空目录）" : text);
    }

    /// <summary>
    /// 获取本次调用的风险等级。
    /// </summary>
    /// <param name="call">待评估的工具调用。</param>
    /// <returns>只读工具恒为 <see cref="ToolRisk.ReadOnly"/>。</returns>
    public ToolRisk GetRisk(ToolCall call) => ToolRisk.ReadOnly;

}
