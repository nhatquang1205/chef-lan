# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Backend for chef Lan's online cooking courses, replacing a manual process (one Facebook
group per course, videos posted there, customers added by hand) with a real system of
record. Courses, lessons and video links live in this backend. It also serves the
**internal** side of the business, which is why there are two separate account populations.

**Status**: the solution structure, schema and **authentication** (staff and customer login,
refresh, logout, `me`, rate limiting) and **content CRUD** (categories, courses, lessons,
lesson videos, publish) are done and verified — see `docs/auth/` and `docs/course-content/`.
Staff have function permissions through groups,
with staff management endpoints (`docs/stock/`, plan 1).
The stock API (`ChefLan.Stock.API`) has its product, category and shift catalog (plan 3) and the stock workflow: batches,
take-over and close of shifts, reports (plan 4).
Next: enrollments and the customer learning endpoints. The docs carry the reasoning behind
most decisions below.

**Feature docs live in `docs/<feature>/`** — `spec.md` for context, decisions and shared
rules, plus one numbered file per plan under `plans/`. Keep them current as work lands;
`spec.md` carries the plan index and status table.

**Workflow** (skill `.claude/skills/write-plan`): the main session writes the plan and confirms its decisions with the user, then hands it to an
implementer subagent in `.claude/agents/` (Sonnet): `be-implementer` (this repo), `fe-implementer` (`../chef-lan-web`),
`fe-admin-implementer` (`../chef-lan-admin`). They code, verify, fill the plan's "Implementation notes" and never
commit or push; the main session reviews the diff, verifies, and commits. Admin and web plans can run in parallel once
the backend contract is in.

## Commands

`make help` lists every target. The important ones:

```bash
docker compose up -d                 # Postgres :5432, pgAdmin :5050
make build                           # dotnet build (solution is ChefLan.slnx)
make run                             # runs the API — port 5059, from launchSettings.json
make migrate                         # apply migrations locally
make migration NAME=AddPayments      # create a migration
make migration-remove                # drop the last unapplied migration
make script                          # idempotent SQL artifact for production deploys
make psql                            # psql shell on the local database
make reset                           # drop + recreate local DB (destroys local data), both contexts
make stock-migration NAME=AddBatches # the same four for StockDbContext (startup project ChefLan.Stock.API)
make stock-migrate
make stock-migration-remove
make stock-script                    # artifacts/cheflan-stock.sql
dotnet run --project src/ChefLan.Stock.API   # stock API, port 5061 (shares the Courses API's user-secrets)
```

Always go through `make` for EF commands. A bare `dotnet ef` needs four flags
(`--project src/ChefLan.DB`, `--startup-project src/ChefLan.Courses.API`, `--context
ChefLan.DB.Contexts.CoursesDbContext`, `--output-dir Migrations/Courses`) and silently does
the wrong thing without them.

`dotnet-ef` is pinned to **10.0.12 as a local tool** in `dotnet-tools.json`, so invoke it as
`dotnet dotnet-ef`. A globally installed `dotnet-ef` older than 10 cannot load `net10.0`
projects and fails with a confusing assembly-load error.

### Tests

`tests/ChefLan.Logic.Tests` holds pure-logic tests (payment rules and flow over fakes). A single test runs
with `dotnet test --filter "FullyQualifiedName~MyTest"`. Prefer `Testcontainers.PostgreSql`
over EF InMemory — InMemory ignores query filters, partial indexes and `numeric` precision,
which is precisely what this schema relies on.

### Local secrets

Startup fails fast if either signing key is missing or under 32 bytes:

```bash
dotnet user-secrets set "Jwt:Internal:SigningKey" "$(openssl rand -base64 48)" --project src/ChefLan.Courses.API
dotnet user-secrets set "Jwt:Customer:SigningKey" "$(openssl rand -base64 48)" --project src/ChefLan.Courses.API
dotnet user-secrets set "Seed:AdminPassword"      "$(openssl rand -base64 18)" --project src/ChefLan.Courses.API
dotnet user-secrets set "Staff:DefaultTemporaryPassword" "$(openssl rand -base64 12)" --project src/ChefLan.Courses.API
```

The two JWT keys **must differ** (see Auth below). Without `Seed:AdminPassword` the seeder
logs a warning and creates no Admin. After adding a `UserSecretsId` to a csproj, rebuild —
`dotnet run --no-build` uses a stale assembly and the secrets silently do not load.

Package versions live in `Directory.Packages.props` (Central Package Management). Add
packages with no `Version` attribute in the csproj.

### Configuration precedence

`appsettings.json` -> `appsettings.{Environment}.json` -> **`appsettings.Local.json`** ->
user-secrets -> environment variables -> command line. Later wins.

`appsettings.Local.json` is gitignored and loaded by an explicit `JsonConfigurationSource`
inserted in `Program.cs` after the last `appsettings*.json` source.
`appsettings.Local.example.json` is the committed template — copy it.

**Never set `ASPNETCORE_ENVIRONMENT=Local` to pick that file up.** It loads, but
`IsDevelopment()` becomes false, which silently disables OpenAPI/Scalar, skips the seeder,
and turns off `EnableSensitiveDataLogging`. Keep the environment `Development` and use the file.

On a server, use **environment variables**, with `__` in place of `:`
(`Video__Bunny__ApiKey`). They outrank every JSON file, so a stale `appsettings.Local.json`
in a deploy artifact cannot override them. Do not write secrets into a committed
`appsettings*.json`, and never bake them into a Docker image at build time — image layers
are readable by anyone who can pull the image.

## Architecture

Clean Architecture, five inner projects and the hosts, dependencies strictly inward:

```
ChefLan.Domain         -> nothing     entities + enums; NO project or package references
ChefLan.Commons        -> nothing     Result, paging, IClock, slug, VND, both JWT schemes
ChefLan.Logic          -> Domain, Commons              use cases + PORTS (interfaces)
ChefLan.DB             -> Domain, Commons              persistence model ONLY
ChefLan.Infrastructure -> Domain, Commons, Logic, DB   adapters: implements the ports
ChefLan.Courses.API    -> all of the above             controllers, composition root
ChefLan.Stock.API      -> all of the above             stock controllers, composition root; internal only
ChefLan.Admin.Bff      -> nothing of the above         YARP gateway for the admin app (docs/stock/)
```

**`ChefLan.DB` vs `ChefLan.Infrastructure`** — the split is deliberate:

