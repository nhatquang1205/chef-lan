using ChefLan.Commons.Results;

namespace ChefLan.Logic.Identity.Errors;

public static class IdentityErrors
{
    public static Error UserNotFound(long id) =>
        Error.NotFound("identity.user_not_found", $"Staff user {id} was not found.");

    public static readonly Error InvalidCredentials =
        Error.Unauthorized("identity.invalid_credentials", "Email or password is incorrect.");

    public static readonly Error InvalidRefreshToken =
        Error.Unauthorized("identity.invalid_refresh_token", "The refresh token is invalid or expired.");

    // 400, not 401: a 401 would make the client think its session expired.
    public static readonly Error CurrentPasswordIncorrect =
        Error.Validation("identity.current_password_incorrect", "The current password is incorrect.");

    public static readonly Error AccountLocked =
        Error.Forbidden("identity.account_locked", "This account is temporarily locked. Try again later.");

    public static readonly Error AccountInactive =
        Error.Forbidden("identity.account_inactive", "This staff account is no longer active.");

    public static Error EmailTaken(string email) =>
        Error.Conflict("identity.email_taken", $"A staff account already uses {email}.");

    public static Error GroupNotFound(long id) =>
        Error.NotFound("identity.group_not_found", $"Staff group {id} was not found.");

    public static Error GroupNameTaken(string name) =>
        Error.Conflict("identity.group_name_taken", $"A staff group is already named {name}.");

    public static Error UnknownPermission(string code) =>
        Error.Validation("identity.unknown_permission", $"Unknown permission code '{code}'.");

    public static readonly Error UnknownGroup =
        Error.Validation("identity.unknown_group", "One or more staff groups do not exist.");

    public static readonly Error DefaultPasswordNotSet = Error.Validation(
        "identity.default_password_not_set",
        "No temporary password was sent and the server has no default one.");

    public static readonly Error AdminOnly =
        Error.Forbidden("identity.admin_only", "Only an Admin can create, edit or deactivate an Admin.");

    public static readonly Error CannotChangeSelf =
        Error.Conflict("identity.cannot_change_self", "You cannot deactivate yourself or change your own role.");
}
