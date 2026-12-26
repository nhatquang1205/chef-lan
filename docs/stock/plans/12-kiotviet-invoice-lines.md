# Plan 12: KiotViet sales stored as invoice lines; time span and category filters

Why: staff want to filter "Bán hàng KiotViet" by time (e.g. 06:00 on 24/12 to 21:00 on 25/12) and by category. Today
the sync keeps only a total per product per business day and per shift session, so a time filter is impossible.
Storing what each invoice sold (no price, no customer) makes any filter a query, and makes cancellations a flag
instead of a subtraction.

## Decisions (confirmed)

| | |
|---|---|
| Storage | New table `stock.kiotviet_invoice_lines`: one row per invoice and KiotViet code (lines of the same code in one invoice summed, as `Totals` does today): invoice id, code, product name snapshot, quantity `numeric(12,3)`. It sits between `kiotviet_counted_invoices` (time, business day, session, cancelled) and `products` (matched by `kiotviet_code`, no FK, as today). |
| Source of truth | The lines. The sales screen and the close form's KiotViet number both add up from them. `kiotviet_daily_sales` / `kiotviet_session_sales` are no longer read or written. |
| Cancellation | Only `cancelled_at` is set on the counted invoice; cancelled invoices are left out of every sum. No subtraction. |
| Retention | Forever: the 60-day cleanup of counted invoices goes away. |
| Existing invoices | Counted invoices without lines (everything counted before this deploy) get their lines filled in by re-reading their detail once. |
| Time filter | One continuous span: from a start date and time to an end date and time (shop time, UTC+7). |
| Category filter | One category, or "not in our catalog", or all (default). |
| Old tables | Left in place, unused, for one release (CLAUDE.md: migrations stay backwards-compatible for one release); a later plan drops them. |

## API contract

`GET /api/v1/stock/kiotviet/sales` (`stock.reports.read`, unchanged auth). Query, all optional:

| | |
|---|---|
| `from`, `to` | Dates `yyyy-MM-dd` (business days, UTC+7) as today. Default today. `to >= from`, range at most 366 days. |
| `fromTime`, `toTime` | `HH:mm`, new. The span is `[from + fromTime, to + toTime)` in shop time. `fromTime` defaults to `00:00`, `toTime` to the end of the day (so with neither set, whole days as today). `toTime = 21:00` means sales before 21:00. Start must be before end, else 400. |
| `categoryId` | New. A stock category id: only codes whose catalog product is in it. |
| `uncategorized` | New, `true`: only codes not in our catalog. 400 if both `categoryId` and `uncategorized=true`. |
| `q` | As today (code or name, accent-insensitive). |

Filtering is on the invoice's `purchased_at` (not `business_date`), cancelled invoices excluded. Response shape
unchanged (`items[]` with `kiotVietCode`, `name`, `quantity`, `productId`, `categoryName`; `totalQuantity`; `sync`).
`name` = KiotViet's name (the latest line's `product_name`), as today; `q` matches it or the code.

`GET /api/v1/stock/kiotviet/sessions/{id}/sales` and `GET .../status`: unchanged shape. Session sales = lines of the
session's non-cancelled invoices (`kiotviet_counted_invoices.session_id`).

The old admin (before admin plan 32) sends only `from`/`to`/`q` and keeps working.

## Build

1. **Domain**: `KiotVietInvoiceLine` (`Id`, `InvoiceId`, `KiotVietCode`, `ProductName`, `Quantity` decimal).
   `KiotVietCountedInvoice` gains `bool LinesStored` (see 4). `KiotVietDailySale` / `KiotVietSessionSale` entities and
   their configurations are removed from the model.
2. **DB**: `KiotVietInvoiceLineConfiguration`: table `kiotviet_invoice_lines`, `kiotviet_code` varchar(100) (column name
   explicit, as the other KiotViet tables), `product_name` varchar(200), `quantity numeric(12,3)` with
   `CHECK (quantity > 0)`, FK `invoice_id -> kiotviet_counted_invoices.invoice_id` (cascade delete), unique
   `(invoice_id, kiotviet_code)`, index on `kiotviet_code`. `kiotviet_counted_invoices`: index on `purchased_at` and
   on `session_id` if missing; `lines_stored boolean NOT NULL DEFAULT false`.
3. **Migration** `make stock-migration NAME=KiotVietInvoiceLines`: create the table, add the column and indexes.
   **Edit the generated migration so it does NOT drop `kiotviet_daily_sales` / `kiotviet_session_sales`** (removing
   the entities makes EF scaffold `DropTable`; delete those calls and their `Down` counterparts, and say so in a comment
   in the migration). Check `make stock-script`: no `DROP TABLE`. Not breaking.
4. **Sync** (`KiotVietSalesSync`):
   - Count: in the same transaction as the counted row, insert its lines (from `Totals`), `LinesStored = true`.
     Remove `AddSalesAsync`.
   - Cancel: `TryMarkCancelledAsync` only (one transaction is no longer needed for a subtraction). Remove
     `SubtractSalesAsync`. Keep the guard that only an invoice whose detail says cancelled is marked.
   - Backfill: after the cancellations, each poll takes up to 50 counted invoices with `LinesStored = false`, oldest
     first. Not cancelled: get the detail, insert the lines and set `LinesStored = true` in one transaction (a code
     already there = skip it, so a retry is harmless). Cancelled: set `LinesStored = true` without a call. A failure
     ends the run as a failure like any other call. Production has about one day of invoices to fill, so this
     finishes within the first poll or two.
   - Remove `CleanUpAsync`, `RetentionDays` and `DeleteCountedBeforeAsync`; the worker stops calling cleanup.