- `ChefLan.DB` is the persistence model and nothing else: `CoursesDbContext`, entity
  configurations, interceptors, migrations, `ChefLanSchemas`. It **does not reference
  `ChefLan.Logic`** and must stay that way — it knows no ports and no use cases.
- `ChefLan.Infrastructure` is the adapter layer: repositories over that DbContext, the
  seeder, and technical services (email, file storage, signed video links). It is the only
  project that binds a Logic port to a concrete implementation.

**Use-case services do NOT live in Infrastructure.** "Service" means two different things:
a use case (grant an enrollment, log a customer in) is application logic and belongs in
`ChefLan.Logic/<Domain>/Services/`; a technical service (send mail, store a file, sign a
URL) is an adapter and belongs in `ChefLan.Infrastructure/Services/`.

`Program.cs` calls `AddChefLanCommons()`, `AddChefLanLogic()` and
`AddChefLanInfrastructure(...)`. The last one calls `AddCoursesDataAccess(...)` from
`ChefLan.DB` internally, because DB owns the DbContext so DB owns registering it.

`ChefLan.Stock.API` does **not** use those all-in-one entry points: it calls `AddChefLanCommons()`, `AddStockModule()`
(deliberately not part of `AddChefLanLogic()`: the other domains need repositories the stock host does not register)
and `AddStockInfrastructure(...)` (stock data access, repositories, the spreadsheet reader and the KiotViet client; no email, storage or video). The Courses
API registers nothing from stock. `UnitOfWork<TContext>` binds `IUnitOfWork` to each host's own context. For auth it
calls `AddChefLanStaffAuth` (Internal scheme only, so it needs no customer signing key) plus `AddChefLanAuthorization`.
Every stock route starts with `/api/v1/stock/` (the BFF forwards it unchanged) and every stock controller carries the
`StockAccess` policy (Admin or any `stock.*` permission), with `stock.catalog.manage` added on catalog writes.

**Stock workflow** (`docs/stock/plans/04-stock-workflow.md`), things that bite:

- A **shift session** is one shift on one business date (`StockTime`: UTC+7, fixed offset). **Take-over** (`POST
  /stock/sessions`) approves the previous session's handover and opens the next one for today; that **locks** the
  previous one. A close can be corrected (replaced as a whole) until then.
- At most one session is not locked: `uq_shift_sessions_one_unlocked`, a partial index on a constant, created by raw
  SQL in the migration (not in the EF model). So take-over saves twice inside one transaction: lock first, then insert.
- Approving a batch bumps `shift_sessions.approved_batch_count` on purpose: the session's `xmin` turns a race between
  approve, close and take-over into a 409. Read the session before its batches.
- Stock quantities are `numeric(12,3)` / `decimal`, up to 3 decimals, because the shop sells halves (plan 11); responses
  drop trailing zeros through `StockQuantity.Normalize`.
- The ledger maths is `ShiftLedger` (pure). Lines store product and staff **name snapshots**; reports read only stored
  columns, never the catalog or `identity`.
- A batch counts in the session that is open when it is **approved**, not when it was baked. While a session is open its
  `produced` is computed from the approved batches; the stored column is written at close.
- `products.track_stock = false` (plan 7) refuses **new** entries (`stock.product_not_tracked`); a product already in
  the session stays countable (`StockTracking`), or stock on hand could not be closed.
- **KiotViet product import** (plan 9, `POST /api/v1/stock/products/import[/preview]`, multipart, .xlsx of an English
  KiotViet export, read by MiniExcel behind `ISpreadsheetReader`; rules in `KiotVietImport`, pure). Stateless: apply
  recomputes from the file. `products.kiotviet_code` (KiotViet "Item code", set only by the import) is the match key,
  and will be for the coming sales sync; our `code` is separate and may differ. A match gets name, category and sale
  price, plus tracking; a deleted product is created again. The ticks set `track_stock` on every product of the file's
  groups, new or existing (plan 13; a tracking-only change counts as updated; no group or not in the file = unchanged),
  and `product_categories.track_stock_on_import` remembers them.
- Deleting a shift (`DELETE /stock/shifts/{id}`) is **Admin only** (`AdminOnly`); create and edit stay
  `stock.catalog.manage`.
- Products have an optional `image_url` (plan 8), for the admin only: session lines and reports do not snapshot it.

**KiotViet sales sync** (`docs/stock/plans/10-kiotviet-sales-sync.md`), things that bite:

- It uses KiotViet FnB's **internal web API** (the official one is for partners): it can change without notice. All
  reading of answers is in `KiotVietParser`, all requests in `KiotVietClient`; a surprise is a recorded failure, never a
  broken stock workflow. **2 = cancelled is assumed** until the live check.
- Config `KiotViet__*`: `Enabled`, `Retailer`, `BranchId`, `UserName`, `Password` (optional `FingerPrintKey`,
  `PollSeconds` >= 60; `FnbBaseUrl`/`GatewayBaseUrl` only for a local stub). Off unless enabled and the four
  credentials are set. The token stays in memory; neither it, the password nor a response body is ever logged.
- **Per invoice only the sold lines (code, name, quantity) and its time are stored, kept forever**; no price, customer
  or payment, no returns (plan 12: `kiotviet_counted_invoices` + `kiotviet_invoice_lines`). Every total (time span,
  category, shift session) is summed from the lines of invoices not cancelled; a cancellation only sets `cancelled_at`.
  Counted invoices with `lines_stored = false` are read again, 50 per poll. `kiotviet_daily_sales` and
  `kiotviet_session_sales` are unused and no longer in the EF model: the migration that drops them must be given its
  `DropTable` calls by hand, EF will not scaffold them.
- `KiotVietSyncWorker` in the stock host polls; **one instance only**. Each invoice is one transaction.
- New sales are listed from today (yesterday too until 00:30), or from the day of the last good poll if earlier;
  cancellations over the last 3 days. Both stop 3 days back: a longer outage, or a later cancellation, is missed.
  An invoice edited in place (same id) is not recounted.
- One Error (so one Discord alert) per run of failures, after 30 minutes; other failures are Warnings.

Web plumbing both APIs share lives in `ChefLan.Commons/Web`: `GlobalExceptionHandler`, `ResultToActionResultExtensions`,
`ValidationFilter`, `AddChefLanOpenApi` (title, description and bearer schemes per host). `ConflictException` is in
`ChefLan.Commons/Results` for the same reason. Rate limiting and forwarded headers stay in the Courses API.

