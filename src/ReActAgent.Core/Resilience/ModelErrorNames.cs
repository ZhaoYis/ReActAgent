using ReActAgent.Abstractions.Exceptions;

namespace ReActAgent.Core.Resilience;

/// <summary>
/// 模型调用失败的稳定错误身份。
/// </summary>
/// <remarks>
/// <para>这些标识会写入轨迹，用于统计与告警；
/// 一旦发布即视为对外契约，不随文案调整而改变。</para>
/// <para>分类只依据异常类型与 HTTP 状态码，不解析错误正文：
/// 正文由各服务商自由撰写，不能作为分类依据。</para>
/// </remarks>
public static class ModelErrorNames
{
    /// <summary>
    /// 服务端限流。
    /// </summary>
    public const string RateLimited = "model_rate_limited";

    /// <summary>
    /// 鉴权失败。
    /// </summary>
    public const string Unauthorized = "model_unauthorized";

    /// <summary>
    /// 地址或模型名不存在。
    /// </summary>
    public const string NotFound = "model_not_found";

    /// <summary>
    /// 服务端错误。
    /// </summary>
    public const string ServerError = "model_server_error";

    /// <summary>
    /// 网络故障，没有拿到服务端响应。
    /// </summary>
    public const string Network = "model_network_error";

    /// <summary>
    /// 响应不符合协议约定。
    /// </summary>
    public const string Protocol = "model_protocol_error";

    /// <summary>
    /// 未归类的模型调用失败。
    /// </summary>
    public const string Unknown = "model_error";

    /// <summary>
    /// 把异常归类为稳定的失败身份。
    /// </summary>
    /// <param name="exception">待归类的异常。</param>
    /// <returns>失败身份标识。</returns>
    public static string Classify(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception switch
        {
            ProtocolException => Protocol,
            ModelInvocationException { StatusCode: 429 } => RateLimited,
            ModelInvocationException { StatusCode: 401 or 403 } => Unauthorized,
            ModelInvocationException { StatusCode: 404 } => NotFound,
            ModelInvocationException { StatusCode: >= 500 } => ServerError,
            ModelInvocationException { StatusCode: null } => Network,
            _ => Unknown,
        };
    }
}
