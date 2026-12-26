# Plan 10: KiotViet sales sync (polling) and sold quantities per day and per shift

Why: sellers type "Đã bán" at shift close by hand while every sale is already rung up in KiotViet. The stock module
should know what KiotViet sold, per product and day (a screen to follow sales) and per shift (shown next to "Đã bán"
on the close form so a difference stands out). Admin side: `../chef-lan-admin/docs/plans/30-kiotviet-sales.md`.
Needs plan 9 (`products.kiotviet_code`).

**Changed by [plan 12](12-kiotviet-invoice-lines.md):** each invoice's lines (code, name, quantity) are now stored and
kept forever. The "Stored" decision below, the daily and session totals, the subtraction on cancellation and the 60-day
cleanup no longer apply.

## Decisions (confirmed)

| | |
|---|---|
| Source | KiotViet **FnB's internal web API** (the official API is for partners only). Unofficial: it can change without notice, so the sync must fail loudly and never block the stock workflow |
| Login | The server signs in itself with a KiotViet username and password from config (VPS `.env`); a dedicated view-only KiotViet user is recommended. The token is kept **in memory** (sign in again after a restart or a 401) |
| Polling | About every 5 minutes |
| Stored | **No invoice content.** Only the ids of counted invoices (+ times, and where they were counted), kept 60 days. Totals: quantity per product per **business day** (UTC+7) and per **shift session**. No revenue |
| Cancellations | An invoice counted earlier and later cancelled is **subtracted** from the same day and session |
| Returns | Ignored |
| History | None: counting starts when the sync is switched on |
| "Đã bán" | Still typed by the seller; the KiotViet number is shown beside it (admin plan 30) |
| Screen | "Bán hàng KiotViet": per product totals, filter by name and dates, own menu item, `stock.reports.read` |
| Branch | One (configured) |
| Alert | Discord (via an Error log) once the sync has failed for 30 minutes; recovery logged |
| Status 3 | Not counted: an invoice counts once it is completed (1) |
| Close form rows | Unchanged: the KiotViet number shows only on rows the form already lists |

## KiotViet web API (as observed 2026-12-25)

Sanitized samples: `tests/ChefLan.Logic.Tests/Fixtures/KiotViet/` (fake values, real shape). Never put a real token,
cookie, password, retailer code or branch id in the repo: it is public.

- **Login**: `POST https://fnb.kiotviet.vn/api/users/auth-login?format=json`, `content-type:
  application/x-www-form-urlencoded`, header `retailer: {Retailer}`, body `provider=credentials&UserName=...&Password=
  ...&FingerPrintKey={FingerPrintKey}&IsManageLogin=true&IsLoginFromPos=false`. 200 JSON with `BearerToken` (a JWT,
  `exp` about 28 days later) and `BranchId`. A wrong password is some non-200 or a JSON without `BearerToken`: treat
  both as a login failure (do not retry in a loop).
- **Invoice list**: `GET https://gateway.kiotviet.vn/api/invoices?branch_ids={BranchId}&status={s}&from_date=
  {yyyy-MM-ddT00:00:00+07:00}&to_date={...}&page={n}&page_size=100`, headers `authorization: Bearer {token}`,
  `retailer`, `branchid`, `x-retailer-code`, `x-branch-id`, `x-app-name: web-man`, `x-requested-with: XMLHttpRequest`
  (send the same set as the browser does; the sample curl had more, add `x-retailer-id`/`x-group-id` only if needed and
  then from config). JSON `data.items[]` with `id`, `code`, `purchase_date` (offset +07:00), `status`; `data.total_pages`.
  No product lines and no "modified" time.
- **Invoice detail**: `GET https://fnb.kiotviet.vn/api/invoices/{id}?format=json`, same headers. JSON with `Id`,
  `Status`, `PurchaseDate`, `InvoiceDetails[]` (`ProductCode`, `ProductName`, `Quantity`).
- **Statuses**: 1 = completed ("Hoàn thành"). **2 is assumed to be cancelled**: verify on the live check (Done when).
  The KiotViet web screen also lists status 3; it is **not counted** here (an invoice is counted once it is 1).

## Configuration

Section `KiotViet` (env `KiotViet__*`): `Enabled` (bool, default false), `Retailer`, `BranchId` (long), `UserName`,
`Password`, `FingerPrintKey` (any stable string; default a fixed value), `PollSeconds` (default 300, min 60). The sync
runs only when `Enabled` and the four credentials are set; otherwise it logs one Information line at startup and the
endpoints report `enabled: false`. Never log the password or the token. Compose passes these to `cheflan-stock` only
(`${KiotViet__Password:-}` style, optional), and `deploy/README.md` documents them as a user-side `.env` step.

