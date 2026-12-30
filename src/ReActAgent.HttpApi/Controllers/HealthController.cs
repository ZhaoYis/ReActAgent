using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ReActAgent.HttpApi.Contracts;

namespace ReActAgent.HttpApi.Controllers;

/// <summary>
/// 提供服务的存活检查接口。
/// </summary>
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
    public ActionResult<HealthResponse> Get()
    {
        return Ok(new HealthResponse());
    }
}
