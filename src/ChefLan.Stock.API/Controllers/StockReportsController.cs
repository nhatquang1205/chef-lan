using ChefLan.Commons.Auth;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

[ApiController]
[Route("api/v1/stock/reports")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Authorize(Policy = Permissions.StockReportsRead)]
[Produces("application/json")]
public sealed class StockReportsController(IStockReportService reports) : ControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType(typeof(SummaryReportResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SummaryReportResponse>> Summary(
        [FromQuery] DateRangeQuery query,
        CancellationToken cancellationToken) =>
        Ok(await reports.GetSummaryAsync(query, cancellationToken));

    [HttpGet("differences")]
    [ProducesResponseType(typeof(IReadOnlyList<DifferenceResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DifferenceResponse>>> Differences(
        [FromQuery] DifferencesQuery query,
        CancellationToken cancellationToken) =>
        Ok(await reports.GetDifferencesAsync(query, cancellationToken));

    [HttpGet("current-stock")]
    [ProducesResponseType(typeof(CurrentStockResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentStockResponse>> CurrentStock(CancellationToken cancellationToken) =>
        Ok(await reports.GetCurrentStockAsync(cancellationToken));
}