## Data (schema `stock`, migration `make stock-migration NAME=KiotVietSales`, additive)

- `kiotviet_counted_invoices`: `invoice_id bigint` PK (KiotViet id), `purchased_at timestamptz`, `business_date date`,
  `session_id bigint NULL` (FK to `shift_sessions`, the session it was counted in), `counted_at timestamptz`,
  `cancelled_at timestamptz NULL`. Rows older than 60 days (by `purchased_at`) are deleted by the worker once a day.
- `kiotviet_daily_sales`: PK (`business_date`, `kiotviet_code`), `product_name varchar(200)` (latest name seen),
  `quantity int`, `updated_at`.
- `kiotviet_session_sales`: PK (`session_id`, `kiotviet_code`), FK session, `product_name`, `quantity int`.
- `kiotviet_sync_state`: one row (id = 1): `last_success_at`, `last_failure_at`, `last_error varchar(500)` (a short
  reason, never a token or a response body with customer data), `failing_since timestamptz NULL`.

`kiotviet_code` here is the normalized (trimmed, upper-case) KiotViet item code, the same form as
`products.kiotviet_code`. No FK to products: a code KiotViet sells that we never imported is still counted.

## One poll

1. Token: sign in when there is none; on a 401/403 from a call, sign in once more and retry that call once.
2. Window: business day of "now" (UTC+7); during the first 30 minutes of a day also the previous day (invoices paid
   around midnight).
   **Review change:** new sales are listed from the business day of the last successful poll when that is earlier
   (catching up after an outage), and cancellations always over the last 3 days; both at most 3 days back.
3. **New sales**: list status 1 in the window (all pages). For each id not in `kiotviet_counted_invoices`: get the
   detail; if its `Status` is not 1 skip it; otherwise, **in one transaction**: insert the counted row (business date
   from `PurchaseDate` in UTC+7; session = the shift session with `OpenedAt <= purchased_at` and (`ClosedAt` is null or
   `purchased_at < ClosedAt`), any status, else null), add each line's quantity to the daily row and, with a session, to
   the session row (upsert; sum lines of the same code first). A fractional `Quantity` is kept (up to 3 decimals), see
   [plan 11](11-fractional-quantities.md). A unique-key race on the counted row means it was counted already: skip.
4. **Cancellations**: list status 2 in the window. For each id that is counted and not yet `cancelled_at`: get the
   detail again and, in one transaction, subtract its lines from the day and session stored on the counted row (never
   below 0) and set `cancelled_at`.
5. State: success sets `last_success_at` and clears `failing_since`. A failure (network, non-2xx after the retry, JSON
   not as expected, login refused) sets `last_failure_at`, `last_error`, `failing_since` (if empty) and logs a
   **Warning**; when `failing_since` is older than 30 minutes, log **one Error** ("KiotViet sync failing since ...")
   and no further Errors until it recovers (Dozzle posts Errors to Discord); log Information on recovery.
6. Each invoice is its own transaction, so a failure halfway keeps what was counted; the next poll continues.

Code layout: the HTTP calls are an adapter (`IKiotVietClient` port in `ChefLan.Logic/Stock/Interfaces`, implementation
in `ChefLan.Infrastructure` with a typed `HttpClient`, timeouts ~30 s); response parsing is a pure class in Logic (BCL
`System.Text.Json`, like `SePayIpnParser`) tested on the fixtures; the poll is a Logic service over ports
(`IKiotVietSalesSync.RunOnceAsync`); the loop is a `BackgroundService` in the stock host (one instance: the stock API
runs once), started only when configured, with `PeriodicTimer` and a catch-all that never kills the host.

## API contract (stock API, through the BFF)

All responses carry `sync`: `{ "enabled": bool, "lastSuccessAt": iso|null, "lastFailureAt": iso|null, "failing": bool }`
(`failing` = `failing_since` is set). No error text is returned.

