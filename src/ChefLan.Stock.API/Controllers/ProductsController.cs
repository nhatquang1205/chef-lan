using ChefLan.Commons.Auth;
using ChefLan.Commons.Web;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

[ApiController]
[Route("api/v1/stock/products")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Produces("application/json")]
public sealed class ProductsController(IProductService products) : ControllerBase
{
    private const string GetRouteName = "GetProduct";

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ProductResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> List(
        [FromQuery] string? q,
        [FromQuery] long? categoryId,
        [FromQuery] bool? trackStock,
        CancellationToken cancellationToken) =>
        Ok(await products.ListAsync(q, categoryId, trackStock, cancellationToken));

    [HttpGet("units")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<string>>> Units(CancellationToken cancellationToken) =>
        Ok(await products.ListUnitsAsync(cancellationToken));

    [HttpGet("{id:long}", Name = GetRouteName)]
    public async Task<ActionResult<ProductResponse>> Get(long id, CancellationToken cancellationToken) =>
        (await products.GetAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<ProductResponse>> Create(
        ProductRequest request,
        CancellationToken cancellationToken)
    {
        var result = await products.CreateAsync(request, cancellationToken);

        return result.ToCreatedResult(this, GetRouteName, new { id = result.IsSuccess ? result.Value.Id : 0 });
    }

    [HttpPut("{id:long}")]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    public async Task<ActionResult<ProductResponse>> Update(
        long id,
        ProductRequest request,
        CancellationToken cancellationToken) =>
        (await products.UpdateAsync(id, request, cancellationToken)).ToActionResult(this);

    [HttpDelete("{id:long}")]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(long id, CancellationToken cancellationToken) =>
        (await products.DeleteAsync(id, cancellationToken)).ToActionResult(this);
}
