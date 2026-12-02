using Microsoft.Extensions.Logging;
using ReActAgent.Abstractions;
using ReActAgent.Abstractions.Models;

namespace ReActAgent.Core.Soul;

/// <summary>
/// 按配置装配智能体人设的来源。
/// </summary>
/// <remarks>
/// <para><b>取值优先级：</b>人设文件 &gt; 内置人设。</para>
/// <para><b>不做解析：</b>人设文件的内容<b>整体</b>作为人设正文，
/// 不拆解、不改写——用户写什么就是什么。</para>
/// <para><b>线程安全：</b>人设在构造期装载并缓存，之后只读，可并发使用。</para>
/// <para><b>失败语义：</b>文件缺失或超限时记录告警并回落到内置人设，
/// 不让宿主因配置问题启动失败。</para>
/// </remarks>
public sealed class SoulProvider : ISoulProvider
{
    private readonly AgentSoul? _soul;

    /// <summary>
    /// 使用给定的配置装配人设。
    /// </summary>
    /// <param name="options">人设配置，提供启用开关与文件路径。</param>
    /// <param name="logger">可选的日志记录器，用于记录文件装载失败的原因。</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 <see langword="null"/> 时抛出。</exception>
    public SoulProvider(SoulOptions options, ILogger<SoulProvider>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _soul = Resolve(options, logger);
    }

    /// <summary>
    /// 获取当前生效的人设。
    /// </summary>
    /// <returns>装配好的人设；未启用时返回 <see langword="null"/>。</returns>
    public AgentSoul? Current() => _soul;

    /// <summary>
    /// 按优先级解析出最终生效的人设。
    /// </summary>
    /// <param name="options">人设配置。</param>
    /// <param name="logger">可选的日志记录器。</param>
    /// <returns>解析出的人设；未启用时返回 <see langword="null"/>。</returns>
    /// <remarks>
    /// 人设正文在<b>装载时</b>就完成截断：正文属于不可信输入，
    /// 边界放在装载处，调用方拿到的就一定是可以直接放进提示词的文本。
    /// </remarks>
    private static AgentSoul? Resolve(SoulOptions options, ILogger<SoulProvider>? logger)
    {
        if (!options.Enabled)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(options.Path))
        {
            var result = SoulFileReader.TryRead(options.Path, options.MaxFileBytes);

            if (result.IsSuccess)
            {
                logger?.LogInformation("已装载人设文件 {Path}。", result.ResolvedPath);

                return Create(result.Description);
            }

            logger?.LogWarning("人设文件装载失败（{Error}），已回落到内置人设。", result.Error);
        }

        return DefaultSoul.Create();
    }

    /// <summary>
    /// 用一段正文构造人设，并按上限截断。
    /// </summary>
    /// <param name="description">人设正文。</param>
    /// <returns>人设。</returns>
    private static AgentSoul Create(string description)
    {
        var text = description.Trim();

        if (text.Length > AgentSoul.MaxDescriptionChars)
        {
            text = string.Concat(text.AsSpan(0, AgentSoul.MaxDescriptionChars), "…（已截断）");
        }

        return new AgentSoul { Description = text };
    }
}