A future `ChefLan.Restaurants.API` references the same five inner projects.
`ChefLan.Admin.Bff` is not part of this graph: it is a gateway that references none of them (see "Admin BFF").

Rules that are easy to violate and expensive to undo:

- **EF Core belongs in `ChefLan.DB` and `ChefLan.Infrastructure` only.** No `DbContext`
  and no EF type or attribute may appear in Logic, Commons or Domain.
- **Ports never expose `IQueryable`.** Repository interfaces return entities,
  `PagedResult<T>` or `Result<T>`, never a query to be composed by the caller.
- **Query predicates that carry business meaning live in Logic**, in
  `ChefLan.Logic/Courses/Queries/CourseQueryExtensions.cs` — what "published", "in this
  category" and "newest first" mean are application rules, not data access. These are pure
  LINQ over `IQueryable<T>`, which is BCL (`System.Linq`), **not** EF Core, so Logic stays
  ORM-free. Provider-specific predicates are the exception: `EF.Functions.ILike` is
  Npgsql-only and is applied inline in `CourseRepository` rather than as an extension
  method, so it cannot drift into Logic. Keep that rule — it is why `ChefLan.Logic` has no
  EF package reference, and a `dotnet list package` on it should stay that way.
- **Escape LIKE metacharacters** before interpolating user input into an ILIKE pattern.
  `CourseRepository.EscapeLikePattern` does this; without it, searching `%` returns the
  whole catalog. Not injection (EF parameterises the pattern) — just wrong results.
- **`ChefLan.Domain` stays dependency-free.** No packages, no `ChefLan.Commons`. That is
  why entity prices are plain `decimal` and `Vnd` lives in Commons.
- **Controllers inject Logic interfaces, never `DbContext`.** The API references
  `ChefLan.DB` solely so `Program.cs` can call `AddCoursesDataAccess(...)`.
- **No generic `IRepository<T>`**, and no AutoMapper or MediatR (both went commercial in
  2025). Mapping is hand-written `ToResponse()` extensions in `Mapping/` folders.

Each layer uses a **folder per bounded context** (`Identity/`, `Customers/`, `Courses/`):

1. One `public static` DI entry point per domain folder (e.g. `CoursesModule.AddCoursesModule`);
   services are `internal sealed`, so the API cannot resolve them by name.
2. No cross-domain `using` — `Logic.Courses.*` must not reference `Logic.Customers.*`.
3. Nothing at the root of `ChefLan.Logic` except `Abstractions/` and `DependencyInjection/`.
   Code moves to `Abstractions/` only if two domains need it and it names no domain noun.
4. Splitting a microservice out later = moving matching folders out of Domain/Logic/DB.
   Resist adding a sixth project when Commons feels crowded; add a folder instead.

## Auth: two populations that must never mix

`identity.users` is **internal staff** (`Admin`, `Staff`). `customers.customers` is
**external buyers**. They are disjoint: no foreign key either way, no shared credential, no
shared token. A staff member who buys a course registers a separate customer account.

| | staff | customer |
|---|---|---|
| JWT scheme | `Internal` | `Customer` |
| audience | `cheflan-internal` | `cheflan-customer` |
| signing key | `Jwt:Internal:SigningKey` | `Jwt:Customer:SigningKey` |
| `act` claim | `Staff` | `Customer` |
| routes | `/api/v1/admins/**` | everything else |
| self-registration | no — an Admin creates them | yes |

**`sub` means different things under the two schemes** — a user id under `Internal`, a
customer id under `Customer`. If both validated with the same key, a customer token with
`sub=1` would be an admin token. Four deliberately redundant defences, all in
`ChefLan.Commons/Auth/AuthServiceCollectionExtensions.cs`:

1. Different signing keys (the one that actually matters).
2. Different audiences, both validated.
3. An `act` claim required by every policy.
4. Every policy pins `AddAuthenticationSchemes(...)`, so a customer token on an admin route
   fails authentication rather than falling through to a role check.

**`ICurrentUser` is the one accessor for both populations**, filled by
`app.UseChefLanCurrentUser()`, which **must run after `UseAuthorization()`** — the default
scheme is `Customer` and policies pin their own, so `HttpContext.User` is only the right
principal once authorization has run. It deliberately has **no bare `long Id`**: read an id
with `TryGetStaffId` or `TryGetCustomerId`, each of which is false unless the `act` claim
matches. That is what stops a customer id being used as a staff id. `Source` is null when
unauthenticated. Controllers on a pinned policy still guard with `TryGet*Id` and return 401.

`MapInboundClaims = false` keeps the short claim names (`sub`, `role`, `act`).

**The web client has one login form, so `/api/v1/auth/*` and `/api/v1/me` are a shared entry point.**
`POST /api/v1/auth/login` tries the customer credentials first and, only if the *same* email and
password are not a customer's (`customer.invalid_credentials`), tries them as a staff account — so an
admin signs in on the web with her staff login and gets a normal **Internal** token. The response
(`SessionResponse`) carries `actor: "Customer" | "Staff"` and exactly one of `customer` / `staff`.
`/auth/refresh` falls back to the staff refresh-token table the same way, and `/auth/logout` and `/me`
use the `AnyUser` policy (either scheme) and branch on `ICurrentUser`. Tokens are **not** merged: a staff
token is still signed with the staff key, has the staff audience and `act=Staff`, still cannot be read
as a customer id, and a customer token is still refused on `/api/v1/admins/**`. What is shared is only
the entry point, so the rate limit (`auth-login`) and per-account lockout are too: five wrong passwords
against an admin's email lock the admin out from either login endpoint. Every failing path costs two
password verifications (a miss verifies a dummy hash), so neither status code, body nor timing says
which population an email belongs to. A customer who exists but is locked, inactive or not activated
gets *that* answer and is never retried as staff. Admin endpoints (`/api/v1/admins/**`) are unchanged.
**Staff on the website see everything published.** The lesson page (`GET /courses/{slug}/lessons/{lessonSlug}`) and
playback (`GET /videos/{publicId}/playback`) require a signed-in account (`AnyUser`: customer OR staff token; anonymous
is 401). A staff token gets full access there (every published video unlimited, every recipe) and
`GET /courses/{slug}/access` answers "everything" with `viewerIsStaff: true`. **That needs `courses.view_all`**
(Admin always has it): a staff account without it owns nothing (no recipes, free videos only, `viewerIsStaff: false`).
The course list and course page stay public (`[AllowAnonymous]`). Who is asking is always decided with
`ICurrentUser.TryGetStaffId/TryGetCustomerId`.

