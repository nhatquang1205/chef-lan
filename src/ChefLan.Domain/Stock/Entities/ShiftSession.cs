using ChefLan.Domain.Common;
using ChefLan.Domain.Enums;

namespace ChefLan.Domain.Stock.Entities;

/// <summary>
/// One shift on one business date. Staff are identity.users ids with a name snapshot; the shift's name and hours are
/// snapshotted too, since shifts are renamed and soft-deleted later.
/// </summary>
public sealed class ShiftSession : AuditableEntity, IHasRowVersion
{
    public DateOnly BusinessDate { get; set; }

    public long ShiftId { get; set; }

    public string ShiftName { get; set; } = string.Empty;

    public TimeOnly ShiftStartTime { get; set; }

    public TimeOnly ShiftEndTime { get; set; }

    public ShiftSessionStatus Status { get; set; }

    public SalesSource SalesSource { get; set; }

    /// <summary>Null only for the very first session.</summary>
    public long? PreviousSessionId { get; set; }

    /// <summary>
    /// Bumped by every batch approval, so approving writes this row and its row version turns a race with a close or
    /// a take-over into a conflict.
    /// </summary>
    public int ApprovedBatchCount { get; set; }

    public DateTime OpenedAt { get; set; }

    public long OpenedByUserId { get; set; }

    public string OpenedByName { get; set; } = string.Empty;

    public DateTime? ClosedAt { get; set; }

    public long? ClosedByUserId { get; set; }

    public string? ClosedByName { get; set; }

    /// <summary>Set by the take-over that follows.</summary>
    public DateTime? LockedAt { get; set; }

    public long? LockedByUserId { get; set; }

    public string? LockedByName { get; set; }

    public List<ShiftSessionLine> Lines { get; } = [];

    public List<WasteEntry> Waste { get; } = [];

    public uint RowVersion { get; set; }
}
