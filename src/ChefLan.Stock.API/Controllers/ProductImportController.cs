using ChefLan.Commons.Auth;
using ChefLan.Commons.Results;
using ChefLan.Commons.Web;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Stock.API.Controllers;

/// <summary>
/// Import from a KiotViet product export: multipart/form-data with the .xlsx as <c>file</c> (at most 5 MB). Apply also
/// takes <c>trackedGroups</c>, repeated. The actions have no parameters on purpose: MVC would otherwise read the form
/// itself and answer an oversized body with its own error.
/// </summary>
[ApiController]
[Route("api/v1/stock/products/import")]
[Authorize(Policy = ChefLanPolicies.StockAccess)]
[Authorize(Policy = Permissions.StockCatalogManage)]
[Produces("application/json")]
public sealed class ProductImportController(IProductImportService imports) : ControllerBase
{
    // Above the file limit, so that a file slightly over it is still read and refused with our own error.
    private const int MaxRequestBytes = 7 * 1024 * 1024;

    [HttpPost("preview")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType(typeof(ProductImportPreview), StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductImportPreview>> Preview()
    {
        var upload = await ReadUploadAsync(HttpContext.RequestAborted);

        return upload.IsSuccess
            ? (await imports.PreviewAsync(upload.Value.File, HttpContext.RequestAborted)).ToActionResult(this)
            : Result.Failure(upload.Error).ToActionResult(this);
    }

    [HttpPost]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType(typeof(ProductImportResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductImportResult>> Apply()
    {
        var upload = await ReadUploadAsync(HttpContext.RequestAborted);

        return upload.IsSuccess
            ? (await imports.ApplyAsync(upload.Value.File, upload.Value.TrackedGroups, HttpContext.RequestAborted))
                .ToActionResult(this)
            : Result.Failure(upload.Error).ToActionResult(this);
    }

    private sealed record Upload(byte[] File, IReadOnlyCollection<string> TrackedGroups);

    private async Task<Result<Upload>> ReadUploadAsync(CancellationToken cancellationToken)
    {
        if (!Request.HasFormContentType)
        {
            return StockErrors.ImportNoFile;
        }

        IFormCollection form;

        try
        {
            form = await Request.ReadFormAsync(cancellationToken);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return StockErrors.ImportTooLarge;
        }
        catch (InvalidDataException)
        {
            return StockErrors.ImportNoFile;
        }

        if (form.Files["file"] is not { } file)
        {
            return StockErrors.ImportNoFile;
        }

        if (file.Length > ProductImportLimits.MaxFileBytes)
        {
            return StockErrors.ImportTooLarge;
        }

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, cancellationToken);

        return new Upload(buffer.ToArray(), form["trackedGroups"].OfType<string>().ToList());
    }
}