**Staff permissions** (`docs/stock/`): the catalog is `ChefLan.Commons/Auth/Permissions.cs`, copied to
`identity.permissions` by migration (`HasData`; adding a code needs a migration, codes are never renamed or reused).
Admins put staff in groups (`identity.staff_groups`); `Role = Admin` has every permission, `Staff` the union of its
groups'. Each code has a policy of the same name (Internal scheme, `act=Staff`); the staff access token carries one
`perm` claim per permission (none for Admin), so a group or role change applies at the next refresh (up to 15 min).
In code, ask `ICurrentUser.HasPermission`. `me`/login/refresh return the effective `permissions` as a UI hint.
Staff and groups are managed at `/api/v1/admins/{staff,staff-groups,permissions}` (`staff.manage`, held by no seeded
group). Only an Admin may create or touch an Admin; nobody deactivates themselves or changes their own role. A
non-Admin given `staff.manage` can put anyone, themselves included, in any group: treat it as near-Admin.
Creating or resetting a staff account without `temporaryPassword` uses `Staff:DefaultTemporaryPassword` (8-128
characters or startup fails; unset = 400 `identity.default_password_not_set`); it is never returned or logged.

Login rules, identical for both populations (`ChefLan.Logic/Abstractions/LoginSecurity.cs`):
5 failures lock for 15 minutes (the locked check runs *before* the password check, so the
right password is refused too); unknown email verifies against a dummy BCrypt hash so timing
does not reveal which emails exist; refresh tokens rotate, and presenting an already-rotated
one revokes every token for that account. Refresh tokens are SHA-256 hashed at rest and
travel in the JSON body. A customer with no password gets a distinct 403 `not_activated` —
a deliberate enumeration trade-off, flip it in `CustomerAuthService.LoginAsync` if unwanted.

## Admin BFF

`src/ChefLan.Admin.Bff` (port 5060, `dotnet run --project src/ChefLan.Admin.Bff`) is the admin app's only backend: **the
admin app never sees a token**. Spec: `docs/stock/`, plan 2. The customer website does not use it.

- **Proxy (YARP):** `/api/v1/stock/**` goes to the stock API (502 until it exists), every other `/api/v1/**` to the
  courses API. Caller's `Authorization` and `Cookie` are removed, the session's bearer token added. 404 here:
  `/api/v1/admins/auth/**` except `change-password`, `/api/v1/auth/**`, `/api/v1/payments/**`, and any path that still
  holds `%` or `\` after decoding (it would be decoded again upstream and dodge the block).
- **Own endpoints:** `/api/bff/{login,logout,me,health}`.
- **Cookie:** `__Host-cheflan-admin` (`cheflan-admin` in Development), httpOnly, SameSite=Strict, holds both tokens,
  encrypted with Data Protection keys in `Bff:DataProtectionKeysPath` (persist it, or a redeploy signs everyone out).
  It expires with the refresh token: `Bff:SessionLifetimeHours` must equal the API's `Jwt:Internal:RefreshTokenDays`.
- **CSRF:** anything but GET/HEAD under `/api` needs an `Origin` listed in `Bff:AllowedOrigins`.
- **Refresh (`TokenRefresher`):** one upstream refresh per old token, remembered 2 minutes (longer while the request
  that did it is still running, or a long upload would log the user out). Never cancel a refresh with the request, and
  never write the cookie before the response starts. **In memory: run exactly one BFF instance.** Ended sessions
  (logout, password change) are also in memory: after a restart a copied cookie works until its access token expires.
- **Behind a proxy:** the BFF needs `ForwardedHeaders:KnownProxies` (nginx), and the courses API must list the BFF's
  address too, or all staff share one rate-limit bucket.

## Customers without credentials, and why enrollments point at them

`customers.email` and `customers.password_hash` are **both nullable**. Staff can record
every member of an existing Facebook group — name, FB profile, phone, what they paid — and
grant enrollments immediately, with no login. They sign in later once an invite is accepted.
Rows without an email still exist from before, but the admin now **requires an email on create and update**
(`docs/customer-profile/`). `customers.province_code` (one of 34, `ChefLan.Commons/Geography/VietnamProvinces.cs`, served by
`GET /api/v1/provinces`) is optional in the admin; `CustomerResponse.profileComplete` = phone and province set, and
`PUT /api/v1/me/profile` (customer only) sets name, phone and province. `facebook_name` is gone.

Therefore **`enrollments.customer_id` references a customer, not a user.** There is no
user → customer resolution step because there is nothing to resolve; a customer token's
`sub` *is* the customer id.

Consequence to expect: duplicate customer rows are possible by design, so a staff "merge
customers" action (repoint `enrollments.customer_id`, soft-delete the loser) will be needed
once the Facebook backlog is imported.

## Database

Four schemas in one database. `CoursesDbContext` owns `identity` (staff), `customers` and `courses`;
`StockDbContext` owns `stock`, with its own history table `stock.__ef_migrations_history` and migrations in
`Migrations/Stock/`. Each context applies only its own configurations (`CoursesDbContext` excludes the
`Configurations.Stock` namespace: keep stock configurations there). A further context gets its own schema and history
table the same way. Production does not apply the stock script yet (deploy plan 5).

Stock catalog rows are soft-deleted and hidden by query filters, so history rows (stock ledger) must snapshot the names
they need, or read with `IgnoreQueryFilters`.

Boundary invariants — these are what make a future service split cheap:

- A DbContext maps only tables in schemas it owns.
- **No FK crosses a schema boundary unless one context owns both sides.**
  `courses.enrollments -> customers.customers` is legal today; a future `restaurants.*` row
  pointing at `customers.customers` is not.
- **Nothing in `identity` references `customers`, or the reverse.**
- `enrollments.granted_by_staff_id` and `customers.created_by_staff_id` hold an
  `identity.users.id` **with no FK**, so `courses` has no hard dependency on `identity`.
  Audit columns (`created_by_user_id` etc.) are FK-less for the same reason.

### Conventions that bite if ignored

- **snake_case** via `EFCore.NamingConventions`. Postgres folds unquoted identifiers to
  lowercase, so PascalCase would force quoting in every ad-hoc query.
- **Configuration is one `IEntityTypeConfiguration<T>` per entity** under
  `ChefLan.DB/Configurations/<Domain>/`. **Zero data annotations** — Domain must stay
  EF-free, so the config file is the only place to look. Each calls `ToTable(name, schema)`
  explicitly so the schema seam is visible where the table is owned.
- **Every unique index on a soft-deletable table must be partial** on `is_deleted = false`.
  Without it, a deleted course's slug can never be reused. `uq_customers_email` additionally
  filters `email IS NOT NULL`.
- **`lessons (course_id, sort_order)` is deliberately NOT unique.** A partial unique index
  cannot be `DEFERRABLE` in Postgres, so a unique one breaks drag-and-drop reordering.
  Uniqueness is owned by the reorder use case, rewriting the course's rows in one
  transaction. Do not "fix" this index.
- **Enums are int-backed** with a `CHECK` pinning the range and a column comment
  documenting the values. Assign values explicitly and **never renumber**.
- **`timestamptz` only, UTC only, always from `IClock`.** Never `DateTime.Now` — Npgsql
  throws on non-UTC writes to `timestamptz`; treat that as a guard rail, not an obstacle.
- **`numeric(12,0)` for VND** (no minor unit). Postgres *rounds* a fractional amount rather
  than rejecting it, so `Vnd.IsValid` is what actually rejects one — validate in the
  application layer.
- Soft delete applies to `users`, `customers`, `courses`, `lessons`, `categories`. Not
  `enrollments` (revocation is `status = Revoked`, preserving the grant and money record)
  and not the refresh-token tables (they have `revoked_at`).
- `inet` is not used for IP columns: Npgsql maps it to `IPAddress`, not `string`. These are
  display-only audit fields stored as `varchar(45)`.
- **`Database.Migrate()` is never called outside Development.** It races across replicas and
  needs DDL rights at runtime. Production applies the reviewed output of `make script`.

## API conventions

- Admin routes are `/api/v1/admins/...` (plural); customer routes `/api/v1/...` are
  read-only apart from auth. Every admin controller names a permission
  (`[Authorize(Policy = Permissions.CoursesManage)]`); `StaffOrAdmin` is only for what every staff member may do
  (admin `me`, logout, change password). A new admin controller without a permission is open to bakers and sellers.
- CORS: policy `Web`, origins from `Cors:AllowedOrigins` (empty = no cross-origin access;
  `http://localhost:3000` in Development; production lists both front ends, `Cors__AllowedOrigins__0`
  = the website, `__1` = the admin). No
  credentials — tokens are in JSON bodies. The customer web app is a separate repo
  (`chef-lan-web`, see `docs/customer-web/`).
