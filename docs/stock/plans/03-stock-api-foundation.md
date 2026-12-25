# Plan 3: stock API foundation (`ChefLan.Stock.API`, `StockDbContext`, products, product categories, shifts)

Why: the stock workflow (plan 4) needs its own API, schema and the catalog it counts: products, their categories and
the shifts of a day. This plan builds the empty API and that catalog. See [../spec.md](../spec.md).

## Decisions (confirmed)

| | |
|---|---|
| API | New `src/ChefLan.Stock.API` (local port 5061), on the same inner projects. Internal only: the admin reaches it through the BFF, which forwards `/api/v1/stock/**` **unchanged**, so every route starts with `/api/v1/stock/` |
| Data | `StockDbContext` in `ChefLan.DB`, schema `stock`, own migrations history table `stock.__ef_migrations_history`, same database and connection string (`ConnectionStrings:ChefLanDb`) |
| Auth | Staff (`Internal`) JWT only. The stock API must not need the customer signing key |
| Product | Name, code, unit, optional category, sale price (VND), optional shelf life in days, `trackStock` (default true, [plan 7](07-track-stock-flag.md)) |
| Unit | Free text per product (one unit per product, no conversion). The form suggests units already used |
| Code | Required and unique among live products. Left empty: generated as `SP000001`, `SP000002`, ... like KiotViet. Editable |
| Shifts | Name, start time, end time, all within one day (end after start, no overlap between live shifts). Every day has the same shifts, ordered by start time |
| Permissions | Writes need `stock.catalog.manage`. Reads need **any** `stock.*` permission (bakers and sellers need the lists to enter data); Admin always |

## Build

1. **Shared web plumbing** moves from `ChefLan.Courses.API/Infrastructure/` to `ChefLan.Commons/Web/` so both APIs
   use the same code:
   - `GlobalExceptionHandler`
   - `ResultToActionResultExtensions`
   - `ValidationFilter`
   - the OpenAPI setup

   Commons gets the FluentValidation package (no project reference). Keep behaviour byte-for-byte: same status codes,
   ProblemDetails shape and `code` extension. Rate limiting and forwarded headers stay in the Courses API, since the
   stock API has no login and no IP logic.
2. **Auth**: in `AuthServiceCollectionExtensions`, add `AddChefLanStaffAuth(configuration)`.
   - It registers only the `Internal` bearer scheme, as the default, with the same validation as today.
   - `AddChefLanAuth` calls it, so the Courses API is unchanged.
   - The stock API calls `AddChefLanStaffAuth` plus `AddChefLanAuthorization` (the customer policies exist but are never used there).
   - Add policy `ChefLanPolicies.StockAccess`: Internal scheme, `act=Staff`, and a requirement met by Admin or any
     `perm` claim starting with `stock.`. Unit-test it next to the permission handler tests.
   - `UseChefLanCurrentUser` must work with only the Internal scheme registered.
3. **Domain** `ChefLan.Domain/Stock/Entities/`:
   - `ProductCategory` (`AuditableSoftDeletableEntity`: Name, SortOrder)
   - `Product` (Code, Name, Unit, `long? CategoryId`, `decimal SalePriceVnd`, `int? ShelfLifeDays`)
   - `Shift` (Name, `TimeOnly StartTime`, `TimeOnly EndTime`)

   All soft-deletable (plan 4 rows will point at them).
4. **DB** `ChefLan.DB`:
   - Schema constant `ChefLanSchemas.Stock = "stock"`.
   - `Contexts/StockDbContext.cs` plus a design-time factory like `CoursesDbContextFactory`.
   - Configurations in `Configurations/Stock/`, one per entity, `ToTable(..., "stock")`:
     - `product_categories`: partial unique on `name` where not deleted.
     - `products`: partial unique on `code` where not deleted; `sale_price_vnd numeric(12,0)` with check >= 0; `shelf_life_days` check > 0; FK `category_id` -> `product_categories`, restrict.
     - `shifts`: `start_time`/`end_time` as `time`, check `end_time > start_time`, partial unique on `name`.
   - Sequence `stock.product_code_seq` for generated codes.
   - `AddStockDataAccess(configuration, environment)` in `DependencyInjection/`: the same interceptors, snake_case,
     retry, sensitive logging in Development; history table in schema `stock`.
   - First migration `StockInitial` in `Migrations/Stock/`.

   The courses context is untouched, and no FK leaves `stock`.
5. **Makefile**: `stock-migration NAME=...`, `stock-migrate`, `stock-migration-remove`, `stock-script` (to
   `artifacts/cheflan-stock.sql`), with startup project `src/ChefLan.Stock.API`. `reset` also applies the stock
   migrations. `make help` lists them.
