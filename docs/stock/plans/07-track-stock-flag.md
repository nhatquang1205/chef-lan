# Plan 7: products that are not stock-tracked (`track_stock`)

Why: some products are sold but their stock is not worth tracking (no batches, no counts). The user wants a per-product
switch "Quản lý số lượng tồn". Sales for untracked products may be recorded later (from KiotViet, or if this system
replaces it), so the product stays in the catalog; for now it is simply left out of the stock workflow. See
[../spec.md](../spec.md), [plan 3](03-stock-api-foundation.md) and [plan 4](04-stock-workflow.md).

## Decisions (confirmed)

| | |
|---|---|
| Field | `products.track_stock boolean not null default true`. New and existing products are tracked |
| Untracked | Stays in the catalog. Cannot be used in **new** stock entries: batch create/update, take-over counts, close lines and waste answer 400 `stock.product_not_tracked` |
| Sales of untracked products | **Later** (KiotViet or a later sales report). Nothing in this plan records them |
| Filter | `GET /api/v1/stock/products?trackStock=true\|false` (omitted = all). The baker, take-over and close forms ask for `trackStock=true` |

## Build

1. **Domain/DB**: `Product.TrackStock` (bool, default true in the configuration, `HasDefaultValue(true)`); migration
   `make stock-migration NAME=ProductTrackStock`: one `ADD COLUMN ... NOT NULL DEFAULT true`. Additive.
2. **Contracts**: `ProductRequest.TrackStock` as `bool?` (omitted = true on create, = unchanged on update, so an older
   client cannot switch it off by accident); `ProductResponse.TrackStock` (bool). `GET /products` gains
   `[FromQuery] bool? trackStock`, applied in the repository query (a predicate in `ProductQueryExtensions`).
3. **Rule** (Logic, one helper used by `BatchService` and `ShiftSessionService`): a product id in a new entry must be
   tracked, unless it **already has a line or an approved batch in that session** (or a line in the closed session for a
   take-over count), exactly like the existing exception for a product deleted mid-shift. Without that exception,
   switching a product off while it has opening stock would make the close impossible (it must be counted, and the count
   would be refused). Pending batches of a product switched off can still be approved, edited or deleted; creating a new
   batch or changing a batch to an untracked product is refused.
4. **Error** `StockErrors.ProductNotTracked(code)`: 400 `stock.product_not_tracked`, message naming the product code.
5. **Tests** (`StockCatalogTests`, `StockWorkflowTests`): default true on create; update without the field keeps it;
   filter; batch create refused for an untracked product; take-over count and close line/waste refused unless the
   product is already in the session; switching off mid-shift still lets the close count it.
6. **Docs**: plan 3's product row and plan 4's contract (`ProductResponse.trackStock`, the new 400) mention it; CLAUDE.md
   stock paragraph one line; `../spec.md` plans table row 7.

## API contract (for admin plan 26)

- `ProductResponse` gains `trackStock: boolean`; `ProductRequest` gains optional `trackStock`.
- `GET /api/v1/stock/products?q&categoryId&trackStock`.
- 400 `stock.product_not_tracked` on `POST/PUT batches`, `POST sessions` counts, `PUT sessions/{id}/close` lines and
  waste, for an untracked product that is not already part of that session.

## Done when

- `dotnet build ChefLan.slnx -c Release -warnaserror`; `dotnet test tests/ChefLan.Logic.Tests`.
- `make stock-migrate` on the **local** database; migration reviewed (one added column); `make stock-script` succeeds.
- Curl through the local BFF: create a product without `trackStock` (true); switch one off; the filter returns each set;
  a batch for the untracked product is 400 `stock.product_not_tracked`; an untracked product with opening stock in the
  open session can still be counted at close.
- Implementation notes added here.

## Implementation notes

**Built as planned.** Migration `20261225040936_ProductTrackStock`: one `ADD COLUMN track_stock boolean NOT NULL DEFAULT
TRUE`. Additive (it has a default), so backwards-compatible for one release.

**Files**

- `Domain/Stock/Entities/Product.cs`, `DB/Configurations/Stock/ProductConfiguration.cs`, the migration and snapshot.
- Logic `Stock/`: `Services/StockTracking` (new helper), `BatchService`, `ShiftSessionService` (the take-over and close
  product checks share `CheckNewEntries`), `ProductService`, `ProductContracts`, `StockMappings`,
  `ProductQueryExtensions.WithTrackStock`, `StockErrors`, the product repository and service interfaces.
- `ProductRepository`, `ProductsController` (`?trackStock=`).
- Tests: `StockCatalogTests`, `StockWorkflowTests`; docs: plans 3 and 4, spec, CLAUDE.md.

**Details and differences**

- `HasSentinel(true)` next to `HasDefaultValue(true)`, so EF sends `false` on insert instead of leaving the column
  default to apply.
- "Already in the session" does not apply to batches (a waiting batch is in no session): the only exception there is a
  batch that keeps its own product.
- Stock of a switched-off product is still carried into the next shift and must be counted until it reaches 0.

**Verified** (2026-12-25, local)

- `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings. `dotnet test tests/ChefLan.Logic.Tests`: 186 pass.
- `make stock-migrate` on the local `cheflan` database (the existing product is tracked); `make stock-script` succeeds
  and runs a second time without error.
- Through the BFF on a throwaway database `cheflan_be7` (dropped afterwards), as the seed Admin: create without
  `trackStock` (true) and with `false`; update without the field keeps `false`; the filter returns each set; 400
  `stock.product_not_tracked` for a new batch, a batch changed to it, a take-over count, a close line and waste; a
  product switched off with opening stock is still required at close and can be counted.

**Not verified**: nothing against a deployed environment.
