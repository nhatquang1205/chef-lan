# Plan 13: import ticks apply to existing products; fix tracked data; only Admin deletes a shift

Why: the KiotViet import (plan 9) applies the "Quản lý tồn" ticks to products it **creates** only. Products that already
existed when the groups were ticked stayed untracked, so the five bakery groups are not tracked as the owner expects.
Separately, the owner wants deleting a shift (Ca làm) to be an Admin-only action (the admin screen gets the button in
admin plan 34).

## Decisions (confirmed)

| | |
|---|---|
| Data fix | A migration sets `track_stock = true` for every non-deleted product whose category is Breakfast, Bánh ngọt, Croissant, Bánh mì or Bánh mặn, and `track_stock_on_import = true` on those five categories. Products in other categories are **not touched**. |
| Import rule | On apply, every product matched by a row of the file whose group is ticked gets `track_stock = true`, every one whose group is not ticked gets `false`, new or existing. Products not in the file are still left alone. A row with no group keeps its tracking. |
| Preview | Shows how tracking would change, so the owner sees it before applying (admin plan 34). |
| Shift delete | `DELETE /api/v1/stock/shifts/{id}` requires role **Admin** (it is `stock.catalog.manage` today). Create and edit stay `stock.catalog.manage`. Delete stays a soft delete; past sessions keep their shift name snapshot. |

## API contract

- `POST /api/v1/stock/products/import/preview`: each row (`ProductImportRow`) gains `trackStock: boolean | null`, the
  matched product's **current** tracking (`null` for a row that would create a product, or an error row). The admin
  compares it with the ticks to show what will change. Nothing else changes.
- `POST /api/v1/stock/products/import`: same request. A matched product whose only difference is tracking counts in
  `updated` (it is no longer `unchanged`).
- `DELETE /api/v1/stock/shifts/{id}`: 403 for a non-Admin (even with `stock.catalog.manage`); otherwise as today
  (204, 404 `stock.shift_not_found`).

## Build

1. **Migration** `make stock-migration NAME=TrackBakeryGroups`, data only (`migrationBuilder.Sql`), idempotent:
   ```sql
   UPDATE stock.product_categories SET track_stock_on_import = true
    WHERE is_deleted = false AND normalize(name, NFC) IN (normalize('Breakfast', NFC), normalize('Bánh ngọt', NFC),
          normalize('Croissant', NFC), normalize('Bánh mì', NFC), normalize('Bánh mặn', NFC));
   UPDATE stock.products p SET track_stock = true
     FROM stock.product_categories c
    WHERE p.category_id = c.id AND p.is_deleted = false AND c.is_deleted = false AND p.track_stock = false
      AND normalize(c.name, NFC) IN (... same five ...);
   ```
   Check the real column names in the model (`track_stock`, `track_stock_on_import`, `category_id`). Write the
   Vietnamese names in the C# file as NFC (they are in the KiotViet export as NFC; `normalize` guards either way).
   Matching should be case-sensitive like the import's group matching? Use the same comparison the import uses
   (`KiotVietImport.Names`); if that is case-insensitive, compare `lower(...)` too. `Down` does nothing (comment why:
   the previous values are not known). Check `make stock-script` shows the two UPDATEs.
2. **Import** (`ProductImportService.WriteAsync`, plus `KiotVietImport` / contracts as needed):
   - For rows with action Update **and Unchanged** that have a group: set `TrackStock = tracked.Contains(group)`.
     An Unchanged row whose tracking changes is written and counted as updated in `ProductImportResult`.
   - Preview rows carry `TrackStock` (current value of the matched product).
   - New products: unchanged rule (ticked group -> tracked).
3. **Shift delete**: `ShiftsController` delete action `[Authorize(Policy = ChefLanPolicies.AdminOnly)]` (check that
   `AdminOnly` uses the Internal scheme like the other staff policies; class-level `StockAccess` still applies, AND-ed).
4. **Tests** (`KiotVietImportTests` / import service tests, `PermissionPolicyTests` or the nearest place for the policy):
   - re-import with a group ticked turns an existing untracked product on; unticked turns it off; a row without a
     group keeps its value; products not in the file untouched; a tracking-only change is counted as updated;
   - preview rows carry the current `trackStock`;
   - the delete action requires `AdminOnly` (attribute check, as other policy tests do, if that pattern exists).
5. **Docs**: spec row 13; CLAUDE.md stock bullet on the import: "ticks apply to new products only" becomes "ticks set
   tracking on every product of the file's groups, new or existing"; the shift delete rule.

## Done when

- `make build` clean; `dotnet test tests/ChefLan.Logic.Tests` green.
- `make stock-migrate` locally: the local DB has the 5 categories from the real export; afterwards every product in
  them is tracked (SQL count before/after), others unchanged.
- Local stock API (`KiotViet__Enabled=false`), with the real export at a path the main session gives you or a small
  .xlsx you build: preview shows `trackStock`; apply with one group unticked turns its products off and reports them
  as updated; apply again with the five ticked turns them back on. A staff token with `stock.catalog.manage` but role
  Staff gets 403 on `DELETE /shifts/{id}`, Admin 204 (on a shift you create for the test, then gone).

## Implementation notes

Implemented 2026-12-26, not committed.

**Files**
- Migration `Migrations/Stock/20261226101221_TrackBakeryGroups` (data only, no schema or model change).
- Logic (`Stock/`): `Contracts/ProductImportContracts.cs` (`ProductImportRow.TrackStock`), `Services/KiotVietImport.cs`,
  `Services/ProductImportService.cs`.
- API: `ChefLan.Stock.API/Controllers/ShiftsController.cs` (delete is `ChefLanPolicies.AdminOnly`).
- Tests: `KiotVietImportTests.cs`, `PermissionPolicyTests.cs`. CLAUDE.md, `docs/stock/spec.md`.

**Differences and details**
- The migration matches names with `lower(btrim(normalize(name, NFC)))`: the import matches trimmed and ignoring case.
- `Down` is empty. The migration is backwards-compatible (data only).
- No attribute check for the delete action: no such pattern exists and the test project does not reference the stock API.
  `PermissionPolicyTests` covers the `AdminOnly` policy, and curl-style calls cover the action. Its test principal now
  sets the role claim type as the bearer setup does (`RequireRole` saw no role before).
- The existing test that asserted "ticks apply to new products only" now asserts the new rule.
- The import sets tracking on a matched product even when the tick is off: applying with nothing ticked untracks every
  product of the file that has a group. The preview's `trackStock` is what lets the admin warn about this.

**Verified**
- `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings. `dotnet test tests/ChefLan.Logic.Tests`: 281 passed.
- `make stock-script` contains the two UPDATEs.
- Local DB: all 110 products of the five groups were already tracked, so they were switched off (and the five ticks
  cleared) by SQL first. `make stock-migrate`: 0 -> 110 tracked, the five categories ticked; every other product row
  (`track_stock`, `updated_at`), including the deleted ones, unchanged.
- Local stock API (`KiotViet__Enabled=false`, log says the sync is off), real export: preview 243 unchanged with
  `trackStock`; apply without Croissant 7 updated, preview shows those 7 off; apply with five 7 updated; again 243
  unchanged. End state: 110 of 110 tracked, 0 of 133 others, 245 products (243 live), 55 counted invoices.
- Shift delete with a temporary `stock.catalog.manage` staff account: create and edit allowed, delete 403; anonymous
  401; Admin 204, then 404. The temporary accounts are deactivated and soft-deleted, their groups and the test shift
  deleted (soft).

**Not verified:** through the BFF; the migration against production data.
