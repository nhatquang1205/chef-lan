using ChefLan.Commons.Auth;
using ChefLan.Commons.Web;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

[ApiController]
[Route("api/v1/stock/kiotviet")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Produces("application/json")]
public sealed class KiotVietSalesController(IKiotVietSalesService sales) : ControllerBase
{
    [HttpGet("sales")]
    [Authorize(Policy = Permissions.StockReportsRead)]
    [ProducesResponseType(typeof(KiotVietSalesResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<KiotVietSalesResponse>> Sales(
        [FromQuery] KiotVietSalesQuery query,
        CancellationToken cancellationToken) =>
        Ok(await sales.GetSalesAsync(query, cancellationToken));

    [HttpGet("sessions/{sessionId:long}/sales")]
    [ProducesResponseType(typeof(KiotVietSessionSalesResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<KiotVietSessionSalesResponse>> SessionSales(
        long sessionId,
        CancellationToken cancellationToken) =>
        (await sales.GetSessionSalesAsync(sessionId, cancellationToken)).ToActionResult(this);

    [HttpGet("status")]
    [ProducesResponseType(typeof(KiotVietStatusResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<KiotVietStatusResponse>> Status(CancellationToken cancellationToken) =>
        Ok(await sales.GetStatusAsync(cancellationToken));
}
