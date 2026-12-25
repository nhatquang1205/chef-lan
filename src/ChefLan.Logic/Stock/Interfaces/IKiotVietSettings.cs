namespace ChefLan.Logic.Stock.Interfaces;

public interface IKiotVietSettings
{
    /// <summary>True when the sync is switched on and its credentials are set.</summary>
    bool SyncEnabled { get; }
}