5. **Repository / port** (`IKiotVietSalesRepository`, `KiotVietSalesRepository`): add lines with the counted row; list
   counted invoices needing lines; mark lines stored; sales sums by span / session as **grouped SQL in the
   repository** (sum of `quantity` per `kiotviet_code` over non-cancelled invoices in `[startUtc, endUtc)`, or for a
   session), returning a small row type (code, latest product name, quantity) — never `IQueryable`. Category and
   name filters can stay in `KiotVietSalesService` against the catalog (the result is at most a few hundred codes),
   or go into SQL: implementer's choice, but the accent-insensitive `q` keeps using the same folding as today.
6. **Service / validator / contract**: `KiotVietSalesQuery` gains `FromTime`, `ToTime` (`TimeOnly?`), `CategoryId`
   (`long?`), `Uncategorized` (`bool?`). Validator: the rules in the contract. Convert the span to UTC with
   `StockTime.Offset`. `toTime` absent = next day 00:00.
7. **Tests** (`KiotVietSalesTests` and the fakes):
   - counting stores lines and marks `LinesStored`; two lines of one code in one invoice are one row with the sum;
   - a cancellation sets `cancelled_at`, leaves the lines, and the invoice drops out of span and session sums;
   - backfill: counted invoices without lines get them (detail called once each, max 50 per run); cancelled ones are
     marked without a call; a second run calls nothing;
   - service: span 06:00 day 1 to 21:00 day 2 includes a sale at 20:59 day 2 and excludes 21:00 and 05:59 day 1;
     `categoryId` and `uncategorized` filters; validator rejects start >= end and both category filters at once.
   - Remove the tests of the subtraction and of the 60-day cleanup.
8. **Docs**: spec row 12; plan 10's "no invoice content stored" and retention notes point here; CLAUDE.md KiotViet
   section: "No invoice content is stored" becomes "per invoice only the sold lines (code, name, quantity) and its
   time, kept forever; no price, customer or payment"; the daily/session tables are unused until dropped.

## Done when

- `make build` clean; `dotnet test tests/ChefLan.Logic.Tests` green.
- `make stock-migrate` applies locally; `make stock-script` has no `DROP TABLE`.
- Local stock API with `KiotViet__Enabled=false`: insert a few counted invoices and lines directly in the local DB
  (fake ids and codes, e.g. `ZZ-PLAN12-*`, removed afterwards), then curl `/kiotviet/sales` with a span across two
  days, with `categoryId`, with `uncategorized=true`, and with only `from`/`to` (old admin); `/sessions/{id}/sales`.
- Never enable the sync locally, never call KiotViet. The backfill against real KiotViet is verified by the main
  session after deploy.

## Implementation notes

Done 2026-12-26.

**Files.** Domain: `KiotVietInvoiceLine` (new), `KiotVietCountedInvoice.LinesStored`, daily/session sale entities
removed. DB: `KiotVietInvoiceLineConfiguration`, counted-invoice configuration, `StockDbContext`, migration
`20261226095450_KiotVietInvoiceLines`. Logic `Stock/`: `IKiotVietSalesRepository`, `IKiotVietServices` (`CleanUpAsync`
gone), `KiotVietSalesSync`, `KiotVietSalesService`, contracts, validator. Infrastructure:
`KiotVietSalesRepository` (sums are grouped raw SQL). Stock host: `KiotVietSyncWorker`. Tests: `KiotVietSalesTests`.
Docs: CLAUDE.md, spec rows 10 and 12, plan 10.

**Differences and choices.**

- `name`: the agent first followed a contradictory sentence (catalog name); review reverted it to KiotViet's name,
  as before this plan, so `q` still finds a code by its KiotViet name.
- Category and `q` filters are applied in the service against the catalog. A product with no category matches neither
  `categoryId` nor `uncategorized`.
- The indexes on `purchased_at` and `session_id` already existed.
- The Domain `KiotVietInvoiceLine` shares its name with the parser's internal record in `Logic.Stock.Services`; no
  Logic code uses the Domain type, so nothing was renamed.

**Migration** (backwards-compatible: one new table, one column with a default; the two old tables are kept). `Up` and
`Down` were edited to remove the scaffolded drop and re-create of those tables. They are no longer in the model
snapshot, so the later plan that drops them has to add the `DropTable` calls itself. A rollback to the previous image
works, but sales counted by the new image are not in its tables.

**Verified.** Release build with `-warnaserror` (0 warnings), 278 tests pass. `make stock-migrate` applied locally;
`make stock-script` has no `DROP TABLE`. Local stock API with `KiotViet__Enabled=false` (log: sync off), with fake
invoices: span across two days (start included, end excluded), whole days with `from`/`to` only, `categoryId`,
`uncategorized`, `q`, session sales, cancelled invoice left out, both 400s. The repository's writes (insert, lines with
a repeated code, list without lines, mark stored, cancel) and sums were run against the local Postgres from a scratch
harness inside a rolled-back transaction. Fake rows removed; the 55 counted invoices and 83 daily rows are as before.

**Not verified.** The sync was never run here: the backfill and the cancel path are covered by tests with fakes only,
and against real KiotViet after deploy.

**Edges that follow from the plan.**

- Until the backfill has run, the sales screen and session sales miss the invoices counted before the deploy.
- A backfill call that keeps failing (for example an invoice KiotViet no longer returns) keeps the sync "failing" and,
  being oldest first, holds back the invoices after it. New sales and cancellations are still processed.
- The backfill stores the lines whatever status the detail reports; an invoice cancelled more than 3 days before this
  deploy without being noticed stays counted, as it was in the old totals.
