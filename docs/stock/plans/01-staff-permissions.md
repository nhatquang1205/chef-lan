# Plan 1: staff permissions (groups in the DB), staff management, permission-based admin endpoints

Why: bakers and sellers will be staff accounts. Today every staff account can use every `/api/v1/admins/**` endpoint and
sees every course on the website, and there is no way to create a staff account except the seeder. See
[../spec.md](../spec.md) for the module and the decisions.

## Decisions (confirmed)

| | |
|---|---|
| Model | Permission codes defined in code, written to `identity.permissions` by migration (`HasData`). Groups (`identity.staff_groups`) hold permissions; a user is in zero or more groups. `users.role` stays: `Admin` has every permission, `Staff` has the union of its groups' permissions |
| Enforcement | Each endpoint names its permission in code (`[Authorize(Policy = Permissions.CoursesManage)]`). No endpoint-to-permission mapping in the DB |
| Token | The staff access token carries one `perm` claim per permission (none for Admin; the role is enough). A change to someone's groups takes effect at their next token refresh (access token: 15 min). Deactivating a user revokes their refresh tokens at once (existing behaviour, keep it) |
| Existing staff | The migration creates the group "Quản lý khoá học" with `courses.manage`, `courses.view_all`, `customers.manage`, `orders.manage`, and puts every existing `Staff` user in it. Nobody loses access |
| Website | Full access to published courses for a staff token only with `courses.view_all` (Admin always). Otherwise the staff viewer owns nothing |
| Staff management | Admin-app endpoints to list, create, edit, deactivate staff and assign groups; groups CRUD; permission list |

## Build

1. **Catalog** `src/ChefLan.Commons/Auth/Permissions.cs`: `public static class Permissions` with one `const string` per
   code from the spec's catalog table (`StaffManage = "staff.manage"`, ...), plus `All`: a read-only list of
   `(Code, Name, Group, Sort)` with Vietnamese names and groups ("Nhân viên", "Khoá học", "Khách hàng", "Đơn hàng",
   "Tồn kho"). Commons, because both APIs and the seeding read it. Codes are never renamed or reused.
2. **Domain** (`ChefLan.Domain/Identity/Entities`): `Permission` (Code PK, Name, Group, Sort), `StaffGroup`
   (`AuditableSoftDeletableEntity`: Name, Description), `StaffGroupPermission` (GroupId, PermissionCode),
   `UserStaffGroup` (UserId, GroupId). `User` gets `ICollection<UserStaffGroup> Groups`.
3. **DB** (`ChefLan.DB/Configurations/Identity/`, one configuration per entity, `ToTable(..., "identity")`):
   `permissions` (`HasData` from `Permissions.All`), `staff_groups` (partial unique index on `name` where not deleted),
   `staff_group_permissions` (PK both columns, FK to both, cascade on group delete), `user_staff_groups` (PK both, FKs).
   Migration `StaffPermissions` via `make migration`; its `Up` also inserts the group "Quản lý khoá học", its four
   permissions, and one `user_staff_groups` row per existing non-deleted `Staff` user (`migrationBuilder.Sql`, audit
   columns set explicitly). Additive only: no drop, no rename.
4. **Token**: `StaffTokenData` gains `IReadOnlyCollection<string> Permissions`; `JwtTokenService.CreateStaffToken`
   adds one `ChefLanClaimTypes.Permission` (`"perm"`) claim per entry. `StaffAuthService` loads the user's effective
   permissions (union of non-deleted groups) through `IUserRepository` when it issues a token (login and refresh).
5. **Policies** (`AuthServiceCollectionExtensions`): one policy per catalog code, named by the code, pinned to the
   `Internal` scheme, requiring `act = Staff`, and a `PermissionRequirement` handled by a handler that passes when the
   role is `Admin` or a `perm` claim equals the code. Keep `AdminOnly`, `AnyUser`, `CustomerOnly`. `StaffOrAdmin` stays
   only where every staff member must get in (admin `me`, change password, auth endpoints).
6. **`ICurrentUser`**: add `bool HasPermission(string code)` (false unless the actor is Staff; true for Admin; else the
   `perm` claims). Implement in `HttpCurrentUser`/`CurrentUser`.
7. **Admin controllers**: replace `StaffOrAdmin` with the permission policy:
   - `courses.manage`: `AdminCategories`, `AdminCourses`, `AdminCourseImages`, `AdminCourseIncludes`, `AdminLessons`, `AdminLessonVideos`, `AdminUploads`.
   - `customers.manage`: `AdminCustomers`, `AdminEnrollments` (and lesson enrollments wherever they live).
   - `orders.manage`: `AdminOrders`.
   - `AdminMe` and `AdminAuth` keep their current policies.

   Check each controller for actions with their own `[Authorize]` and keep their intent.
8. **Website access**: `CoursesController`, `VideosController`, `CourseAccessController` pass
   `currentUser.TryGetStaffId(out _) && currentUser.HasPermission(Permissions.CoursesViewAll)` where they now pass
   `TryGetStaffId(out _)` as "viewer is staff". The response field `viewerIsStaff` keeps its name and now means "has full
   access as staff".
