namespace ChefLan.Logic.Stock.Contracts;

/// <summary>Times are "HH:mm", local shop time.</summary>
public sealed record ShiftRequest(string Name, string StartTime, string EndTime);

public sealed record ShiftResponse(long Id, string Name, string StartTime, string EndTime);