6. **Logic** `ChefLan.Logic/Stock/`:
   - Folder per the usual layout: Contracts, Interfaces (ports), Services, Validators, Mapping, Errors.
   - `StockModule.AddStockModule()`: public static, services internal.
   - **Not** added to `AddChefLanLogic()`: the Courses API does not register stock, and the stock API calls
     `AddStockModule()` instead of `AddChefLanLogic()`. Identity, customers and courses services would need
     repositories that the stock API does not register.
   - Rules (in the services, tested):
     - **Code:** trimmed, upper-cased, `[A-Z0-9._-]{1,40}`. Empty means generate `SP` + 6 digits from the sequence,
       skipping values already used by a live product. A duplicate gives 409 `stock.product_code_taken`.
     - **Category:** an unknown or deleted `categoryId` gives 400 `stock.unknown_category`. Deleting a category still
       used by a live product gives 409 `stock.category_in_use`.
     - **Price:** `Vnd.IsValid`, >= 0.
     - **Unit:** trimmed, 1-30 chars. **Name:** 1-200 chars. A duplicate category name gives 409 `stock.category_name_taken`.
     - **Shift:** `end > start`, no overlap with another live shift (409 `stock.shift_overlap`), name unique (409 `stock.shift_name_taken`).
7. **Infrastructure**:
   - Repositories in `Repositories/Stock/`.
   - `UnitOfWork` becomes generic over the context (`UnitOfWork<TContext>`), behaviour unchanged (`xmin`/unique
     violation gives `ConflictException`, `InTransactionAsync`). The Courses API binds it to `CoursesDbContext`.
   - New public `AddStockInfrastructure(configuration, environment)`: calls `AddStockDataAccess`, registers the stock
     repositories and binds `IUnitOfWork` to `UnitOfWork<StockDbContext>`. No email, storage or video services.
   - Product name/code search uses the existing escaped ILIKE helper.
8. **`ChefLan.Stock.API`**:
   - `Program.cs` mirrors the Courses API: the `appsettings.Local.json` source, Serilog, invariant request culture,
     the exception handler, JSON enums as strings (MVC and minimal API), OpenAPI and Scalar in Development, the
     current-user middleware after `UseAuthorization`, and `/health` with the Postgres check.
   - No CORS: only the BFF calls it. Add it to `ChefLan.slnx`.
   - User-secrets: same `UserSecretsId` as the Courses API, so `Jwt:Internal:SigningKey` is shared locally. Say so in
     a comment.
   - `launchSettings.json` with port 5061; `appsettings.Development.json` with the local connection string.
   - Controllers in `Controllers/` (no `Admin/` folder: everything here is staff):

| Method | Route | Policy | Body / result |
|---|---|---|---|
| GET | `/api/v1/stock/product-categories` | `StockAccess` | `[ProductCategoryResponse]`, by sortOrder then name |
| POST | `/api/v1/stock/product-categories` | `stock.catalog.manage` | `{ name, sortOrder }` -> 201 |
| PUT | `/api/v1/stock/product-categories/{id}` | `stock.catalog.manage` | `{ name, sortOrder }` -> 200 |
| DELETE | `/api/v1/stock/product-categories/{id}` | `stock.catalog.manage` | 204 / 409 `stock.category_in_use` |
| GET | `/api/v1/stock/products?q=&categoryId=&trackStock=` | `StockAccess` | `[ProductResponse]`, not paged (a shop has a few hundred at most), by category sortOrder, category name, product name; uncategorised last |
| GET | `/api/v1/stock/products/{id}` | `StockAccess` | `ProductResponse` |
| POST | `/api/v1/stock/products` | `stock.catalog.manage` | `{ code?, name, unit, categoryId?, salePriceVnd, shelfLifeDays?, trackStock? }` -> 201 |
| PUT | `/api/v1/stock/products/{id}` | `stock.catalog.manage` | same body (code empty = keep the current one) -> 200 |
| DELETE | `/api/v1/stock/products/{id}` | `stock.catalog.manage` | 204 (soft) |
| GET | `/api/v1/stock/products/units` | `StockAccess` | `string[]`: distinct units of live products, for the form's suggestions |
| GET | `/api/v1/stock/shifts` | `StockAccess` | `[ShiftResponse]`, by start time |
| POST | `/api/v1/stock/shifts` | `stock.catalog.manage` | `{ name, startTime, endTime }` (`"HH:mm"`) -> 201 |
| PUT | `/api/v1/stock/shifts/{id}` | `stock.catalog.manage` | same -> 200 |
| DELETE | `/api/v1/stock/shifts/{id}` | `stock.catalog.manage` | 204 (soft) |

   Responses:
   - `ProductCategoryResponse { id, name, sortOrder, productCount }`
   - `ProductResponse { id, code, name, unit, category: { id, name } | null, salePriceVnd, shelfLifeDays, trackStock }`
   - `ShiftResponse { id, name, startTime, endTime }` (times as `"HH:mm"`)