- Enums travel as **strings** (`"status": "InActive"`), via `JsonStringEnumConverter`, registered for both MVC and the minimal-API options (OpenAPI
  reads the latter, so without both the API document would describe enums as numbers).
- Failures are `Result<T>` -> `ResultToActionResultExtensions`; validation is FluentValidation
  in `ChefLan.Logic/**/Validators/`, run by `ValidationFilter` (400 `ValidationProblemDetails`).
- A save that loses a race (stale `xmin`, or a unique index hit concurrently) throws
  `ConflictException` from `UnitOfWork`, which the exception handler turns into a 409.
- Slugs are generated on create and **never change on rename**; unique per scope with `-2`,
  `-3`. Denormalized counters (`lesson_count`, `video_count`, durations) are recomputed in
  memory from tracked entities and saved in the same `SaveChanges` as the write.
- Reorder endpoints take the full ordered id list and 400 unless it is exactly the parent's
  live children. Public video URLs always go through `IVideoLinkResolver`; a non-free video
  has no `url` key in the response at all.

## Deployment

Production runs as a container (`Dockerfile`) behind nginx on its own host, `api.bonbocon.com` (whole host ->
`127.0.0.1:5100`; `deploy/nginx/`), next to the shared Postgres container. The website is `courses.bonbocon.com`,
the admin `admin.bonbocon.com`; both call the API cross-origin. All hosts are behind Cloudflare's proxy (Full (strict) TLS);
`deploy/nginx/cloudflare-realip.conf` restores visitor IPs from `CF-Connecting-IP`, or the login rate limit would see Cloudflare edges. Cloudflare caps bodies at 100 MB: big videos are uploaded in the Bunny dashboard, not through the admin. The DuckDNS hosts are retired. `deploy/` holds the compose
file, `deploy-api.sh` and the VPS setup guide; `.github/workflows/deploy.yml` builds, pushes to GHCR
and deploys. Design: `docs/deploy-api/`. Things that bite:

- **Three containers** in the compose project `cheflan`, one image each with the same git sha: `cheflan-api` (`127.0.0.1:5100`),
  `cheflan-bff` (`5101`; nginx `admin.bonbocon.com/api` goes here) and `cheflan-stock` (`5102`, only for the deploy's health check;
  nginx never routes to it, the BFF reaches it over the compose network). The deploy applies `cheflan-courses.sql`, then
  `cheflan-stock.sql`, and succeeds only when all three are healthy. Runbook: `deploy/README.md`; plan `docs/stock/plans/05-deploy.md`.
- **BFF: exactly one instance** (refresh coordination is in memory). Its cookie keys are on the `cheflan-bff-keys` volume; no
  `env_file`, no secrets. It has a fixed address (`172.30.10.20`) that the API trusts as `ForwardedHeaders__KnownProxies__1`, or all
  staff would share one login rate-limit bucket.
- **Stock API gets two secrets only**, `ConnectionStrings__ChefLanDb` and `Jwt__Internal__SigningKey` (plus the optional `KiotViet__*`, listed one by one in the compose file): never give it the `.env`.
- **Secrets are environment variables** from a `.env` on the VPS (`__` for `:`), never in the image.
  The two JWT keys must differ and must not be the dev ones.
- **The first Admin** is created only when `Seed__RunOnStartup=true` (idempotent, creates nothing
  but an Admin if none exists). Set it for the first deploy, then remove it.
- **Rate limiting depends on `ForwardedHeaders__KnownProxies__0`** being the Docker network gateway
  (compose pins `172.30.10.1`). Wrong or missing, every visitor shares one login budget (5/min for
  the whole site). nginx must *overwrite* `X-Forwarded-For`, not append.
- Migrations are applied by the deploy from the generated idempotent SQL, as the app's own database
  role, before the new container starts. Keep migrations backwards-compatible for one release:
  rollback re-deploys the previous image against the newer schema.
