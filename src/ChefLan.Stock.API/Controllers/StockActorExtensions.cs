using ChefLan.Commons.Auth;
using ChefLan.Logic.Stock.Services;

namespace ChefLan.Stock.API.Controllers;

internal static class StockActorExtensions
{
    public static bool TryGetActor(this ICurrentUser user, out StockActor actor)
    {
        if (!user.TryGetStaffId(out var id))
        {
            actor = null!;
            return false;
        }

        var name = !string.IsNullOrWhiteSpace(user.Name) ? user.Name
            : !string.IsNullOrWhiteSpace(user.Email) ? user.Email
            : $"#{id}";

        actor = new StockActor(id, name, user.Role == ChefLanRoles.Admin);
        return true;
    }
}
