# Plan 9: import products from a KiotViet export (.xlsx)

Why: the shop's products already live in KiotViet (243 items: the bakery and the whole restaurant menu). Typing them
again is slow and error-prone, and the later sales sync (a separate plan) matches KiotViet invoice lines to our products
by KiotViet's item code. Admin side: `../chef-lan-admin/docs/plans/29-kiotviet-product-import.md`.

## Decisions (confirmed)

| | |
|---|---|
| Source | KiotViet's product export (.xlsx), uploaded in the admin; parsed in the **backend** |
| Flow | Upload -> **preview** (nothing written) -> apply (the same file again + the ticked groups) |
| Rows | **All** rows of the file are imported (restaurant dishes too) |
| Match key | New column `products.kiotviet_code` = KiotViet "Item code". Our own `code` stays ours |
| Our code | = the KiotViet code when no live product uses it, else generated (`SP000001`, the existing sequence) |
| Unit | `cái` for every new product (the export's Unit column is empty) |
| Category | KiotViet "Dish Group" -> our category with that name (case-insensitive, trimmed), created if missing |
| Stock tracking | The preview lists the file's groups with a "Quản lý tồn" checkbox; new products of ticked groups get `track_stock = true`, others false. The ticks are **remembered per category** (`track_stock_on_import`) and pre-ticked next time. Existing products keep their switch. First import: the user ticks Breakfast, Bánh ngọt, Bánh mặn, Bánh mì, Croissant |
| Re-import | A product matched by KiotViet code gets **name, category and sale price** from the file; image, unit, shelf life, track_stock and our code are kept |
| Deleted products | Ignored: a KiotViet code whose only product was deleted is **created again** |
| Not in the file | Left alone; the preview lists them ("Không có trong file") |

## API contract

Both endpoints: stock API, `stock.catalog.manage` (plus the controller's `StockAccess`), `multipart/form-data`, field
`file` = the .xlsx, at most 5 MB and 5000 data rows. Through the BFF as usual (`/api/v1/stock/**`).

**Columns read** (first sheet, header row 1, matched trimmed and case-insensitive; other columns ignored):
`Item code`, `Dish name`, `Dish Group (3 Levels)`, `Selling price`. These are the names of an export made with KiotViet in
English; a Vietnamese-language export is not supported yet (it fails with the missing-columns error, which names the
expected headers).

### `POST /api/v1/stock/products/import/preview`

200:

```json
{
  "counts": { "create": 240, "update": 2, "unchanged": 0, "error": 1 },
  "groups": [ { "name": "Bánh ngọt", "rowCount": 70, "categoryId": 3, "trackStock": true } ],
  "rows": [
    {
      "rowNumber": 2,
      "kiotVietCode": "SP000034",
      "name": "Vegan panini",
      "group": "Breakfast",
      "salePriceVnd": 172800,
      "action": "Create",
      "productId": null,
      "code": "SP000034",
      "changes": [],
      "error": null
    }
  ],
  "notInFile": [ { "productId": 9, "code": "SP000301", "name": "Old cake", "kiotVietCode": "SP000301" } ]
}
```

- `rowNumber` is the spreadsheet row (header = 1). `group` is null when the cell is empty (no category).
- `action`: `Create` (no live product has this KiotViet code), `Update` (one does and name, category or price differ),
  `Unchanged`, `Error` (the row is skipped on apply).
- `code`: our code the new product will get (`Create`; a preview, the apply may generate a different number if one was
  taken meanwhile) or has (`Update`/`Unchanged`). `productId`: the matched product, null for `Create`/`Error`.
- `changes`: for `Update`, any of `"name"`, `"category"`, `"salePrice"`.
- `error` (only for `Error`), one of: `missing_code`, `invalid_code` (not 1-40 of A-Z 0-9 . _ - after trim and
  upper-casing), `duplicate_code` (the same KiotViet code on several rows: all of them), `missing_name`,
  `name_too_long` (> 200), `group_too_long` (> 200), `invalid_price` (empty, not a number, negative, a fraction, or
  >= 1,000,000,000,000).
- `groups`: every distinct non-empty group of the valid rows, in first-appearance order. `categoryId` null = it will be
  created. `trackStock` = the category's remembered `track_stock_on_import`, false for a new one.
- `notInFile`: live products with a KiotViet code that the file does not contain.

### `POST /api/v1/stock/products/import`

Fields: `file` (same rules) and `trackedGroups` (repeated, group names, matched like categories; unknown names are
ignored). The server recomputes the preview from the file (stateless: nothing is kept between the two calls) and applies
it in **one transaction**:

1. Creates the missing categories (sort order after the current last, in first-appearance order).
2. Sets `track_stock_on_import` of every category that appears in the file: true if its group is in `trackedGroups`,
   else false. Categories not in the file are untouched.
3. `Create` rows: new product, `kiotviet_code`, name, category, sale price, unit `cái`, no shelf life, no image,
   `track_stock` = its group is ticked (no group = false), code as above.
4. `Update` rows: name, category, sale price only.
5. `Unchanged` and `Error` rows: nothing.

200: `{ "created": 240, "updated": 2, "unchanged": 0, "errors": 1, "categoriesCreated": 21 }`.

**Errors (both endpoints)**: 400 `stock.import_no_file` (no `file` field), `stock.import_too_large` (> 5 MB or > 5000
rows), `stock.import_invalid_file` (not a readable .xlsx), `stock.import_missing_columns` (detail names the missing
headers). A unique-index race (someone created the same code meanwhile) is the usual 409.

**Product response**: `ProductResponse` gains `kiotVietCode: string | null` (always present). `ProductRequest` does
not take it: only the import sets it, and a PUT leaves it unchanged.

## Build

1. Domain: `Product.KiotVietCode` (`string?`), `ProductCategory.TrackStockOnImport` (`bool`).
2. DB: `kiotviet_code varchar(40)` nullable, partial unique index `uq_products_kiotviet_code` on `kiotviet_code`
   `WHERE is_deleted = false AND kiotviet_code IS NOT NULL`; `product_categories.track_stock_on_import boolean NOT NULL
   DEFAULT false`. Migration `make stock-migration NAME=KiotVietImport`, additive only (check the SQL).
3. Reading the file is an adapter: a port in `ChefLan.Logic/Stock/Interfaces` (e.g. `ISpreadsheetReader`: bytes ->
   header row + data rows of cell strings, or a failure for an unreadable file) implemented in
   `ChefLan.Infrastructure` with an Excel library added through `Directory.Packages.props` (MiniExcel or ClosedXML:
   pick a maintained, permissively licensed one with no known vulnerability, say which in the notes). Read cell values
   as the file stores them (numbers as numbers, then format with the invariant culture: never the server culture).
   Logic must not reference the library. Register it in `AddStockInfrastructure`.
4. Logic: a pure planner (`KiotVietImport` or similar, in `ChefLan.Logic/Stock/`) that takes the parsed rows, the live
   products with a KiotViet code, the categories and the codes in use, and returns the preview; the service
   (`IProductImportService`) uses it for both calls and applies the plan through `IUnitOfWork.InTransactionAsync`. Our
   code for a `Create` row: the KiotViet code if no live product has it as `code` (and no earlier row of this import took
   it), else `GenerateCodeAsync`'s rule. Repository additions as needed (live products with a KiotViet code, by code;
   categories by name); no `IQueryable` in ports.
5. API: `ProductImportController` (or actions on `ProductsController`) under `api/v1/stock/products/import`,
   `[Authorize(Policy = Permissions.StockCatalogManage)]` on both, `[RequestSizeLimit]` about 6 MB, read the `file` part
   into memory (5 MB cap), no `IFormFile` buffering beyond that limit. Map the errors above.
6. `StockMappings`: `kiotVietCode` in `ProductResponse`. Product create/update keep `KiotVietCode` unchanged.
7. Docs: CLAUDE.md stock notes (the import, `kiotviet_code` as the match key for the coming sales sync,
   `track_stock_on_import`), `docs/stock/spec.md` row 9.
8. Tests (`tests/ChefLan.Logic.Tests`, a fake reader):
   - Create / Update (each changed field) / Unchanged; `changes` lists exactly the changed fields.
   - Every error code, including a duplicate code on two rows (both errors) and a price of `12000.5`.
   - Our code = KiotViet code when free; generated when a live product already uses it as `code`.
   - A deleted product with the same KiotViet code -> `Create`.
   - Groups: first-appearance order, existing vs new category, remembered `trackStock`; apply creates each category
     once, sets `track_stock_on_import` for categories in the file only, and new products' `track_stock` follows the
     ticks; existing products keep theirs.
   - `notInFile` lists live products with a KiotViet code absent from the file, never deleted ones.
   - Missing columns error names them.

## Done when

- `make build`, `dotnet test tests/ChefLan.Logic.Tests` green.
- Local DB, local stock API (5061), a local `@example.com` staff account with `stock.catalog.manage`:
  - preview and apply with the real export at
    `/private/tmp/claude-501/s/885190637038/scratchpad/kv-export/products.xlsx` (product data only; do not copy it into
    the repo): 243 rows, 22 groups; tick the five groups above; check counts, categories, `track_stock` of a few
    products, codes;
  - apply again: everything `Unchanged`; change a name in a copy of the file (in your scratch folder): one `Update`;
  - a non-xlsx file, a file without `Item code`, and a 6 MB file give the errors above;
  - a staff account with only `stock.shift.operate` gets 403.
- Clean up the local data the test created (delete the imported products and categories, or do the run on a throwaway
  local database and drop it).

## Implementation notes

Implemented 2026-12-25, not committed.

**Files**
- Domain: `Product.KiotVietCode`, `ProductCategory.TrackStockOnImport`.
- DB: the two configurations; migration `Migrations/Stock/20261225082950_KiotVietImport`.
- Logic (`Stock/`): `Services/KiotVietImport.cs` (pure planner), `Services/ProductImportService.cs`,
  `Interfaces/ISpreadsheetReader.cs`, `Contracts/ProductImportContracts.cs`; additions to the two repository ports,
  `IStockServices`, `StockErrors`, `StockMappings`, `ProductResponse`, `StockModule`.
- Infrastructure: `Services/Spreadsheets/MiniExcelSpreadsheetReader.cs`, the repository additions, registration.
- API: `ChefLan.Stock.API/Controllers/ProductImportController.cs`.
- Tests: `KiotVietImportTests.cs`, fake additions in `StockCatalogTests.cs`.

**Library:** MiniExcel 1.47.1 (Apache-2.0, no dependencies, released 2026-11; no vulnerability in
`dotnet list package --vulnerable --include-transitive`). The 2.x line is a recent restructure, so 1.x was kept.

**Migration SQL** (additive, backwards-compatible; from the EF operations)

```sql
ALTER TABLE stock.products ADD kiotviet_code character varying(40);
ALTER TABLE stock.product_categories ADD track_stock_on_import boolean NOT NULL DEFAULT FALSE;
CREATE UNIQUE INDEX uq_products_kiotviet_code ON stock.products (kiotviet_code)
    WHERE is_deleted = false AND kiotviet_code IS NOT NULL;
```

**Differences and details**
- A generated code also steps over the KiotViet codes that other new rows of the same file are about to take, not only
  codes already in use. The preview reads the sequence without consuming it.
- On `Error` rows `kiotVietCode`, `name` and `salePriceVnd` are null when the value is missing or unusable, and `code`,
  `productId` are null.
- Blank rows are ignored and do not count towards the 5000.
- The request limit is 7 MB, so that a file just over 5 MB is read and gets `stock.import_too_large`.
- The actions take no parameters (otherwise MVC reads the form first and answers with its own error), so OpenAPI does
  not describe the `file` / `trackedGroups` fields.
- A body that is not multipart is `stock.import_no_file`.

**Verified**
- `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings. `dotnet test tests/ChefLan.Logic.Tests`: 213 passed.
- Throwaway local database `cheflan_plan9` (dropped afterwards), Courses API 5059 and Stock API 5061, `@example.com`
  staff, real export: preview 243 create / 22 groups, nothing written; apply 243 products, 22 categories, unit `cái`,
  all codes = KiotViet codes, the five ticked groups (110 products) tracked and no others; again 243 unchanged with the
  five pre-ticked; renamed copy 1 update; a PUT kept `kiotVietCode`; a deleted product came back as `SP000001` while a
  hand-made product held its KiotViet code. Text file and plain zip: `import_invalid_file`; renamed header:
  `import_missing_columns`; 6 MB and 10 MB: `import_too_large`; no file: `import_no_file`; seller 403, anonymous 401.

**Not verified:** through the BFF and nginx (admin `deploy/nginx.conf` shows `client_max_body_size 6m`, enough for
5 MB); a Vietnamese-language export (unsupported by decision); two concurrent applies.