- `GET /api/v1/stock/kiotviet/sales?from=yyyy-MM-dd&to=yyyy-MM-dd&q=` (`stock.reports.read`, Admin): totals per
  KiotViet code over the business-day range. `from`/`to` default to today (UTC+7), `from > to` or a range over 366 days
  = 400. `q` matches code or name, accent- and case-insensitive (fold with the Vietnamese map used by
  `VietnameseSlugGenerator`, in memory after aggregation: the list is small). Response:
  `{ "items": [ { "kiotVietCode", "name", "quantity", "productId": long|null, "categoryName": string|null } ],
  "totalQuantity", "sync" }`, sorted by quantity desc then name. `name` = the latest KiotViet name in the range;
  `productId`/`categoryName` from the live product with that `kiotviet_code`, if any. Codes whose total is 0 (all
  cancelled) are left out.
- `GET /api/v1/stock/kiotviet/sessions/{sessionId}/sales` (`StockAccess`, so sellers at close can read it): `{ "items":
  [ { "kiotVietCode", "name", "quantity", "productId": long|null } ], "sync" }`; 404 `stock.session_not_found`.
- `GET /api/v1/stock/kiotviet/status` (`StockAccess`): `{ "sync" }`.

## Build

1. Config class + validation (`PollSeconds >= 60`), registration in `AddStockInfrastructure`, compose and
   `deploy/README.md` (KiotViet section: the variables, the recommendation of a view-only KiotViet user, that it is
   unofficial).
2. Entities, configurations, migration (check the SQL is additive), repositories.
3. Parser (Logic) + tests on the fixtures: list items and pages, detail lines, login token; unexpected JSON = failure
   result, not an exception escaping.
4. Client (Infrastructure): the three calls, headers from config, never logs bodies; `HttpClient` timeout.
5. Sync service (Logic) + tests with a fake client and in-memory fakes: counts a new invoice into day and session;
   ignores an invoice already counted; sums duplicate codes in one invoice; no session open -> day only; midnight
   window; detail status not 1 -> skipped; cancellation subtracts from the stored day/session once and never below 0;
   cancelled before it was counted -> nothing; 401 -> one re-login and retry; login failure -> state failing, no loop;
   Error logged once after 30 minutes of failures, recovery logs Information; 60-day cleanup.
6. Worker, endpoints (`KiotVietSalesController`), mapping, query service.
7. Docs: CLAUDE.md (stock section: the sync, unofficial API, what is stored, single instance, config), spec row 10.

## Done when

- `make build`, `dotnet test tests/ChefLan.Logic.Tests` green; with `KiotViet:Enabled` false the stock API starts and
  the endpoints answer `enabled: false`.
- Local stock API against a **fake KiotViet**: a tiny local HTTP stub (your scratch folder) serving the fixtures, with
  the base URLs configurable for that (`KiotViet:FnbBaseUrl`, `KiotViet:GatewayBaseUrl`, defaults the real hosts): a poll
  counts the fixture invoice into today's totals and the open session; a second poll changes nothing; serving it as
  status 2 subtracts it; making login fail turns `failing` on.
- **Live check, done by the main session with the user's permission, not by the implementer** (the implementer never
  receives KiotViet credentials): run locally with the dedicated KiotViet account in user-secrets, compare a day's totals
  with KiotViet's own sales report, and confirm status 2 = cancelled.

## Implementation notes

Done 2026-12-25. Live check not done (main session).

**Files.** Domain `Stock/Entities/KiotViet*.cs` (4); DB 4 configurations, `StockDbContext`, migration
`20261225084712_KiotVietSales`; Logic `Stock/{Contracts/KiotVietSalesContracts, Interfaces/IKiotViet*,
Services/KiotVietParser|SalesSync|SalesService|Session, Queries/ShiftSessionQueryExtensions,
Validators/KiotVietSalesValidators}`, `StockModule`; Infrastructure `Services/KiotViet/{KiotVietOptions,KiotVietClient}`,
`Repositories/Stock/KiotVietSalesRepository`, DI; stock host `Workers/KiotVietSyncWorker`,
`Controllers/KiotVietSalesController`, `Program.cs`; Commons `VietnameseSlugGenerator.Fold`; compose,
`deploy/README.md`, `CLAUDE.md`, spec; tests `KiotVietParserTests`, `KiotVietSalesTests` (fixtures copied to the output).

**Differences from the plan, and choices it left open.**

- A cancelled invoice is subtracted only if its **detail** also says status 2 (guards against the list ignoring its
  status filter while "2 = cancelled" is unverified). List items with another status than asked are dropped too.
- The counted row and the totals are written as single SQL statements (`ON CONFLICT`), not through the change tracker:
  a duplicate id returns "already counted" instead of throwing, and a retried transaction leaves nothing behind.
