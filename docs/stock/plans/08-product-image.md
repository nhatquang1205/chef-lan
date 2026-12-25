# Plan 8: stock products get an image

Why: at shift end sellers count dozens of products on a phone, and several have similar names. A photo next to each
product in the catalog, the product picker and the count forms makes them faster to recognise. Admin side:
`../chef-lan-admin/docs/plans/28-product-image.md`.

## Decisions (confirmed)

| | |
|---|---|
| Field | `stock.products.image_url`, optional, an absolute http(s) URL (max 1000), like `courses.categories.thumbnail_url` |
| Setting it | Upload a file through the existing image upload (converted to WebP, stored on B2) **or** paste a URL |
| Who may upload | `POST /api/v1/admins/uploads/images` accepts `courses.manage` **or** `stock.catalog.manage` (Admin always). Video upload stays `courses.manage` only. The stock container gets no storage secrets |
| Where shown | Admin only: catalog list and dialog, product picker, count rows (admin plan 28). Reports and session lines do not snapshot it |

## API contract

**Stock products** (`/api/v1/stock/products`, unchanged auth: `StockAccess` to read, `stock.catalog.manage` to write)

- `ProductRequest` gains `imageUrl: string | null`. PUT replaces the whole product, as for courses: `null`, empty or
  omitted = no image. Trimmed; whitespace only = null. Not http(s) or over 1000 characters = 400 (validation,
  field `ImageUrl`).
- `ProductResponse` gains `imageUrl: string | null` (always present). Every endpoint that returns `ProductResponse`
  (list, get, create, update) carries it.

**Image upload** (`POST /api/v1/admins/uploads/images`, courses API, unchanged request and response
`{ url, width, height }`): now allowed for staff holding `courses.manage` **or** `stock.catalog.manage`, and for Admin.
Anyone else 403, anonymous or a customer token 401. `POST /api/v1/admins/uploads/videos` unchanged (`courses.manage`).

## Build

1. `src/ChefLan.Domain/Stock/Entities/Product.cs`: `public string? ImageUrl { get; set; }`.
2. `src/ChefLan.DB/Configurations/Stock/ProductConfiguration.cs`: `HasMaxLength(1000)`, nullable. Migration
   `make stock-migration NAME=ProductImage`: one `ADD COLUMN image_url varchar(1000) NULL` (additive, safe to roll back).
   Check the generated SQL holds nothing else. Regenerate `artifacts/cheflan-stock.sql` only if the repo already
   commits it (check `git ls-files artifacts`).
3. Validation, shared rule: move `MustBeHttpUrl` out of `ChefLan.Logic/Courses/Validators/ContentValidators.cs` to
   `ChefLan.Logic/Abstractions/Validation/HttpUrlRules.cs` (it names no domain and two domains now need it; Logic.Stock
   must not use Logic.Courses). Keep it `internal`, keep its behaviour and message; update the Courses callers' using.
   `ProductRequestValidator`: `RuleFor(x => x.ImageUrl).MaximumLength(1000).MustBeHttpUrl();`.
4. `ProductContracts.cs`: `ProductRequest` gets `string? ImageUrl = null` **as the last parameter** (after
   `TrackStock`, so existing positional callers and tests keep compiling); `ProductResponse` gets `string? ImageUrl` at
   the end. Update the XML comment ("null or omitted ImageUrl = no image"). `ProductService.ApplyAsync`: set
   `product.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();`.
   `StockMappings.ToResponse(Product)`: pass it.
5. Upload permission (`ChefLan.Commons/Auth`):
   - `PermissionRequirement.cs`: add `AnyPermissionRequirement(IReadOnlyList<string> Codes)` and its handler, which
     succeeds when `HasStaffPermission` is true for any code (so Admin passes, customers never). Register the handler
     where `PermissionAuthorizationHandler` is registered.
   - `ChefLanPolicies.ImageUpload = "ImageUpload"`, built like the others: Internal scheme, authenticated,
     `act=Staff`, requirement `[CoursesManage, StockCatalogManage]`.
   - `AdminUploadsController`: keep `[Authorize(Policy = Permissions.CoursesManage)]` on the class; on `UploadImage`
     add `[Authorize(Policy = ChefLanPolicies.ImageUpload)]` **and** make the class policy not apply to it.
     ASP.NET combines class and action `[Authorize]` (both must pass), so move the class-level attribute onto the
     video action instead (or onto every action except images). After the change: images = ImageUpload, videos =
     CoursesManage, nothing open.
