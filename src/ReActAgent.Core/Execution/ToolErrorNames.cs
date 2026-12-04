namespace ReActAgent.Core.Execution;

/// <summary>
/// 工具执行失败的稳定错误身份。
/// </summary>
/// <remarks>
/// <para>这些标识会写入轨迹，用于统计与告警；
/// 一旦发布即视为对外契约，不随文案调整而改变。</para>
/// <para>面向用户的说明在工具结果正文里，与本标识分离：
/// 标识供机器消费，说明供人和模型阅读。</para>
/// </remarks>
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
    /// 工具需要人工输入才能继续。
    /// </summary>
    /// <remarks>
    /// 这不是失败：Agent 据此进入挂起状态，等待宿主补上人工输入后继续。
    /// </remarks>
    public const string UserInputRequired = "user_input_required";
}
