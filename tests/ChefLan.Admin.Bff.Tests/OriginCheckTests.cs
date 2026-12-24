using ChefLan.Admin.Bff.Security;

namespace ChefLan.Admin.Bff.Tests;

public sealed class OriginCheckTests
{
    private readonly OriginCheck _check = new(["https://admin.example.com/"]);

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    public void Reads_need_no_origin(string method) => Assert.True(_check.IsAllowed(method, []));

    [Theory]
    [InlineData("POST", "https://admin.example.com", true)]
    [InlineData("DELETE", "HTTPS://Admin.Example.com", true)]
    [InlineData("POST", "http://admin.example.com", false)]
    [InlineData("PUT", "https://admin.example.com.evil.test", false)]
    [InlineData("POST", "null", false)]
    [InlineData("OPTIONS", "https://evil.test", false)]
    public void Writes_need_an_allowed_origin(string method, string origin, bool allowed) =>
        Assert.Equal(allowed, _check.IsAllowed(method, [origin]));

    [Fact]
    public void A_missing_or_doubled_origin_is_refused()
    {
        Assert.False(_check.IsAllowed("POST", []));
        Assert.False(_check.IsAllowed("POST", ["https://admin.example.com", "https://admin.example.com"]));
    }
}
