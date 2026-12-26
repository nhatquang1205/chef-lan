namespace ChefLan.Logic.Stock.Contracts;

public enum DifferenceType
{
    Count = 1,
    Batch = 2,
    Handover = 3,
}

public enum CurrentStockBasis
{
    None = 0,
    Open = 1,
    Closed = 2,
}

public record DateRangeQuery
{
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}

public sealed record DifferencesQuery : DateRangeQuery
{
    public DifferenceType? Type { get; init; }
}

public sealed record SummaryReportResponse(
    DateOnly From,
    DateOnly To,
    int SessionCount,
    IReadOnlyList<SummaryItemResponse> Items);

public sealed record SummaryItemResponse(
    long ProductId,
    string ProductCode,
    string ProductName,
    string Unit,
    decimal Produced,
    decimal Sold,
    decimal Waste,
    decimal Variance);

public sealed record DifferenceResponse(
    DifferenceType Type,
    DateOnly BusinessDate,
    long SessionId,
    string ShiftName,
    long ProductId,
    string ProductCode,
    string ProductName,
    string Unit,
    decimal Entered,
    decimal Actual,
    decimal Difference,
    string EnteredByName,
    string? ApprovedByName,
    string? Note);

public sealed record CurrentStockResponse(
    CurrentStockBasis Basis,
    long? SessionId,
    DateOnly? BusinessDate,
    string? ShiftName,
    IReadOnlyList<CurrentStockItemResponse> Items);

public sealed record CurrentStockItemResponse(
    long ProductId,
    string ProductCode,
    string ProductName,
    string Unit,
    decimal Quantity);