- **Origin answers only Cloudflare:** every bonbocon server block starts with `include snippets/cloudflare-only.conf;` (`return 444` unless `$from_cloudflare`, a `geo` on `$realip_remote_addr`, never `allow`/`deny`: the real-IP module has rewritten `$remote_addr`); `default-deny` is the default server; ufw allows 22/80/443. wish-list (DuckDNS, not proxied) shares this nginx and must not include the snippet. Cloudflare's ranges live in two files (`cloudflare-realip.conf`, `cloudflare-only.conf`): keep them identical. Plan `docs/deploy-api/plans/09-cloudflare-only-origin.md`.
- **Backup:** `deploy/backup/backup-db.sh` (cron 03:00 in `~/chef-lan-backup`): `pg_dump` of `cheflan` only, gpg-encrypted, to a private B2 bucket (retention = B2 lifecycle rule, the key has no delete), a Discord line on success and on failure. Restore steps in `deploy/README.md`.
- CORS must list both front ends in production (`Cors__AllowedOrigins__0=https://courses.bonbocon.com`, `__1=https://admin.bonbocon.com`);
  only Development allows `http://localhost:3000`. `Web__PublicBaseUrl=https://courses.bonbocon.com`.

## Payments: orders paid on SePay's hosted page (Payment Gateway)

Design and reasons: `docs/payments/`. A customer creates an **order** (price decided by the server); the response carries a **signed form** that the
browser POSTs to SePay's hosted payment page. SePay's IPN (`POST /api/v1/payments/sepay/ipn`, secret in `X-Secret-Key`) names the order by
`order_invoice_number` (= our order code) and pays it: `OrderFulfilment.MarkPaidAsync` is the only way an order becomes Paid (webhook, staff mark-paid,
staff link), and it grants through `GrantCourseAsync`/`GrantLessonAsync` in the same SaveChanges. Things that bite:

- **Contact orders:** `CreateOrderRequest.Method` is `BankTransfer` (default) or `ContactChef`. Only BankTransfer needs SePay (`CheckoutDisabled` 503 otherwise); a contact order has `payment: null`, lasts `Payment:ContactOrderLifetimeDays` (7) and is approved by staff through the same `mark-paid`, expired or not. Re-requesting the item with the other method switches the waiting order and keeps its code. `GET /api/v1/admins/orders` filters by `status` (EFFECTIVE status), `paymentMethod`, `customerId`, `q`.
- **Bank transfer is off by default** (`Payment:BankTransferEnabled`, set `Payment__BankTransferEnabled=true` to turn on): `/checkout/config` says `enabled: false` and a `BankTransfer` order is 503; `IPaymentSettings.SePayConfigured` (not `CheckoutEnabled`) gates the IPN, so a transfer made before the switch is still paid. Plan: `docs/payments/plans/04-bank-transfer-switch.md`.
- **The transaction is stored first** and `(provider, provider_transaction_id)` is unique: that is the idempotency, so a retried
  notification is harmless. Never match before storing.
- **Orders created by staff** (`POST /api/v1/admins/orders/quote`, `POST /api/v1/admins/orders`, `PaymentMethod = StaffCreated`): Paid when created
  (`PaidVia = Manual`, the required `note` is `PaidReason`), courses only, each once, through `OrderFulfilment.MarkPaidAsync` inside
  `IUnitOfWork.InTransactionAsync` (each grant saves on its own, so the transaction is what makes the order all-or-nothing). `OrderQuote`
  (Logic, pure) holds the shared-module rule (a module included by several selected courses is charged once, to the course with the smallest
  discount for it; free if it is selected too or already owned) and the split of staff's price edits and order discount. A multi-item order
  records each enrollment's `AmountPaidVnd` from its item's `UnitPriceVnd`; staff-created grants use source `AdminGrant`.
- **Free courses:** a course whose list price is 0 (not one discounted to 0) is granted when the order is created: `OrderService.CreateAsync` adds it and calls `MarkPaidAsync(OrderPaidVia.Free)` inside `InTransactionAsync`, no staff, no transaction, `amount_vnd = 0` (`ck_orders_amount_non_negative`). Staff orders still need a total > 0; lessons priced 0 are still not for sale. Plan `docs/payments/plans/05-free-courses.md`.
- **Contact-order alert:** a new contact order (or a waiting order switched to `ContactChef`) posts to Discord through `IOrderNotifier` (`DiscordOrderNotifier`; `LoggingOrderNotifier` when `Notifications:Discord:WebhookUrl` is empty). Best effort: failures are Warnings (an Error would be re-posted to the same webhook by Dozzle) and never change the order result. Plan `docs/payments/plans/06-contact-order-discord.md`.
- **Two different secrets:** `Payment:SePay:SecretKey` (merchant Secret Key, signs the form) and `Payment:SePay:IpnSecret` (IPN tab, checked on the
  notification). Mixing them up makes SePay reject the form or us reject SePay. Neither is ever sent to the browser.
- **`SePayIpnParser` and `PaymentInstructions.Sign` are the only places that know SePay's field names and signing rule** (pinned by a test with a signature
  computed outside .NET). SePay's docs for the transaction object are incomplete: check a real notification ("Nhật ký IPN") before go-live.
- The receiving bank account lives in SePay's dashboard. Nothing here knows an account number.
- Anything that is not an exact match (under, over, late, duplicate, unknown) is stored and flagged for staff; only exact and over-payments pay an order
  automatically. Late payments are never granted on their own. A `TRANSACTION_VOID` is stored as Ignored: staff must revoke by hand if a paid order is voided.
- Expiry is lazy (`Order.EffectiveStatus`); there is no background job. Checkout is off until MerchantId, both secrets and `Web:PublicBaseUrl` are set,
  and then `GET /api/v1/checkout/config` says so.
- `make migrate` applies to the database in `appsettings.Development.json`, not to a `ConnectionStrings__ChefLanDb` env override:
  use `dotnet dotnet-ef database update ... --connection "<cs>"` to migrate a scratch database.
- Tests: `dotnet test tests/ChefLan.Logic.Tests`. They use in-memory fakes; the unique key and `xmin` races need a real Postgres.

## Videos: public id, playback endpoint

- `lesson_videos.public_id` (16 hex, generated by Postgres, partial unique) is the **only** video id the
  public site and API use. Never expose the integer `id` (sequential: enumerable) or the Bunny GUID /
  `external_id` (provider data). Admin responses carry both `id` and `publicId`.
