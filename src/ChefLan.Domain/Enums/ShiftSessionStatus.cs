namespace ChefLan.Domain.Enums;

/// <summary>Persisted as integers — never renumber them.</summary>
public enum ShiftSessionStatus
{
    Open = 1,

    /// <summary>Closed by the outgoing seller, still correctable until the next take-over.</summary>
    Closed = 2,

    Locked = 3,
}
