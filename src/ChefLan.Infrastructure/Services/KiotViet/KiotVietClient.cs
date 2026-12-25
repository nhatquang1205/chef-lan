using System.Globalization;
using System.Net.Http.Headers;
using ChefLan.Commons.Results;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.Extensions.Options;

namespace ChefLan.Infrastructure.Services.KiotViet;

/// <summary>
/// KiotViet FnB's internal web API, called the way its web screen does. Unofficial: it may change without notice.
/// Nothing here logs: the requests carry the password or the token, the answers customer data.
/// </summary>
internal sealed class KiotVietClient(HttpClient http, IOptions<KiotVietOptions> options) : IKiotVietClient
{
    private const string DefaultFingerPrintKey = "cheflan-stock-sync";
    private const int PageSize = 100;

    private KiotVietOptions Settings => options.Value;

    public Task<Result<KiotVietReply>> LoginAsync(CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Url(Settings.FnbBaseUrl, "api/users/auth-login?format=json"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["provider"] = "credentials",
                ["UserName"] = Settings.UserName,
                ["Password"] = Settings.Password,
                ["FingerPrintKey"] = string.IsNullOrWhiteSpace(Settings.FingerPrintKey)
                    ? DefaultFingerPrintKey
                    : Settings.FingerPrintKey,
                ["IsManageLogin"] = "true",
                ["IsLoginFromPos"] = "false",
            }),
        };

        request.Headers.TryAddWithoutValidation("retailer", Settings.Retailer);

        return SendAsync(request, cancellationToken);
    }

    public Task<Result<KiotVietReply>> ListInvoicesAsync(
        string token,
        DateOnly from,
        DateOnly to,
        int status,
        int page,
        CancellationToken cancellationToken = default)
    {
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"api/invoices?branch_ids={Settings.BranchId}&status={status}&from_date={Date(from)}&to_date={Date(to)}&page={page}&page_size={PageSize}");

        return SendAsync(Authorized(Url(Settings.GatewayBaseUrl, path), token), cancellationToken);
    }

    public Task<Result<KiotVietReply>> GetInvoiceAsync(
        string token,
        long invoiceId,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            Authorized(
                Url(Settings.FnbBaseUrl, string.Create(CultureInfo.InvariantCulture, $"api/invoices/{invoiceId}?format=json")),
                token),
            cancellationToken);

    private static string Url(string baseUrl, string path) => $"{baseUrl.TrimEnd('/')}/{path}";

    private static string Date(DateOnly date) =>
        Uri.EscapeDataString(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T00:00:00+07:00");

    private HttpRequestMessage Authorized(string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        var branch = Settings.BranchId.ToString(CultureInfo.InvariantCulture);

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TryAddWithoutValidation("retailer", Settings.Retailer);
        request.Headers.TryAddWithoutValidation("branchid", branch);
        request.Headers.TryAddWithoutValidation("x-retailer-code", Settings.Retailer);
        request.Headers.TryAddWithoutValidation("x-branch-id", branch);
        request.Headers.TryAddWithoutValidation("x-app-name", "web-man");
        request.Headers.TryAddWithoutValidation("x-requested-with", "XMLHttpRequest");

        return request;
    }

    private async Task<Result<KiotVietReply>> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            using (request)
            using (var response = await http.SendAsync(request, cancellationToken))
            {
                return new KiotVietReply(
                    (int)response.StatusCode,
                    await response.Content.ReadAsStringAsync(cancellationToken));
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            return Error.Upstream(
                "stock.kiotviet_unreachable",
                $"KiotViet could not be reached ({exception.GetType().Name}).");
        }
    }
}
