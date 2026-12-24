using ChefLan.Commons.Auth;
using ChefLan.Commons.Web;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

[ApiController]
[Route("api/v1/stock/shifts")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Produces("application/json")]
public sealed class ShiftsController(IShiftService shifts) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ShiftResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ShiftResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await shifts.ListAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    [ProducesResponseType(typeof(ShiftResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<ShiftResponse>> Create(ShiftRequest request, CancellationToken cancellationToken)
    {
        var result = await shifts.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.ToActionResult(this);
    }

    [HttpPut("{id:long}")]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    public async Task<ActionResult<ShiftResponse>> Update(
        long id,
        ShiftRequest request,
        CancellationToken cancellationToken) =>
        (await shifts.UpdateAsync(id, request, cancellationToken)).ToActionResult(this);

    [HttpDelete("{id:long}")]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(long id, CancellationToken cancellationToken) =>
        (await shifts.DeleteAsync(id, cancellationToken)).ToActionResult(this);
}