- The public course outline (`GET /courses/{slug}`) carries **no playable links and no integer ids** for
  videos: just `publicId`, `isFree`, `freeTillSeconds`. A link is minted per play by
  `GET /api/v1/videos/{publicId}/playback` (`Cache-Control: no-store`), which answers 404 unless the video,
  its lesson and its course are all published, and 403 unless the video is free (full access comes with
  enrollments). `expiresAt` comes from `IVideoLinkResolver.LinkLifetime`.
- `freeTillSeconds` is enforced by the web watch page through Bunny's player.js; the API does not and
  cannot enforce it (see `docs/video-player/spec.md`).

## Lesson prices and access

Spec: `docs/lesson-access/spec.md`. `lessons.price_vnd` is optional (NULL = only sold inside the course).
Access has two tables: `enrollments` (whole course, includes every lesson) and `lesson_enrollments` (one lesson,
same shape and rules, period = the lesson's course's `access_duration_days`). To watch a non-free video a
customer needs an active, unexpired row in either, checked by `IEnrollmentRepository.HasAccessAsync` inside
`PlaybackService`; owners also lose the `freeTillSeconds` limit. Staff grant by hand through
`/api/v1/admins/enrollments` and `/lesson-enrollments` (no checkout exists). `ICustomerDirectory` is the
Courses domain's own port onto customers, so granting never reaches into `Logic.Customers`. A grant that is
still active is a 409; revoked or expired rows are reactivated.
**Add-on lessons:** `lessons.included_in_course = false` means the lesson is not part of the course price: a course
enrollment does not unlock it (only a `lesson_enrollments` row does), it requires a price, and it is excluded from
`lesson_count` / `total_duration_seconds`. Details in `docs/lesson-access/spec.md`.
`GET /api/v1/courses/{slug}/lessons/{lessonSlug}` is the public lesson page (outline, videos, prev/next); the
**recipe is returned only to a customer with access** (`recipesLocked` tells the page there is one), so the answer is
`Cache-Control: private, no-store`. Playback responses carry `lessonSlug` so old watch links can redirect there.
**Shared modules:** `courses.is_shared_module` marks a course other courses include. Only flagged courses can be included (409 `course.include_not_shared`, `course.shared_cannot_include`, `course.shared_in_use`); `GET /courses` hides them and `GET /api/v1/shared-modules` lists them. Spec: `docs/included-courses/spec.md`.
`GET /api/v1/me/catalog-state` (customer only, `no-store`) is what the website personalises the catalog with: `ownedCourseIds` (owned whole, directly or via a parent) and `prices` (published courses not owned whose price drops because of owned shared modules). The discount maths is `IncludeDiscounts.Apply`, shared with the course quote. Spec: `docs/my-catalog/spec.md`.
`GET /api/v1/me/courses` (customer only) is the library: published courses owned whole (`hasCourseAccess`, `courseExpiresAt`) or in part (`lessons`), active and unexpired only, newest grant first.

## Email

`IEmailSender` (Logic port) takes an `EmailMessage` (HTML + plain text + inline images referenced as `cid:`).
`SmtpEmailSender` (MailKit) is used whenever `Smtp:Host` is set, in **any** environment, so Gmail can be tested
locally with user-secrets; otherwise `LoggingEmailSender` logs the mail (the text body only in Development, since it
may carry a one-time link; elsewhere just a warning). Production uses Gmail with an app password (`deploy/README.md`,
"Email setup"). Failures throw `EmailSendException`; nothing is queued or retried. `System.Security.Cryptography.Pkcs`
is pinned in `Directory.Packages.props` because MimeKit pulls in a vulnerable version: keep the pin until MimeKit
references a fixed one.

## Customer invitations

Spec: `docs/customer-invitations/spec.md`. Staff create customers (`/api/v1/admins/customers`) and invite them
(`POST /admins/customers/{id}/invite`, or `sendInvite: true` on create). The invite is a one-time token: stored only
as a hash in `customers.invite_token_hash`, valid 7 days (`invite_expires_at`), replaced by every resend, cleared on
use and when staff change the email. The mail (`CustomerEmails`, embedded templates + inline logo under
`Infrastructure/Services/Email/Templates`) links to `{Web:PublicBaseUrl}/activate#token=...` — the token is in the
**fragment** so it never reaches access logs. The website calls `POST /api/v1/auth/invitations/inspect` and
`/accept`; accept sets the password, activates the account and returns the normal session. Both answer one code,
`customer.invite_invalid`, for unknown, used and expired tokens. The admin CSV import creates customers one row at a time through this same create flow with `sendInvite: true` (a duplicate email is 409 `customer.email_already_used`); there is no batch endpoint. The mail is sent before the token is saved, so a
failed send (`502 email.send_failed`) leaves the previous link working. Customer status (`Active`, `Invited`,
`InviteExpired`, `NotInvited`, `Inactive`) is derived in `CustomerMappings.StatusOf` and mirrored in
`CustomerRepository.ListAsync`; change both together.

## Monitoring

Spec: `docs/monitoring/`; setup: `deploy/README.md`, "Monitoring". `deploy/monitoring/` is its own compose project
(`cheflan-monitoring`, in `~/chef-lan-monitoring` on the VPS) so `deploy-api.sh`'s `--remove-orphans` never deletes it. Dozzle
watches `cheflan-api` and posts `Error`/`Fatal` entries (except EF Core and the request logger, which repeat the exception handler) to a Discord webhook; Netdata shows the host and nginx status classes.
Both bind `127.0.0.1` only; `https://monitor.bonbocon.com` (nginx basic auth, Netdata `/system/`, Dozzle `/logs/` with `DOZZLE_BASE=/logs`) or an SSH tunnel. The webhook URL is a credential in the VPS `.env` only: this repo is public.
An outside uptime check (`.github/workflows/uptime.yml`, every 5 min, state in an artifact) posts to the same Discord channel when a host goes down and when it is back; it probes `/api/v1/health` because `/health` is not public.
The API logs through Serilog, so JSON output is set by `Serilog__WriteTo__0__Args__formatter` in `docker-compose.prod.yml`
(`Logging__Console__*` has no effect); the alert reads Serilog's compact fields (`@l`, `@m`, `@x`).

## Slugs