- "Error once" is read from the stored `failing_since` / `last_failure_at`, so a restart does not repeat it.
- `kiotviet_code` is `varchar(100)` here (products: 40), so a longer KiotViet code cannot block the sync. Lines without
  a code, or rounding to 0 or less, are skipped.
- `totalQuantity` is the total of the returned (searched) items.
- Compose gives `Enabled`, `BranchId` and `PollSeconds` non-empty defaults: an empty value would fail binding and stop
  the stock API. `KiotViet:PollSeconds` under 60 stops startup even when the sync is off.
- The HTTP client follows no redirects, keeps no cookies and has its request logging removed.

**Migration** (additive, backwards-compatible: four new tables, nothing altered):

```sql
START TRANSACTION;
CREATE TABLE stock.kiotviet_counted_invoices (
    invoice_id bigint NOT NULL,
    purchased_at timestamptz NOT NULL,
    business_date date NOT NULL,
    session_id bigint,
    counted_at timestamptz NOT NULL,
    cancelled_at timestamptz,
    CONSTRAINT pk_kiotviet_counted_invoices PRIMARY KEY (invoice_id),
    CONSTRAINT fk_kiotviet_counted_invoices_shift_sessions_session_id FOREIGN KEY (session_id) REFERENCES stock.shift_sessions (id) ON DELETE RESTRICT
);

CREATE TABLE stock.kiotviet_daily_sales (
    business_date date NOT NULL,
    kiotviet_code character varying(100) NOT NULL,
    product_name character varying(200) NOT NULL,
    quantity integer NOT NULL,
    updated_at timestamptz NOT NULL,
    CONSTRAINT pk_kiotviet_daily_sales PRIMARY KEY (business_date, kiotviet_code),
    CONSTRAINT ck_kiotviet_daily_sales_quantity CHECK (quantity >= 0)
);

CREATE TABLE stock.kiotviet_session_sales (
    session_id bigint NOT NULL,
    kiotviet_code character varying(100) NOT NULL,
    product_name character varying(200) NOT NULL,
    quantity integer NOT NULL,
    CONSTRAINT pk_kiotviet_session_sales PRIMARY KEY (session_id, kiotviet_code),
    CONSTRAINT ck_kiotviet_session_sales_quantity CHECK (quantity >= 0),
    CONSTRAINT fk_kiotviet_session_sales_shift_sessions_session_id FOREIGN KEY (session_id) REFERENCES stock.shift_sessions (id) ON DELETE RESTRICT
);

CREATE TABLE stock.kiotviet_sync_state (
    id integer NOT NULL,
    last_success_at timestamptz,
    last_failure_at timestamptz,
    last_error character varying(500),
    failing_since timestamptz,
    CONSTRAINT pk_kiotviet_sync_state PRIMARY KEY (id),
    CONSTRAINT ck_kiotviet_sync_state_single_row CHECK (id = 1)
);

CREATE INDEX ix_kiotviet_counted_invoices_purchased_at ON stock.kiotviet_counted_invoices (purchased_at);

CREATE INDEX ix_kiotviet_counted_invoices_session_id ON stock.kiotviet_counted_invoices (session_id);

INSERT INTO stock.__ef_migrations_history (migration_id, product_version)
VALUES ('20261225084712_KiotVietSales', '10.0.12');

COMMIT;
```

**Verified.** `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings, 0 errors.
`dotnet test tests/ChefLan.Logic.Tests`: 256 passed. Compose rendered with no `KiotViet__*` set. On a throwaway local
database (both contexts migrated, then dropped), stock API against a local stub: off by default (`enabled: false`, stub
never called); a poll counts the fixture invoice into the day and the open session; the next timer poll changes
nothing; status 2 subtracts it once; refused login sets `failing`; unreachable host is a Warning; one Error after 30
minutes and none on the next failure; recovery logged; a `stock.shift.operate` token gets 200 on status and session
sales and 403 on sales; no password or token in the API log.

**Not verified.** Anything against real KiotViet: the login and headers it actually requires (cookies, `x-retailer-id`,
`x-group-id` are not sent), that status 2 means cancelled, that a cancelled invoice's detail still lists its lines and
has `Status` 2, and the paging fields. The routes through the BFF. The 30-minute alert in real time (timestamps were
moved back in the database). The VPS deploy. The local `cheflan` database was not migrated (`make stock-migrate`).

**Limits that follow from the plan** (worth a decision): sales are lost if the sync is down from a sale until after
00:30 the next day; a cancellation made after that window is not subtracted; an invoice edited in place (same id) is not
recounted; switching on in the afternoon also counts that morning's invoices.