6. Docs: CLAUDE.md, uploads paragraph ("staff only" → images: `courses.manage` or `stock.catalog.manage`; videos:
   `courses.manage`) and the stock workflow notes (one line: products have an optional `image_url`, not snapshotted).
   `docs/stock/spec.md`: plans table row 8.
7. Tests:
   - `PermissionPolicyTests`: `ImageUpload` allows Admin, `courses.manage`, `stock.catalog.manage`; refuses staff with
     only `stock.shift.operate`, staff with none, and a customer principal.
   - `StockCatalogTests`: create with an image URL returns it trimmed; update with null clears it; whitespace = null;
     validator refuses `javascript:alert(1)`, `ftp://x`, a relative path and 1001 characters.

## Done when

- `make build`, `dotnet test tests/ChefLan.Logic.Tests` green.
- Local DB: `make stock-migrate`, then on the local stock API (5061) through curl with a local staff token:
  create a product with `imageUrl`, GET returns it, PUT without `imageUrl` clears it, `javascript:` is 400.
- Local courses API (5059): `POST /api/v1/admins/uploads/images` with a staff token holding only
  `stock.catalog.manage` is **not** 403 (use a tiny PNG; if B2 is not configured locally the call may fail later than
  authorization, which is fine: the point is it is not 403), with only `stock.shift.operate` is 403, and
  `POST .../videos` with only `stock.catalog.manage` is 403. Use only `@example.com` staff accounts, `Smtp__Host=` empty.

## Implementation notes

Implemented 2026-12-25 (not committed).

**Files**
- Domain/DB: `Product.ImageUrl`, `ProductConfiguration` (max 1000), migration `20261225073159_ProductImage`.
- Logic: new `Abstractions/Validation/HttpUrlRules.cs` (moved from `ContentValidators.cs`), `ProductContracts`,
  `ProductService`, `StockMappings`, `StockValidators`; usings in the two Courses validator files.
- Commons/Auth: `AnyPermissionRequirement` and handler, `ChefLanPolicies.ImageUpload`, its policy.
- `AdminUploadsController`: class-level policy is now `ImageUpload` (review change: the floor for every action, so a new action is never open); videos add `courses.manage` (AND-ed, and `courses.manage` meets `ImageUpload`). Images = `ImageUpload`, videos = `courses.manage`.
  A comment says a new action must name its own policy (there is no fallback policy).
- Tests: `PermissionPolicyTests`, `StockCatalogTests`. Docs: CLAUDE.md, `docs/stock/spec.md` (plan 8 done).

**Migration** (additive, safe to roll back). `artifacts/` is not committed, so no script was regenerated there.

```sql
ALTER TABLE stock.products ADD image_url character varying(1000);
```

**Deviations**: none.

**Verified**
- `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings, 0 errors. Logic tests: 198 passed.
- `make stock-migrate` on the local DB (:5432).
- Local APIs (5061, 5059) with `@example.com` staff: create trims `imageUrl`; get and list return it; PUT without it
  clears it; `javascript:` and 1010 characters are 400 on `ImageUrl`.
- `uploads/images`, raw and multipart: catalog-only staff and Admin 503 `upload.image_storage_not_configured` (past
  authorization), shift-operate-only 403, anonymous 401. `uploads/videos`: catalog-only and shift-only 403, anonymous
  401, Admin 400 `upload.not_multipart` (past authorization).
- Cleanup: test product deleted, both staff accounts deactivated (groups removed from them and deleted).

**Not verified**
- A successful upload: B2 was deliberately blanked for the run, so nothing was stored.
- A real customer token on the upload routes over HTTP (covered by the policy test only).
- Upload through the BFF.
