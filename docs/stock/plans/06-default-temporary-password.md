# Plan 6: default temporary password for new and reset staff accounts

Why: the admin's staff screens (admin plan 25) should not make whoever manages staff invent a password for every new
account or reset. The user chose one default temporary password, set in the courses API's environment. Every account
created or reset with it must change it at first sign-in (`MustChangePassword`, existing behaviour). See
[../spec.md](../spec.md) and [plan 1](01-staff-permissions.md).

## Decisions (confirmed)

| | |
|---|---|
| Where | Courses API setting `Staff:DefaultTemporaryPassword` (VPS `.env`: `Staff__DefaultTemporaryPassword`). Never sent to the browser, never in a response, never logged |
| Contract | `temporaryPassword` becomes **optional** in `POST /api/v1/admins/staff` and `POST /api/v1/admins/staff/{id}/reset-password`. Omitted or empty: the default is used. Sent: used as today (min 8) |
| Admin | The admin app sends no password (plan 25). Only the API decides |

## Build

1. **Port** `ChefLan.Logic/Identity/Interfaces/IStaffPasswordSettings.cs`: `string? DefaultTemporaryPassword { get; }`.
   Same pattern as `IPaymentSettings` (Logic port, options class in Infrastructure).
2. **Options** `ChefLan.Infrastructure/Services/Identity/StaffOptions.cs` (section `Staff`), implementing the port, bound
   and registered in `AddChefLanInfrastructure`. Startup validation: when set, it must be 8-128 characters, or startup
   fails with a clear message (like the JWT key check). When not set, startup succeeds.
3. **Contracts**: `CreateStaffRequest.TemporaryPassword` and `ResetStaffPasswordRequest.TemporaryPassword` become
   `string?`. Validators: the length rule (8-128) applies only when a value is sent (`When(x => !string.IsNullOrEmpty(...))`).
4. **`StaffAdminService`**: create and reset use `request.TemporaryPassword` when non-empty, else the default. No value
   and no default: `Result.Failure(IdentityErrors.DefaultPasswordNotSet)`, a new error
   `identity.default_password_not_set` (400). Check it before anything is written. Everything else unchanged
   (`MustChangePassword = true`, reset revokes refresh tokens, the admin-only and self rules).
5. **Config files**: `appsettings.json` gets `"Staff": { "DefaultTemporaryPassword": "" }`; `appsettings.Local.example.json`
   the same key. Local value goes in user-secrets: add the line to CLAUDE.md "Local secrets"
   (`dotnet user-secrets set "Staff:DefaultTemporaryPassword" "$(openssl rand -base64 12)" --project src/ChefLan.Courses.API`).
   Do not commit a value anywhere.
6. **Deploy**: `deploy/README.md`, the `.env` block (next to `Jwt__Customer__SigningKey`): add
   `Staff__DefaultTemporaryPassword=<openssl rand -base64 12>` with one line saying what it is, plus a short note in the
   stock first-deploy section that it must be in `.env` before staff are created in the admin. `docker-compose.prod.yml` needs nothing: the API
   already reads the whole `.env`.
7. **Tests** (`tests/ChefLan.Logic.Tests`, next to `StaffAdminServiceTests`): create and reset without a password use the
   default (hash verifies against it); with a password use that one; neither gives `identity.default_password_not_set`
   and writes nothing; the validator accepts null/empty and rejects 1-7 characters.
8. **Docs**: CLAUDE.md "Staff permissions" paragraph: one sentence on the default temporary password; plan 1's contract
   line for `POST /staff` and reset gets "optional"; tick plan 6 in `../spec.md`.

## API contract (for admin plan 25)

- `POST /api/v1/admins/staff` `{ email, displayName, jobTitle?, role, groupIds[], temporaryPassword? }`.
- `POST /api/v1/admins/staff/{id}/reset-password` `{ temporaryPassword? }` (an empty body `{}` is fine).
- `400 identity.default_password_not_set` when no password was sent and the server has no default.
- Everything else as in plan 1.

## Done when

- `dotnet build ChefLan.slnx -c Release -warnaserror`, `dotnet test tests/ChefLan.Logic.Tests`.
- Curl against the local API (`Smtp__Host=` empty), Admin token, `@example.com` addresses:
  - with the user-secret set: create a staff account with no `temporaryPassword`, sign in with the default (forced
    password change), reset with `{}` works the same;
  - with `Staff__DefaultTemporaryPassword=` empty for that run: create without a password is 400
    `identity.default_password_not_set`; with a password it works;
  - with `Staff__DefaultTemporaryPassword=short`: the API refuses to start, naming the setting.
- Implementation notes added here.

## Implementation notes