`VietnameseSlugGenerator` uses an **explicit Vietnamese character map, not Unicode NFD**.
Under invariant globalization (no ICU — the default in some trimmed and Alpine container
images) `string.Normalize(FormD)` *silently* returns the composed string instead of
throwing, turning "Món Bắc" into `m-n-b-c`. This already happened once. Slugs are SEO URLs,
so a silent deployment-dependent corruption is the worst failure mode.

If you touch this class, verify in **both** modes:
`dotnet run` and `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 dotnet run`.

Note `đ`/`Đ` are distinct letters, not composed ones, so even working NFD never decomposes
them. Always generate slugs server-side; never trust client input; append `-2`, `-3` on
collision via `GenerateUnique`.

## Known gaps

- **Search is accent-sensitive `ILIKE`**, so typing `pho` does not match `Phở` — and
  Vietnamese users routinely type without accents. Postgres has no Vietnamese dictionary;
  the cheap fix is searching the already-unaccented `slug` column, or `unaccent` + GIN.
- **Video delivery is Bunny Stream, and it is only active when configured.** With
  `Video:Bunny` set, `BunnyVideoLinkResolver` mints a short-lived signed embed URL per
  request; without it, DI falls back to `PassthroughVideoLinkResolver`, which hands back
  the stored column — fine locally, **never safe in production**, because an unsigned URL
  is a permanent shareable link. Always go through `IVideoLinkResolver`; never return
  `Lesson.VideoUrl` straight from the column in a response.

  Bunny's embed token is `SHA256_HEX(TokenSecurityKey + videoId + expiresUnixSeconds)`,
  lowercase hex. It is **time**-bound, not viewer-bound — the formula has no customer
  field — so keep `TokenLifetimeSeconds` short and set a referer allowlist in the Bunny
  dashboard. Two distinct Bunny secrets exist and are easy to confuse:
  `TokenSecurityKey` signs playback, `ApiKey` is the `AccessKey` header for REST calls.
  Neither may reach the browser.

  A lesson marked `VideoProvider.Bunny` with no `VideoExternalId` resolves to `null`
  (fails closed) rather than falling back to `VideoUrl`, which would leak an unsigned link.

- **Course create/update also come as multipart/form-data** (`CourseFormRequest`) next to the JSON form:
  same fields, plus the thumbnail as `thumbnailUrl` **or** `thumbnailFile` (both = 400
  `course.thumbnail_conflict`); `categoryIds` is a repeated field. The form is validated *before* anything
  is uploaded, and an image whose course then fails to save (e.g. unknown category) is deleted again. A
  multipart PUT, like the JSON PUT, replaces the whole course: omit both thumbnail fields and the thumbnail
  is cleared. Replacing a thumbnail leaves the old image on Bunny (no cleanup). **Form values are parsed
  with the request culture**, so `Program.cs` pins it to invariant (`UseRequestLocalization`): without
  that, `1200000.50` was silently 120,000,050 on a vi-VN machine. Never remove it. nginx must allow a
  6 MB body on `/api/` for this.
- **Uploads go through this API, by decision** (`POST /api/v1/admins/uploads/images|videos`,
  images: `courses.manage` or `stock.catalog.manage`, policy `ImageUpload`; videos: `courses.manage`). **Images** take either the raw image as the request body (Postman: Body -> binary) or
  multipart with a `file` field; **videos** take multipart only. Images (JPEG/PNG/WebP input, 15 MB, validated by file *content*, never the
  client's name or type; SVG and HEIC refused) are **re-encoded to WebP on the server** (`IImageProcessor`, adapter `SkiaImageProcessor` in Infrastructure over SkiaSharp + `SkiaSharp.NativeAssets.Linux.NoDependencies`): EXIF orientation applied, longest side capped at 1920 px (never upscaled), quality 82, EXIF/GPS dropped, alpha kept, stored as `images/yyyy/MM/{guid}.webp`. They go to a public **Backblaze B2** bucket (S3-compatible API via AWSSDK.S3, same as wish-list; Bunny is video only) and the response is `{ url, width, height }` of the stored WebP. Images already stored are not converted. The course multipart path (`thumbnailFile`) converts too but stays limited to 6 MB by nginx/`MaxFormRequestBytes`.
  Videos are **streamed**: the controller reads the multipart body with `MultipartReader` (MVC's form
  binding is switched off for that action, or it would buffer the whole file) and forwards it to Bunny
  Stream as it arrives. Measured: a 381 MB upload raised API memory by ~12 MB and used no temp disk.
  Keep it that way: no `IFormFile`, no `ReadFormAsync`, no buffering on this path. The video's id
  (`videoId`) goes into a lesson video's `externalId`. A failed or aborted upload deletes the empty
  Bunny video it created. **Two things to watch on the VPS:** nginx must have
  `proxy_request_buffering off` on `/api/v1/admins/uploads/` (see `deploy/nginx/api.bonbocon.com`), or it
  spools the whole file to disk first; and Bunny's video `PUT` is sent with chunked transfer
  encoding (the docs do not say whether `Content-Length` is required). If Bunny ever rejects that,
  add a `size` form field and set the content length from it.
- **Only logic tests are automated.** `tests/ChefLan.Logic.Tests` (in-memory fakes) runs in CI and blocks the deploy.
  Nothing tests the HTTP layer or a real Postgres: cross-scheme rejection (customer token on `/admins/*`, staff token
  on `/me`, both 401), refresh-token replay and lockout were verified by hand with curl against a running API. They are
  the security boundary and deserve Testcontainers tests.
- **CI skips docs-only pushes.** Each repo's `deploy.yml` has a `paths-ignore` list (docs, `*.md`, `.claude/`, and here
  `deploy/nginx|backup|monitoring|sql`, the uptime check): a push that touches only those builds and deploys nothing.
  A new file the build or deploy needs must not fall under that list. Actions -> CI / Deploy -> Run workflow forces a deploy.
- **Rate limiting is per-process and in-memory** (`auth-login` 5/min, `auth-register` 3/min,
  `auth-refresh` 20/min, by IP and by submitted email; limits in `appsettings.json` under
  `RateLimiting`). Several replicas multiply the budget. Behind a proxy, set
  `ForwardedHeaders:KnownProxies` — without it `RemoteIpAddress` is the proxy and every
  client shares one IP bucket; never enable forwarded headers without restricting proxies.
- `POST /api/v1/admins/auth/change-password` clears `must_change_password` and revokes all
  of the user's refresh tokens (the caller included — they log in again). Nothing *enforces*
  the flag yet: a staff member with it set can still use every endpoint.