9. **Staff management** (Logic `Identity/Services/StaffAdminService`, controllers under `Controllers/Admin/`, all
   `staff.manage`):
   - `GET /api/v1/admins/permissions` -> `[{ code, name, group, sort }]`.
   - `GET/POST /api/v1/admins/staff-groups`, `GET/PUT/DELETE /api/v1/admins/staff-groups/{id}`: `{ name, description, permissionCodes[] }`; unknown code 400 `identity.unknown_permission`; duplicate name 409 `identity.group_name_taken`; delete is soft and removes memberships.
   - `GET /api/v1/admins/staff` (paged, `q`, `isActive`, `groupId`), `GET /api/v1/admins/staff/{id}`.
   - `POST /api/v1/admins/staff` `{ email, displayName, jobTitle?, role, groupIds[], temporaryPassword? }` (optional, plan 6): creates with `MustChangePassword = true`; duplicate email 409 `identity.email_taken`.
   - `PUT /api/v1/admins/staff/{id}` `{ displayName, jobTitle?, role, groupIds[], isActive }`: deactivating revokes refresh tokens.
   - `POST /api/v1/admins/staff/{id}/reset-password` `{ temporaryPassword? }` (optional, plan 6): sets `MustChangePassword`, revokes refresh tokens.

   Response `StaffAdminResponse { id, email, displayName, jobTitle, role, isActive, mustChangePassword, lastLoginAt, groups: [{ id, name }] }`.

   Rules:
   - Only an `Admin` may create an `Admin`, set `role = Admin`, or edit or deactivate an Admin. Otherwise 403 `identity.admin_only`.
   - Nobody can deactivate themselves or change their own role: 409 `identity.cannot_change_self`.
   - Passwords follow the existing staff password validator.
10. **`me`**: `StaffResponse` (admin `me`, login, refresh) gains `permissions: string[]`. For Admin this is every code in
    the catalog, so the frontend never special-cases the role.
11. **Tests** (`tests/ChefLan.Logic.Tests`): the permission handler (Admin passes; perm claim passes; missing fails;
    customer token fails); effective permissions as the union of groups, ignoring deleted groups; the staff admin rules
    (admin-only, self-change, duplicate email or name, unknown code); `HasPermission`.
12. **Docs**: CLAUDE.md "Auth" (permissions, `perm` claim, the policy per code, "Staff on the website" now needs
    `courses.view_all`, API conventions line that admin controllers use permission policies, not `StaffOrAdmin`);
    tick plan 1 in `../spec.md`.

## API contract (for plans 6 and 7)

- All endpoints above: staff token (`Internal`). JSON. Enums as strings (`role: "Admin" | "Staff"`).
- `permissions` in `me`/login/refresh is the **effective** list: what the menu uses to show or hide items. It is a hint
  for the UI; the API enforces each endpoint on its own.
- `403` = signed in but missing the permission; `401` = not signed in or token expired.
- Group permission changes reach a signed-in user at their next refresh, within 15 minutes.

## Done when

- `dotnet build ChefLan.slnx -c Release -warnaserror`, `dotnet test`, `make migrate` on the local DB.
- The migration is reviewed: only creates tables and inserts rows.
- Curl against the local API (`Smtp__Host=` empty):
  - The seeded Admin's token has no `perm` claims, and `me.permissions` lists every code.
  - Create a group with `stock.production.write` only and a Staff user in it. Their token gets 403 on `GET /api/v1/admins/courses` and 200 on `/api/v1/admins/me`. On the website, `GET /api/v1/courses/{slug}/access` says they own nothing.
  - An existing Staff user (in the seeded group) still gets 200 on the course admin endpoints.
  - Deactivating a user makes their refresh fail.
- Implementation notes added here.

## Implementation notes

Done 2026-12-24.

**Files.** New: `Commons/Auth/{Permissions,PermissionRequirement}.cs`; `Domain/Identity/Entities/{Permission,StaffGroup,StaffGroupPermission,UserStaffGroup}.cs`;
four configurations and migration `20261224034426_StaffPermissions` in `ChefLan.DB`; `StaffGroupRepository`; `Logic/Identity`
(`StaffAdminService`, `EffectivePermissions`, contracts, ports, validators); controllers `AdminPermissions`, `AdminStaffGroups`,
`AdminStaff`; tests `PermissionPolicyTests`, `StaffAdminServiceTests`. Changed: auth in Commons (policies, `perm` claim,
`ICurrentUser.HasPermission`), `StaffAuthService`, `IUserRepository`/`UserRepository` (`ListAsync` was a skeleton),
`EnrollmentService`, the three website controllers, the ten admin controllers.

**Differences from the plan.**
- `Permission.Group` is column `group_name` (`group` is reserved in SQL).
- Unknown `groupIds` answer 400 `identity.unknown_group` (the plan named no code).
- The unused `identity.email_already_used` error became `identity.email_taken`.
- The admin-only rule also covers reset-password on an Admin. The actor's role is read from the database, not the token.
- `PUT /staff/{id}` without `isActive` is 400, not a deactivation.
- A staff viewer without `courses.view_all` gets `GET /courses/{slug}/access` through a new `GetNoCourseAccessAsync`
  (nothing owned, no quote), since the customer path needs a customer id.

**Verified.** Release build with warnings as errors; 126 tests pass; migration applied to the local database, and on a scratch
database from the previous migration with existing staff (through `dotnet ef` and the idempotent SQL, run twice). Curl-style
script against a local API on 5059: every guarded admin action (67) is 401 anonymous, 401 customer, 403 production-only staff,
plus the "Done when" cases and the staff rules.

**Deploy note.** The migration only creates tables and inserts rows (backwards-compatible). Access tokens issued before the deploy
have no `perm` claims, so a signed-in `Staff` user gets 403 until their next refresh (at most 15 minutes). Admins are unaffected.

**Not verified.** Uploads with a real B2 or Bunny account (only their policy); the admin and website front ends.
