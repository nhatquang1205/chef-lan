using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace ChefLan.Commons.Auth;

public sealed record PermissionRequirement(string Code) : IAuthorizationRequirement;

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.HasStaffPermission(requirement.Code))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Met by holding any one of the codes (an Admin holds them all).</summary>
public sealed record AnyPermissionRequirement(IReadOnlyList<string> Codes) : IAuthorizationRequirement;

public sealed class AnyPermissionAuthorizationHandler : AuthorizationHandler<AnyPermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AnyPermissionRequirement requirement)
    {
        if (requirement.Codes.Any(context.User.HasStaffPermission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public sealed record StockAccessRequirement : IAuthorizationRequirement;

public sealed class StockAccessAuthorizationHandler : AuthorizationHandler<StockAccessRequirement>
{
    private const string Prefix = "stock.";

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        StockAccessRequirement requirement)
    {
        var user = context.User;

        if (user.HasClaim(ChefLanClaimTypes.ActorType, TokenActorType.Staff)
            && (user.HasClaim(ChefLanClaimTypes.Role, ChefLanRoles.Admin)
                || user.HasClaim(c => c.Type == ChefLanClaimTypes.Permission
                    && c.Value.StartsWith(Prefix, StringComparison.Ordinal))))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public static class PermissionClaimsExtensions
{
    /// <summary>
    /// The one rule, shared by the policies and ICurrentUser: staff only; an Admin has everything,
    /// anyone else what their "perm" claims name.
    /// </summary>
    public static bool HasStaffPermission(this ClaimsPrincipal principal, string code) =>
        principal.HasClaim(ChefLanClaimTypes.ActorType, TokenActorType.Staff)
        && (principal.HasClaim(ChefLanClaimTypes.Role, ChefLanRoles.Admin)
            || principal.HasClaim(ChefLanClaimTypes.Permission, code));
}
