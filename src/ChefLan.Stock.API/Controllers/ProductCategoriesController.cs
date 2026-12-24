using ChefLan.Commons.Auth;
using ChefLan.Commons.Web;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

[ApiController]
[Route("api/v1/stock/product-categories")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Produces("application/json")]
public sealed class ProductCategoriesController(IProductCategoryService categories) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ProductCategoryResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductCategoryResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await categories.ListAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    [ProducesResponseType(typeof(ProductCategoryResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<ProductCategoryResponse>> Create(
        ProductCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var result = await categories.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.ToActionResult(this);
    }

    [HttpPut("{id:long}")]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    public async Task<ActionResult<ProductCategoryResponse>> Update(
        long id,
        ProductCategoryRequest request,
        CancellationToken cancellationToken) =>
        (await categories.UpdateAsync(id, request, cancellationToken)).ToActionResult(this);

    [HttpDelete("{id:long}")]
    [Authorize(Policy = Permissions.StockCatalogManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(long id, CancellationToken cancellationToken) =>
        (await categories.DeleteAsync(id, cancellationToken)).ToActionResult(this);
}
