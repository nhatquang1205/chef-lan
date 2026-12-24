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
