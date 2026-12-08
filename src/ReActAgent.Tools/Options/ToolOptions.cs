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
    /// 获取或设置搜索服务的端点地址。
    /// </summary>
    /// <remarks>
    /// <para>留空表示不启用搜索工具。端点域名必须在 <see cref="AllowedHosts"/> 白名单内。</para>
    /// <para>请求会带上 <c>q</c> 与 <c>format=json</c> 两个查询参数。</para>
    /// </remarks>
    public string SearchEndpoint { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置搜索服务的访问凭据。
    /// </summary>
    /// <remarks>
    /// 留空表示无需鉴权。该值不得写入日志、轨迹文件或异常信息。
    /// </remarks>
    public string SearchApiKey { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置携带凭据的请求头名称。
    /// </summary>
    public string SearchApiKeyHeader { get; set; } = "X-API-Key";

    /// <summary>
    /// 获取或设置凭据值的前缀。
    /// </summary>
    /// <remarks>
    /// 需要 <c>Bearer</c> 之类的前缀时填 <c>"Bearer "</c>。
    /// </remarks>
    public string SearchApiKeyPrefix { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置单次搜索最多返回多少条结果。
    /// </summary>
    public int SearchMaxResults { get; set; } = 5;

    /// <summary>
    /// 获取或设置搜索请求的超时秒数。
    /// </summary>
    public int SearchTimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// 获取或设置是否启用向用户提问的工具。
    /// </summary>
    /// <remarks>
    /// <para>默认启用。启用后模型在信息不足时可以主动提问，
    /// Agent 会进入挂起状态等待人工输入。</para>
    /// <para>宿主必须能处理 <see cref="Abstractions.Models.AgentRunState.Suspended"/>：
    /// 不处理挂起状态的宿主会让会话停在等待输入的状态。</para>
    /// </remarks>
    public bool EnableAskUserTool { get; set; } = true;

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
    /// <para>黑名单按命令名匹配，命中即拒绝执行。默认已包含删除与关机类危险命令，
    /// 以及 shell 解释器与进程启动器——后者是绕过命令名黑名单的通用入口
    /// （例如 <c>sh -c "rm -rf /"</c>）。</para>
    /// <para>黑名单按**命令名**匹配，因此挡不住参数层面的破坏性用法
    /// （<c>find -delete</c>、<c>sed -i</c>、<c>python -c</c>）。
    /// 需要这类约束时改用 <see cref="ShellAllowedCommands"/> 允许列表。</para>
    /// </remarks>
    public IList<string> ShellCommandBlacklist { get; } =
    [
        "rm", "rmdir", "del", "format", "mkfs", "shutdown", "reboot", "halt",
        "dd", "chown", "chmod", "kill", "killall", "mv", "curl", "wget",

        // 解释器与进程启动器：它们能把任意命令包在参数里执行，
        // 是命令名黑名单最常见的绕过入口。
        "sh", "bash", "zsh", "dash", "ksh", "csh", "tcsh",
        "env", "xargs", "nohup", "setsid",
        "sudo", "doas", "timeout", "nice", "ionice",

        // eval 与 exec 是 shell 内建：它们不是可独立启动的可执行文件，
        // 列入黑名单主要是让"黑名单覆盖了解释器入口"这句话成立。
        "eval", "exec",
    ];

    /// <summary>
    /// 获取 Shell 工具的命令允许列表。
    /// </summary>
    /// <remarks>
    /// <para>列表为空时（默认）沿用 <see cref="ShellCommandBlacklist"/> 的黑名单语义。</para>
    /// <para>列表非空时启用**允许列表模式**：只有名单内的命令名可以执行，
    /// 黑名单让位于这份显式授权。此时命令是否危险完全由名单决定，
    /// 因此需要多严有多严——参数层面的破坏性用法也挡得住。</para>
    /// <para>命令名按不含目录的文件名匹配，忽略大小写。</para>
    /// </remarks>
    public IList<string> ShellAllowedCommands { get; } = [];
}
