using ChefLan.Logic.Stock.Services;

namespace ChefLan.Logic.Tests;

public sealed class KiotVietParserTests
{
    internal static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "KiotViet", name));

    [Fact]
    public void Reads_the_login_token() =>
        Assert.StartsWith("eyJ", KiotVietParser.ParseLoginToken(Fixture("login.json")));

    [Theory]
    [InlineData("""{ "ResponseStatus": { "Message": "Invalid UserName or Password" } }""")]
    [InlineData("""{ "BearerToken": "" }""")]
    [InlineData("<html></html>")]
    [InlineData("[]")]
    public void A_login_answer_without_a_token_is_refused(string body) =>
        Assert.Null(KiotVietParser.ParseLoginToken(body));

    [Fact]
    public void Reads_the_list_ids_statuses_and_pages()
    {
        var page = KiotVietParser.ParseList(Fixture("invoice-list.json"))!;

        Assert.Equal(1, page.TotalPages);
        Assert.Equal([new(900000002, 1), new(900000001, 1)], page.Items);
    }

    [Fact]
    public void Reads_the_detail_in_utc()
    {
        var invoice = KiotVietParser.ParseInvoice(Fixture("invoice-detail.json"))!;

        Assert.Equal(1, invoice.Status);
        Assert.Equal(new DateTime(2026, 12, 24, 17, 6, 20, 977, DateTimeKind.Utc), invoice.PurchasedAtUtc);
        Assert.Equal(DateTimeKind.Utc, invoice.PurchasedAtUtc.Kind);
        Assert.Equal(
            [new("SP000006", "Caprese Croissant", 2), new("B194", "Oat meal Cookies", 1)],
            invoice.Lines);
    }

    [Fact]
    public void A_time_without_an_offset_is_shop_time() =>
        Assert.Equal(
            new DateTime(2026, 12, 25, 1, 0, 0, DateTimeKind.Utc),
            KiotVietParser.ParseInvoice(
                """{ "Status": 1, "PurchaseDate": "2026-12-25T08:00:00", "InvoiceDetails": [] }""")!.PurchasedAtUtc);

    [Theory]
    [InlineData("""{ "data": null }""")]
    [InlineData("""{ "data": { "items": {} } }""")]
    [InlineData("""{ "data": { "items": [ { "id": "x", "status": 1 } ], "total_pages": 1 } }""")]
    [InlineData("""{ "is_success": false }""")]
    [InlineData("")]
    public void An_unexpected_list_is_null(string body) => Assert.Null(KiotVietParser.ParseList(body));

    [Theory]
    [InlineData("""{ "Status": 1 }""")]
    [InlineData("""{ "Status": 1, "PurchaseDate": "nonsense", "InvoiceDetails": [] }""")]
    [InlineData("""{ "Status": 1, "PurchaseDate": null, "InvoiceDetails": [] }""")]
    [InlineData("""{ "Status": 1, "PurchaseDate": "2026-12-25T08:00:00", "InvoiceDetails": [ { "ProductCode": "A", "Quantity": "2" } ] }""")]
    public void An_unexpected_detail_is_null(string body) => Assert.Null(KiotVietParser.ParseInvoice(body));
}
