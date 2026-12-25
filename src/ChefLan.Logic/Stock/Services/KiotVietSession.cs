namespace ChefLan.Logic.Stock.Services;

/// <summary>The KiotViet token, kept in memory only: a restart signs in again. One per process.</summary>
internal sealed class KiotVietSession
{
    public string? Token { get; set; }
}
