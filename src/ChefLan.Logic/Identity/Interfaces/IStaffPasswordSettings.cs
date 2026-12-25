namespace ChefLan.Logic.Identity.Interfaces;

public interface IStaffPasswordSettings
{
    /// <summary>Used when a staff account is created or reset without a password. Null or empty: not configured.</summary>
    string? DefaultTemporaryPassword { get; }
}
