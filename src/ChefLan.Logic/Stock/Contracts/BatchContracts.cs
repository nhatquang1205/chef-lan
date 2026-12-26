using ChefLan.Commons.Pagination;
using ChefLan.Domain.Enums;

namespace ChefLan.Logic.Stock.Contracts;

public sealed record BatchRequest(long ProductId, decimal Quantity, string? Note);

/// <summary>An omitted quantity agrees with the baker's.</summary>
public sealed record ApproveBatchRequest(decimal? Quantity);

public sealed record BatchListQuery : PagedRequest
{
    public BatchListQuery() => PageSize = 50;

    public BatchStatus? Status { get; init; }

    public bool Mine { get; init; }
}

public sealed record BatchResponse(
    long Id,
    long ProductId,
    string ProductCode,
    string ProductName,
    string Unit,
    decimal Quantity,
    string? Note,
    BatchStatus Status,
    long? SessionId,
    decimal? ApprovedQuantity,
    DateTime? ApprovedAt,
    string? ApprovedByName,
    long EnteredByUserId,
    string EnteredByName,
    DateTime EnteredAt);
