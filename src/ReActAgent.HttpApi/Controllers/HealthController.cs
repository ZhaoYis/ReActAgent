using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ReActAgent.HttpApi.Contracts;

namespace ReActAgent.HttpApi.Controllers;

/// <summary>
/// 提供服务的存活检查接口。
/// </summary>
/// <remarks>
/// <para><b>端点：</b><c>GET /health</c> 返回存活状态。</para>
/// <para><b>线程安全：</b>控制器为瞬时实例，不持有可变状态，可并发处理请求。</para>
/// </remarks>
[ApiController]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>
    /// 返回服务的存活状态。
    /// </summary>
    /// <returns>状态标记为 <c>ok</c> 的响应。</returns>
    [HttpGet]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Get() => Ok(new HealthResponse());
}
