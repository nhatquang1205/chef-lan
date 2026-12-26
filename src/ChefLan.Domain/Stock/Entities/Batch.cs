using ChefLan.Domain.Common;
using ChefLan.Domain.Enums;

namespace ChefLan.Domain.Stock.Entities;

/// <summary>What a baker says was baked. It counts in the session that is open when a seller approves it.</summary>
public sealed class Batch : AuditableEntity, IHasRowVersion
{
    public long ProductId { get; set; }

    public string ProductCode { get; set; } = string.Empty;

    public string ProductName { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    /// <summary>The baker's number.</summary>
    public decimal Quantity { get; set; }

    public string? Note { get; set; }

    public BatchStatus Status { get; set; }

    public long? SessionId { get; set; }

    public ShiftSession? Session { get; set; }

    /// <summary>The approver's number, which is the one that counts.</summary>
    public decimal? ApprovedQuantity { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public long? ApprovedByUserId { get; set; }

    public string? ApprovedByName { get; set; }

    public long EnteredByUserId { get; set; }

    public string EnteredByName { get; set; } = string.Empty;

    public uint RowVersion { get; set; }
}
