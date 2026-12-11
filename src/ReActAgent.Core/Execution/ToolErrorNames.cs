namespace ReActAgent.Core.Execution;

/// <summary>
/// 工具执行失败的稳定错误身份。
/// </summary>
public static class ToolErrorNames
{
    /// <summary>
    /// 工具不存在于注册表中。
    /// </summary>
    public const string NotFound = "tool_not_found";

    /// <summary>
    /// 工具执行超时。
    /// </summary>
    public const string Timeout = "tool_timeout";

    /// <summary>
    /// 工具主动抛出执行失败。
    /// </summary>
    public const string Failed = "tool_failed";

    /// <summary>
    /// 工具抛出未预期异常。
    /// </summary>
    public const string Unexpected = "tool_unexpected";

    /// <summary>
    /// 调用被宿主的生命周期钩子拒绝。
    /// </summary>
    public const string DeniedByHook = "tool_denied_by_hook";

    /// <summary>
    /// 调用未获人工确认。
    /// </summary>
    public const string DeniedByApproval = "tool_denied_by_approval";

    /// <summary>
    /// 工具需要在执行前等待 HTTP 用户授权。
    /// </summary>
    public const string ApprovalRequired = "tool_approval_required";

    /// <summary>
    /// 工具需要人工输入才能继续。
    /// </summary>
    /// <remarks>
    /// 这不是失败：Agent 据此进入挂起状态，等待宿主补上人工输入后继续。
    /// </remarks>
    public const string UserInputRequired = "user_input_required";
}
