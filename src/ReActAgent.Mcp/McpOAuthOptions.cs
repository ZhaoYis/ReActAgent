using System.Diagnostics.CodeAnalysis;

namespace ReActAgent.Mcp;

/// <summary>
/// 描述 MCP HTTP 传输使用的 OAuth 客户端参数。
/// </summary>
/// <remarks>
/// 授权服务器地址不由本配置指定：MCP 规范要求客户端从服务端返回的
/// 受保护资源元数据中发现授权服务器，指定地址会绕过该校验。
/// </remarks>
public sealed class McpOAuthOptions
{
    /// <summary>
    /// 获取或设置 OAuth 客户端标识。
    /// </summary>
    /// <remarks>
    /// 留空表示尝试动态客户端注册。
    /// </remarks>
    public string? ClientId { get; set; }

    /// <summary>
    /// 获取或设置 OAuth 客户端密钥。
    /// </summary>
    /// <remarks>
    /// 公共客户端（仅用 PKCE）不需要该值。
    /// 密钥应通过 <see cref="ClientSecretEnvironmentVariable"/> 指向的环境变量提供，
    /// 直接写在本项里只适合本地开发的临时场景。
    /// </remarks>
    public string? ClientSecret { get; set; }

    /// <summary>
    /// 获取或设置存放 OAuth 客户端密钥的环境变量名。
    /// </summary>
    /// <remarks>
    /// 设置后优先从该环境变量读取密钥；环境变量缺失时回退到
    /// <see cref="ClientSecret"/>。这样配置文件里可以只留变量名，不留密钥本身。
    /// </remarks>
    public string? ClientSecretEnvironmentVariable { get; set; }

    /// <summary>
    /// 获取或设置 OAuth 回调地址。
    /// </summary>
    /// <remarks>
    /// 必填：授权码需要回传到该地址换取令牌。
    /// </remarks>
    public string? RedirectUri { get; set; }

    /// <summary>
    /// 获取要申请的 OAuth 作用域。
    /// </summary>
    /// <remarks>
    /// 服务端能自行提供作用域信息时该配置可留空。
    /// </remarks>
    public IList<string> Scopes { get; } = [];
}
