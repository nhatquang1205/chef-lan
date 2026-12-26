using System.Security.Claims;
using ChefLan.Commons.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ChefLan.Logic.Tests;

public sealed class PermissionPolicyTests
{
    private static ClaimsPrincipal Principal(string actor, string? role, params string[] permissions)
    {
        var claims = new List<Claim> { new(ChefLanClaimTypes.ActorType, actor), new(ChefLanClaimTypes.Subject, "7") };

        if (role is not null)
        {
            claims.Add(new Claim(ChefLanClaimTypes.Role, role));
        }

        claims.AddRange(permissions.Select(p => new Claim(ChefLanClaimTypes.Permission, p)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ChefLanClaimTypes.Name, ChefLanClaimTypes.Role));
    }

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddChefLanAuthorization();

        return services.BuildServiceProvider();
    }

    private static async Task<bool> Allowed(ClaimsPrincipal principal, string policy)
    {
        await using var provider = Services();
        var authorization = provider.GetRequiredService<IAuthorizationService>();

        return (await authorization.AuthorizeAsync(principal, null, policy)).Succeeded;
    }

    [Fact]
    public async Task Admin_passes_every_permission_without_perm_claims()
    {
        foreach (var permission in Permissions.All)
        {
            Assert.True(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Admin), permission.Code));
        }
    }

    [Fact]
    public async Task Staff_passes_only_what_the_perm_claims_name()
    {
        var staff = Principal(TokenActorType.Staff, ChefLanRoles.Staff, Permissions.OrdersManage);

        Assert.True(await Allowed(staff, Permissions.OrdersManage));
        Assert.False(await Allowed(staff, Permissions.CoursesManage));
        Assert.False(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Staff), Permissions.OrdersManage));
    }

    [Fact]
    public async Task Customer_token_fails_even_with_admin_role_and_perm_claims()
    {
        var customer = Principal(TokenActorType.Customer, ChefLanRoles.Admin, Permissions.OrdersManage);

        Assert.False(await Allowed(customer, Permissions.OrdersManage));
    }

    [Fact]
    public async Task Every_permission_policy_is_pinned_to_the_internal_scheme()
    {
        await using var provider = Services();
        var options = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        foreach (var permission in Permissions.All)
        {
            var policy = options.GetPolicy(permission.Code)!;

            Assert.Equal([ChefLanAuthSchemes.Internal], policy.AuthenticationSchemes);
        }
    }

    [Theory]
    [InlineData(Permissions.StockCatalogManage)]
    [InlineData(Permissions.StockProductionWrite)]
    [InlineData(Permissions.StockShiftOperate)]
    [InlineData(Permissions.StockReportsRead)]
    public async Task Any_stock_permission_grants_stock_access(string code) =>
        Assert.True(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Staff, code), ChefLanPolicies.StockAccess));

    [Fact]
    public async Task Stock_access_needs_a_stock_permission_or_the_admin_role()
    {
        Assert.True(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Admin), ChefLanPolicies.StockAccess));
        Assert.False(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Staff), ChefLanPolicies.StockAccess));
        Assert.False(await Allowed(
            Principal(TokenActorType.Staff, ChefLanRoles.Staff, Permissions.CoursesManage), ChefLanPolicies.StockAccess));
        Assert.False(await Allowed(
            Principal(TokenActorType.Customer, ChefLanRoles.Admin, Permissions.StockCatalogManage),
            ChefLanPolicies.StockAccess));
    }

    [Fact]
    public async Task Stock_access_is_pinned_to_the_internal_scheme()
    {
        await using var provider = Services();
        var policy = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value
            .GetPolicy(ChefLanPolicies.StockAccess)!;

        Assert.Equal([ChefLanAuthSchemes.Internal], policy.AuthenticationSchemes);
    }

    [Fact]
    public async Task Admin_only_refuses_staff_with_stock_permissions()
    {
        Assert.True(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Admin), ChefLanPolicies.AdminOnly));
        Assert.False(await Allowed(
            Principal(TokenActorType.Staff, ChefLanRoles.Staff, Permissions.StockCatalogManage),
            ChefLanPolicies.AdminOnly));
        Assert.False(await Allowed(Principal(TokenActorType.Customer, ChefLanRoles.Admin), ChefLanPolicies.AdminOnly));
    }

    [Theory]
    [InlineData(Permissions.CoursesManage)]
    [InlineData(Permissions.StockCatalogManage)]
    public async Task Either_permission_grants_image_upload(string code) =>
        Assert.True(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Staff, code), ChefLanPolicies.ImageUpload));

    [Fact]
    public async Task Image_upload_needs_one_of_its_permissions_or_the_admin_role()
    {
        Assert.True(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Admin), ChefLanPolicies.ImageUpload));
        Assert.False(await Allowed(
            Principal(TokenActorType.Staff, ChefLanRoles.Staff, Permissions.StockShiftOperate),
            ChefLanPolicies.ImageUpload));
        Assert.False(await Allowed(Principal(TokenActorType.Staff, ChefLanRoles.Staff), ChefLanPolicies.ImageUpload));
        Assert.False(await Allowed(
            Principal(TokenActorType.Customer, ChefLanRoles.Admin, Permissions.CoursesManage),
            ChefLanPolicies.ImageUpload));
    }

    [Fact]
    public async Task Image_upload_is_pinned_to_the_internal_scheme()
    {
        await using var provider = Services();
        var policy = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value
            .GetPolicy(ChefLanPolicies.ImageUpload)!;

        Assert.Equal([ChefLanAuthSchemes.Internal], policy.AuthenticationSchemes);
    }

    [Fact]
    public void Current_user_permissions()
    {
        var staff = new CurrentUser(Principal(TokenActorType.Staff, ChefLanRoles.Staff, Permissions.CoursesViewAll));

        Assert.True(staff.HasPermission(Permissions.CoursesViewAll));
        Assert.False(staff.HasPermission(Permissions.CoursesManage));
        Assert.True(new CurrentUser(Principal(TokenActorType.Staff, ChefLanRoles.Admin)).HasPermission(Permissions.StaffManage));
        Assert.False(new CurrentUser(Principal(TokenActorType.Customer, ChefLanRoles.Admin, Permissions.CoursesViewAll))
            .HasPermission(Permissions.CoursesViewAll));
        Assert.False(new CurrentUser(null).HasPermission(Permissions.CoursesViewAll));
    }
}
