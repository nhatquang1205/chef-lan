using ChefLan.Domain.Common;

namespace ChefLan.Domain.Stock.Entities;

/// <summary>A shift of the day, in local shop time. Every day has the same shifts.</summary>
public sealed class Shift : AuditableSoftDeletableEntity
{
    public string Name { get; set; } = string.Empty;

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }
}
