using ChefLan.Commons.Auth;
using ChefLan.Commons.Pagination;
using ChefLan.Commons.Web;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

[ApiController]
[Route("api/v1/stock/batches")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Produces("application/json")]
public sealed class BatchesController(IBatchService batches, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<BatchResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<BatchResponse>>> List(
        [FromQuery] BatchListQuery query,
        CancellationToken cancellationToken) =>
        currentUser.TryGetActor(out var actor)
            ? Ok(await batches.ListAsync(query, actor.UserId, cancellationToken))
            : Unauthorized();

    [HttpPost]
    [Authorize(Policy = Permissions.StockProductionWrite)]
    [ProducesResponseType(typeof(BatchResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<BatchResponse>> Create(BatchRequest request, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetActor(out var actor))
        {
            return Unauthorized();
        }

        var result = await batches.CreateAsync(request, actor, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.ToActionResult(this);
    }

    [HttpPut("{id:long}")]
    [Authorize(Policy = Permissions.StockProductionWrite)]
    public async Task<ActionResult<BatchResponse>> Update(
        long id,
        BatchRequest request,
        CancellationToken cancellationToken) =>
        currentUser.TryGetActor(out var actor)
            ? (await batches.UpdateAsync(id, request, actor, cancellationToken)).ToActionResult(this)
            : Unauthorized();

    [HttpDelete("{id:long}")]
    [Authorize(Policy = Permissions.StockProductionWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(long id, CancellationToken cancellationToken) =>
        currentUser.TryGetActor(out var actor)
            ? (await batches.DeleteAsync(id, actor, cancellationToken)).ToActionResult(this)
            : Unauthorized();

    [HttpPost("{id:long}/approve")]
    [Authorize(Policy = Permissions.StockShiftOperate)]
    public async Task<ActionResult<BatchResponse>> Approve(
        long id,
        ApproveBatchRequest request,
        CancellationToken cancellationToken) =>
        currentUser.TryGetActor(out var actor)
            ? (await batches.ApproveAsync(id, request, actor, cancellationToken)).ToActionResult(this)
            : Unauthorized();
}
