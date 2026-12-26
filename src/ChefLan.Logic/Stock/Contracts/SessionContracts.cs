using ChefLan.Commons.Pagination;
using ChefLan.Domain.Enums;

namespace ChefLan.Logic.Stock.Contracts;

/// <summary>A counted quantity of a product.</summary>
public sealed record CountRequest(long ProductId, decimal Quantity);

public sealed record TakeOverRequest(long ShiftId, IReadOnlyList<CountRequest>? Counts);

public sealed record CloseLineRequest(long ProductId, decimal Sold, decimal? Counted);

public sealed record WasteRequest(long ProductId, decimal Quantity, WasteReason Reason, string? Note);

public sealed record CloseSessionRequest(IReadOnlyList<CloseLineRequest>? Lines, IReadOnlyList<WasteRequest>? Waste);

public sealed record SessionListQuery : PagedRequest
{
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}

public sealed record SessionLineResponse(
    long ProductId,
    string ProductCode,
    string ProductName,
    string Unit,
    decimal Opening,
    decimal Produced,
    decimal Sold,
    decimal Waste,
    decimal Expected,
    decimal? Counted,
    decimal? HandoverCounted,
    decimal? FinalCounted,
    decimal? Variance);

public sealed record WasteEntryResponse(
    long Id,
    long ProductId,
    string ProductCode,
    string ProductName,
    string Unit,
    decimal Quantity,
    WasteReason Reason,
    string? Note);

public sealed record SessionResponse(
    long Id,
    DateOnly BusinessDate,
    long ShiftId,
    string ShiftName,
    string ShiftStartTime,
    string ShiftEndTime,
    ShiftSessionStatus Status,
    long? PreviousSessionId,
    DateTime OpenedAt,
    string OpenedByName,
    DateTime? ClosedAt,
    string? ClosedByName,
    DateTime? LockedAt,
    string? LockedByName,
    IReadOnlyList<SessionLineResponse> Lines,
    IReadOnlyList<BatchResponse> Batches,
    IReadOnlyList<WasteEntryResponse> Waste);

public sealed record CurrentSessionResponse(SessionResponse? Session);

public sealed record SessionSummaryResponse(
    long Id,
    DateOnly BusinessDate,
    string ShiftName,
    ShiftSessionStatus Status,
    string OpenedByName,
    string? ClosedByName,
    string? LockedByName,
    int VarianceLineCount);
