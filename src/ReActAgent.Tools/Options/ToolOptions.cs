namespace ReActAgent.Tools.Options;

/// <summary>
/// 配置内置工具的可用范围与安全约束。
/// </summary>
/// <remarks>
/// 对应配置文件的 <c>Tools</c> 段。所有涉及文件、网络与进程的工具都受本段约束，
/// 默认值取向是"默认关闭、显式开启"。
/// </remarks>
public sealed class ToolOptions
{
    /// <summary>
    /// 配置文件中的配置段名称。
    /// </summary>
    public const string SectionName = "Tools";

    /// <summary>
    /// 获取或设置文件工具的沙箱根目录。
    /// </summary>
    /// <remarks>
    /// 所有文件访问都会被规范化后校验是否落在该目录内，越界一律拒绝。
    /// </remarks>
    public string SandboxRoot { get; set; } = "./.sandbox";

    /// <summary>
    /// 获取 HTTP 工具允许访问的域名白名单。
    /// </summary>
    /// <remarks>
    /// 列表为空时表示完全禁用 HTTP 工具。
    /// 子域名以 <c>*.</c> 前缀形式匹配，例如 <c>*.example.com</c>。
    /// </remarks>
    public IList<string> AllowedHosts { get; } = [];

    /// <summary>
    /// 获取 HTTP 工具允许使用的请求方法。
    /// </summary>
    /// <remarks>
    /// <para>默认只允许只读方法，避免对第三方产生不可逆的副作用。
    /// 需要写入能力时必须显式配置，例如 <c>["GET", "HEAD", "POST"]</c>。</para>
    /// <para>白名单之外的请求方法一律被拒绝，与域名白名单共同构成安全边界。</para>
    /// </remarks>
    public IList<string> AllowedMethods { get; } = ["GET", "HEAD"];

    /// <summary>
    /// 获取或设置是否启用 Shell 工具。
    /// </summary>
    /// <remarks>
    /// 默认关闭。Shell 工具能执行任意进程，必须由使用者显式开启并自行承担风险。
    /// </remarks>
    public bool EnableShellTool { get; set; }

    /// <summary>
    /// 获取或设置文件工具允许读取的最大文件字节数。
    /// </summary>
    public int MaxFileSizeBytes { get; set; } = 1_048_576;

    /// <summary>
    /// 获取或设置 HTTP 工具的单次请求超时秒数。
    /// </summary>
    public int HttpTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// 获取或设置 HTTP 响应体写入观测的最大字符数。
    /// </summary>
    public int MaxHttpResponseChars { get; set; } = 20_000;

    /// <summary>
    /// 获取或设置 Shell 命令的执行超时秒数。
    /// </summary>
    public int ShellTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// 获取 Shell 工具的命令黑名单。
    /// </summary>
    /// <remarks>
    /// 黑名单按命令名匹配，命中即拒绝执行。默认已包含删除与关机类危险命令。
    /// </remarks>
    public IList<string> ShellCommandBlacklist { get; } =
    [
        "rm", "rmdir", "del", "format", "mkfs", "shutdown", "reboot", "halt",
        "dd", "chown", "chmod", "kill", "killall", "mv", "curl", "wget",
    ];
}
