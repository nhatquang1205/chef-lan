using ChefLan.Logic.Stock.Interfaces;

namespace ChefLan.Infrastructure.Services.KiotViet;

/// <summary>The KiotViet sales sync (env KiotViet__*). Off until Enabled and the four credentials are set.</summary>
public sealed class KiotVietOptions : IKiotVietSettings
{
    public const string SectionName = "KiotViet";

    public const int MinimumPollSeconds = 60;

    public bool Enabled { get; set; }

    public string Retailer { get; set; } = string.Empty;

    public long BranchId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    /// <summary>KiotViet wants a stable device id at sign-in; any string does.</summary>
    public string FingerPrintKey { get; set; } = string.Empty;

    public int PollSeconds { get; set; } = 300;

    /// <summary>Overridden only to test against a local stub.</summary>
    public string FnbBaseUrl { get; set; } = "https://fnb.kiotviet.vn";

    public string GatewayBaseUrl { get; set; } = "https://gateway.kiotviet.vn";

    public bool SyncEnabled =>
        Enabled
        && !string.IsNullOrWhiteSpace(Retailer)
        && BranchId > 0
        && !string.IsNullOrWhiteSpace(UserName)
        && !string.IsNullOrWhiteSpace(Password);
}