9. **Tests** `tests/ChefLan.Logic.Tests` (fakes):
   - code normalisation and generation (skips taken codes);
   - duplicate code, name and category;
   - category in use;
   - shift end-before-start and overlap (touching ends such as 06:00-14:00 and 14:00-22:00 are allowed);
   - the `StockAccess` handler.
10. **Docs**:
    - CLAUDE.md:
      - Architecture: the second API, `StockDbContext` and schema `stock`; `AddStockModule`/`AddStockInfrastructure`
        instead of the all-in-one entry points.
      - Commands: the stock make targets.
      - The shared web plumbing now in `Commons/Web`.
    - Tick plan 3 in `../spec.md`.
    - Note for plan 4: deleted products and shifts are hidden by query filters, so history rows must snapshot the name
      they need, or read with `IgnoreQueryFilters`.

## API contract (for plan 8, the admin stock screens)

- All calls go through the BFF (same origin, cookie). JSON, `salePriceVnd` an integer, times `"HH:mm"` local shop time.
- `403` = signed in without the permission. Reads work with any stock permission, writes need `stock.catalog.manage`.
- Validation errors are 400 `ValidationProblemDetails` (field errors); rule errors carry `code` as listed above.
- A deleted product, category or shift disappears from every list. Its code or name can be used again.

## Done when

- `dotnet build ChefLan.slnx -c Release -warnaserror` and `dotnet test` pass.
- `make stock-migrate` and `make migrate` both apply on the local database. `make stock-script` produces idempotent SQL
  that only creates schema `stock` objects.
- The courses API behaves as before: the logic tests pass, and a quick curl of an admin endpoint and of a validation
  error shows the same status and body shape.
- Run the courses API, the BFF and the stock API locally (`Smtp__Host=` empty), then curl through the BFF with a cookie
  jar and `Origin: http://localhost:5173`:
  - As Admin: create a category, a product with and without a code (gets `SP000001`), and two shifts.
  - Overlapping shift gives 409; duplicate code gives 409; deleting a used category gives 409.
  - As a staff account with only `stock.production.write`: GET products 200, POST product 403.
  - As a staff account with only `courses.manage`: GET products 403.
- Calling the stock API directly without a token gives 401.
- Implementation notes added here.

## Implementation notes

**Built as planned.** Migration `StockInitial` (`Migrations/Stock/`): additive only (new schema `stock`), so it is
backwards-compatible. The courses context has no pending model changes.

**Differences and additions**

- `ConflictException` moved from `ChefLan.Logic/Abstractions` to `ChefLan.Commons/Results`: the moved
  `GlobalExceptionHandler` catches it and Commons may not reference Logic.
- Commons also got the `Microsoft.AspNetCore.OpenApi` package, needed for the OpenAPI setup. `AddChefLanOpenApi` now takes
  title, description and bearer schemes; the Courses API passes the same texts as before.
- `CoursesDbContext` now excludes the `Configurations.Stock` namespace from its assembly scan.
- Field formats (code pattern, lengths, price, shelf life, `HH:mm`, end after start) are FluentValidation validators
  (400 `ValidationProblemDetails`, no `code`), as elsewhere. Services hold the rules that need data, plus code
  normalisation and generation. End before start therefore has no `stock.*` code.
- Choices the plan did not state: not-found codes `stock.category_not_found`, `stock.product_not_found`,
  `stock.shift_not_found`; category and shift names 1-200 like product names, `sortOrder` >= 0; category and shift
  name uniqueness is case-sensitive, as the partial indexes are.
- Catalog ordering is `Logic/Stock/Queries/ProductQueryExtensions.InCatalogOrder` (business ordering lives in Logic).

**Verified** (2026-12-24, local database)

- `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings. Tests: 154 logic, 40 BFF, all pass.
- `make stock-migrate` applied, `make migrate` had nothing pending; the `make stock-script` output touches only `stock`
  and runs a second time without error.
- Courses API before and after: OpenAPI document and health, 401, list, FluentValidation 400, model-binding 400, rule 404
  and unknown route responses identical.
- Through the BFF: the whole list under "Done when", plus delete-then-reuse of a code and names, LIKE metacharacters in
  `q`, and parallel creates (both 409 paths). Direct call without a token: 401. The stock API starts with an empty
  customer signing key. Test accounts and stock rows were removed and the code sequence restarted.

**Not verified / left open**

- Nothing was run against a deployed environment; Docker image, compose, nginx and the stock SQL in CI are plan 5.
- Shift overlap is checked in the service only: two simultaneous requests with different names could both be saved.
  Likewise a category deleted in the same instant a product is put in it. Both need two admins acting at once.

**For plan 4**: deleted products and shifts are hidden by query filters, so history rows must snapshot the name they
need, or read with `IgnoreQueryFilters`.
