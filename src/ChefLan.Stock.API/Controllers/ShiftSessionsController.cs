using ChefLan.Commons.Auth;
using ChefLan.Commons.Pagination;
using ChefLan.Commons.Web;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

[ApiController]
[Route("api/v1/stock/sessions")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Produces("application/json")]
public sealed class ShiftSessionsController(IShiftSessionService sessions, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("current")]
    [ProducesResponseType(typeof(CurrentSessionResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentSessionResponse>> Current(CancellationToken cancellationToken) =>
        Ok(await sessions.GetCurrentAsync(cancellationToken));

    [HttpGet]
    [Authorize(Policy = Permissions.StockReportsRead)]
    [ProducesResponseType(typeof(PagedResult<SessionSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<SessionSummaryResponse>>> List(
        [FromQuery] SessionListQuery query,
        CancellationToken cancellationToken) =>
        Ok(await sessions.ListAsync(query, cancellationToken));

    [HttpGet("{id:long}")]
    [Authorize(Policy = Permissions.StockReportsRead)]
    public async Task<ActionResult<SessionResponse>> Get(long id, CancellationToken cancellationToken) =>
        (await sessions.GetAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Authorize(Policy = Permissions.StockShiftOperate)]
    [ProducesResponseType(typeof(SessionResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<SessionResponse>> TakeOver(
        TakeOverRequest request,
        CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetActor(out var actor))
        {
            return Unauthorized();
        }

        var result = await sessions.TakeOverAsync(request, actor, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.ToActionResult(this);
    }

    [HttpPut("{id:long}/close")]
    [Authorize(Policy = Permissions.StockShiftOperate)]
    public async Task<ActionResult<SessionResponse>> Close(
        long id,
        CloseSessionRequest request,
        CancellationToken cancellationToken) =>
        currentUser.TryGetActor(out var actor)
            ? (await sessions.CloseAsync(id, request, actor, cancellationToken)).ToActionResult(this)
            : Unauthorized();
}
