# Plan 4: stock workflow (batches and approval, taking over and closing a shift, ledger, reports)

Why: plan 3 built the catalog (products, categories, shifts). This plan records what happens to the stock: bakers enter
batches, sellers approve them, the outgoing seller closes the shift (sold, waste, counts), the incoming seller takes over
by approving the handover, and the reports show where the numbers disagree. See [../spec.md](../spec.md) (decisions,
ledger rule) and [plan 3](03-stock-api-foundation.md).

## Decisions (confirmed)

| | |
|---|---|
| Shop | **One shop**, one stock. No branch column |
| Shift session | A **shift session** is one shift on one business date. **Taking over** ("Nhận ca") is a single action: the incoming seller approves the last closed session's handover (agreeing, or entering their own count for any product) and that opens their own session, for **today** (shop time, UTC+7). At most **one session is not locked** at any time. A day the shop is closed simply has no sessions |
| Order | A new session must come after the previous one (by business date, then shift start time). The previous session must be closed first |
| Starting stock | The very first take-over has no handover: the seller counts the shelf and those counts are the opening stock |
| Batches | A baker enters a batch any time (product, quantity, optional note); it **waits**. It counts in the session that is **open when a seller approves it**. A batch can be approved only while a session is open. The approver may enter their own quantity (0 allowed); both numbers are kept, the approver's counts. Until approved the baker can edit or delete their own batch (Admin any batch); approved batches are locked. No reject: the approver enters their number |
| Close | Outgoing seller enters per product **sold** (from the POS, by hand) and **counted**, plus **waste** entries (product, quantity, reason Hết hạn / Hỏng / Khác, optional note). A product with opening stock or an approved batch in the session **must** be counted; any other product may be left out (= 0). The first close is refused while **any** batch is waiting. Anyone with `stock.shift.operate` may **correct** the close until the next take-over; then the session is **locked** |
| Self-approval | Allowed (one person may bake and approve, or close and take over). Every step records who did it |
| Quantities | **Whole numbers** (`integer`), never negative; a batch quantity is at least 1 |
| Variance | `expected = opening + produced - sold - waste`; `final count = incoming's count if entered, else outgoing's`; `variance = final count - expected`. Final when the session is locked (at the next take-over) |
| Sales source | Sessions record `sales_source = Manual`. No port yet: the close request is the manual source. KiotViet later fills the same `sold` column (the spec's "behind a port" becomes a port when there is a second source) |
| Reports | All four: one session in detail, totals per product over a date range, the list of differences, and current stock |
| Time | Business date = the date at UTC+7 (fixed offset: Vietnam has no DST, and it needs no tz database in the container) |

## Data model (schema `stock`, all new tables; migration `StockWorkflow`, additive only)

Staff are `identity.users` ids with **no FK** (other schema), plus a **name snapshot** from the token's `name` claim, so
reports never read `identity`. Product and shift names are snapshotted too (they are soft-deleted and renamed later).

- **`shift_sessions`**: `id`, `business_date date`, `shift_id` (FK `shifts`, restrict), `shift_name`,
  `shift_start_time`, `shift_end_time` (snapshot), `status int` (Open=1, Closed=2, Locked=3), `sales_source int`
  (Manual=1), `previous_session_id` (FK self, null only for the first session, unique where not null),
  `approved_batch_count int` (see concurrency), `opened_at`, `opened_by_user_id`, `opened_by_name`, `closed_at`,
  `closed_by_user_id`, `closed_by_name` (the last save of the close), `locked_at`, `locked_by_user_id`, `locked_by_name`
  (who took over), audit columns, `xmin` row version. Unique `(business_date, shift_id)`. **Partial unique index on a
  constant where `status <> 3`** (`uq_shift_sessions_one_unlocked`, raw SQL in the migration like
  `StockCaseInsensitiveNames`): the database itself refuses a second unlocked session. Never deleted, not soft-deletable.
- **`shift_session_lines`**: one row per session and product. `id`, `session_id` (FK, restrict), `product_id` (FK
  `products`, restrict), `product_code`, `product_name`, `unit` (snapshot, refreshed at each close), `opening`,
  `produced`, `sold`, `waste`, `expected` (all int, not null, default 0), `counted int null` (outgoing; null until
  closed), `handover_counted int null` (incoming, only when entered), `final_counted int null`, `variance int null`.
  Unique `(session_id, product_id)`. Checks: every quantity column >= 0 except `expected` and `variance`.
- **`batches`**: `id`, `product_id` (FK, restrict), `product_code`, `product_name`, `unit` (snapshot), `quantity int`
  (>= 1, the baker's), `note varchar(500) null`, `status int` (Pending=1, Approved=2), `session_id` (FK, null until
  approved), `approved_quantity int null` (>= 0), `approved_at`, `approved_by_user_id`, `approved_by_name`,
  `entered_by_user_id`, `entered_by_name`, audit columns, `xmin`. Check: `status = 2` exactly when `session_id` and
  `approved_quantity` are not null. Index on `status`, on `session_id`. A pending batch is **hard-deleted** on delete
  (nothing refers to it); approved ones are never deleted.
- **`waste_entries`**: `id`, `session_id` (FK), `product_id` (FK), snapshot columns, `quantity int` (>= 1),
  `reason int` (Expired=1, Damaged=2, Other=3), `note varchar(500) null`, audit columns. Replaced as a whole by each
  save of the close. Index on `session_id`.

Enums int-backed with a `CHECK` on the range and a column comment, next to the existing ones in `ChefLan.Domain/Enums`
(`ShiftSessionStatus`, `BatchStatus`, `WasteReason`, `SalesSource`). Values never renumbered.

## API contract (for the admin stock screens, admin plan 26)

All routes under `/api/v1/stock/`, staff token through the BFF, JSON, enums as strings, dates `"yyyy-MM-dd"`, times
`"HH:mm"`, timestamps UTC ISO. Controllers carry `StockAccess`; each write adds its permission. 403 = missing
permission, 409 = a state rule, 400 = validation (`ValidationProblemDetails`) or a named code below.

### Types

```
BatchResponse { id, productId, productCode, productName, unit, quantity, note, status: "Pending"|"Approved",
  sessionId, approvedQuantity, approvedAt, approvedByName, enteredByUserId, enteredByName, enteredAt }

SessionLineResponse { productId, productCode, productName, unit, opening, produced, sold, waste, expected,
  counted, handoverCounted, finalCounted, variance }

WasteEntryResponse { id, productId, productCode, productName, unit, quantity, reason: "Expired"|"Damaged"|"Other", note }

SessionResponse { id, businessDate, shiftId, shiftName, shiftStartTime, shiftEndTime,
  status: "Open"|"Closed"|"Locked", previousSessionId, openedAt, openedByName, closedAt, closedByName,
  lockedAt, lockedByName, lines: SessionLineResponse[], batches: BatchResponse[], waste: WasteEntryResponse[] }

SessionSummaryResponse { id, businessDate, shiftName, status, openedByName, closedByName, lockedByName,
  varianceLineCount }
```

Line semantics: while a session is **Open**, `produced` is the live sum of its approved batches, `sold`, `waste` and
`expected` are 0, and `counted`, `handoverCounted`, `finalCounted` and `variance` are null. After **close**,
`expected` and `counted` are set and `variance` = `counted - expected` (provisional). After **lock**, `finalCounted` =
`handoverCounted ?? counted` and `variance` = `finalCounted - expected` (final). `lines` holds every product with opening
stock or any activity; other products have no line.

Products with `trackStock: false` ([plan 7](07-track-stock-flag.md)): `ProductResponse.trackStock` says so, and a new
batch, a batch changed to it, a take-over count, a close line or a waste entry for it is 400
`stock.product_not_tracked`, unless the product is already part of that session (for a take-over count, has a line in
the closed one). Waiting batches can still be approved, edited or deleted.

### Batches

| Method and route | Permission | Body / query | Answer |
|---|---|---|---|
| `GET batches` | any stock | `status?`, `mine?` (bool), `page`, `pageSize` (default 50) | `PagedResult<BatchResponse>`, newest first |
| `POST batches` | `stock.production.write` | `{ productId, quantity, note? }` | 201 `BatchResponse` |
| `PUT batches/{id}` | `stock.production.write` | `{ productId, quantity, note? }` | `BatchResponse` |
| `DELETE batches/{id}` | `stock.production.write` | | 204 |
| `POST batches/{id}/approve` | `stock.shift.operate` | `{ quantity? }` (omitted = agree with the baker) | `BatchResponse` |

Errors: unknown or deleted product 400 `stock.unknown_product`; edit/delete of an approved batch 409
`stock.batch_not_pending`; someone else's batch 403 `stock.batch_not_yours` (Admin passes); approve with no open
session 409 `stock.no_open_session`; approve twice 409 `stock.batch_not_pending`.

### Sessions

| Method and route | Permission | Body / query | Answer |
|---|---|---|---|
| `GET sessions/current` | any stock | | `{ session: SessionResponse \| null }`: the one unlocked session (Open or Closed), or null before the first take-over |
| `POST sessions` (take over) | `stock.shift.operate` | `{ shiftId, counts: [{ productId, quantity }] }` | 201 `SessionResponse` (the new Open session) |
| `PUT sessions/{id}/close` | `stock.shift.operate` | `{ lines: [{ productId, sold, counted? }], waste: [{ productId, quantity, reason, note? }] }` | `SessionResponse` |
| `GET sessions` | `stock.reports.read` | `from`, `to` (business dates, inclusive, at most 366 days), `page`, `pageSize` | `PagedResult<SessionSummaryResponse>`, newest first |
| `GET sessions/{id}` | `stock.reports.read` | | `SessionResponse` |

Take over (`POST sessions`):
- `counts` are the incoming seller's own numbers for products where they disagree with the outgoing count (omitted =
  agree). For the **first** session, `counts` is the starting stock (omitted products = 0).
- A count for a product the last session has no line for (found on the shelf) adds a line there with everything 0
  except `handoverCounted`, so it shows as variance.
- Refused: unlocked session still Open 409 `stock.session_still_open`; the chosen shift is not after the last session
  (same date and an earlier or equal start, or an earlier date) 409 `stock.shift_order`; the same shift twice on a
  date is the same 409; unknown or deleted shift 400 `stock.unknown_shift`; unknown product 400 `stock.unknown_product`;
  a product twice in `counts` 400.
- Effect, in one `SaveChanges`: the last session's lines get `handoverCounted`, `finalCounted`, `variance`; it becomes
  Locked with `locked_*`; a new Open session for today and the chosen shift with `previous_session_id`, and a line with
  `opening = finalCounted` for every product whose final count is not 0.

Close (`PUT sessions/{id}/close`):
- Only the unlocked session. Open becomes Closed; Closed stays Closed and the close is **replaced** (correction). Locked
  409 `stock.session_locked`.
- From Open only: any Pending batch anywhere 409 `stock.batches_pending`.
- Every product with `opening > 0` or `produced > 0` must have a `counted`: otherwise 400 `stock.count_missing` (the
  message lists the product codes). Other products in `lines` without `counted` count as 0.
- `sold`, `counted` >= 0; waste `quantity` >= 1; a product at most once in `lines`; a product may have several waste
  entries. A product id must be a live product or one that already has a line or batch in this session (so a product
  deleted mid-shift can still be closed).
- Effect: lines rewritten from opening, `produced` (sum of the session's approved quantities), the request, and the
  summed waste; `expected`, `counted`, provisional `variance`; waste entries replaced; `closed_*` set to this save.

### Reports (all `stock.reports.read`; `from`/`to` as above)

| Route | Answer |
|---|---|
| `GET reports/summary?from&to` | `{ from, to, sessionCount, items: [{ productId, productCode, productName, unit, produced, sold, waste, variance }] }`: totals over **Locked** sessions in the range, one row per product (latest snapshot name), by code |
| `GET reports/differences?from&to&type?` | `[{ type: "Count"\|"Batch"\|"Handover", businessDate, sessionId, shiftName, productId, productCode, productName, unit, entered, actual, difference, enteredByName, approvedByName, note }]`, non-zero differences only, by date then shift then product |
| `GET reports/current-stock` | `{ basis: "Open"\|"Closed"\|"None", sessionId, businessDate, shiftName, items: [{ productId, productCode, productName, unit, quantity }] }` |

Differences: **Count** = a locked line with `variance <> 0` (`entered` = expected, `actual` = final count, person = who
closed); **Batch** = an approved batch with `approvedQuantity <> quantity` (`entered` = baker's, `actual` = approver's,
the batch note); **Handover** = a locked line with `handoverCounted <> counted` (`entered` = outgoing, `actual` =
incoming, `approvedByName` = who took over). Count and Handover use Locked sessions; Batch uses approved batches whose
session's date is in the range.

Current stock: with an **Open** session, per product `opening + approved produced so far` (sold and waste are only known
at close); with a **Closed** one, the outgoing count (waiting for take-over); before the first session, `None` and no
items. Products with 0 are left out.

## Build

1. **`ICurrentUser.Name`** (Commons, `ICurrentUser` and its implementations): the `name` claim, null when absent. Every
   `*_by_name` comes from it (fall back to the email, then `"#<id>"`).
2. **Domain** `ChefLan.Domain/Stock/Entities/`: `ShiftSession` (`IHasRowVersion`), `ShiftSessionLine`, `Batch`
   (`IHasRowVersion`), `WasteEntry`; the four enums in `ChefLan.Domain/Enums`.
3. **DB**: one configuration per entity in `Configurations/Stock/` (`ToTable(..., ChefLanSchemas.Stock)`), checks and
   comments as in the data model; migration through **`make stock-migration NAME=StockWorkflow`**. Review it: only
   `CREATE TABLE`, indexes, the raw partial index. Regenerate `make stock-script` to check the idempotent SQL.
4. **Logic** `ChefLan.Logic/Stock/`:
   - `StockTime` (shop offset +07:00, `Today(IClock)`).
   - `ShiftLedger` (pure, no I/O): builds a session's lines at close from opening lines, approved batches, the request
     and waste; applies take-over counts and computes final counts and variance; the "must be counted" rule. Every
     number in the reports comes from stored columns, never recomputed from the catalog.
   - Services `BatchService`, `ShiftSessionService`, `StockReportService`, their ports (repositories for sessions,
     batches; reuse `IProductRepository`/`IShiftRepository`, add what is missing: lookup by ids including deleted for
     snapshots), contracts, validators, errors in `StockErrors`, mapping in `StockMappings`. Register in `StockModule`.
   - **Concurrency**: approving a batch increments the open session's `approved_batch_count`, so approve, close and take
     over all write the session row and its `xmin` turns a race into a 409 (`ConflictException`). The partial unique index
     backs up the one-unlocked rule.
5. **Infrastructure**: repositories in `Repositories/Stock/`, registered in `AddStockInfrastructure`. Reports run as
   queries over the stored columns (filter by `business_date` range and status), paged where the contract says so.
6. **Stock API**: controllers `BatchesController`, `ShiftSessionsController`, `StockReportsController` with the policies
   in the tables. Controllers get the actor through `ICurrentUser.TryGetStaffId` (401 otherwise), `Name`, and
   `Role == Admin` for the batch owner rule.
7. **Tests** (`tests/ChefLan.Logic.Tests`, in-memory fakes like `StockCatalogTests`):
   - `ShiftLedger`: the ledger maths; required counts; incoming count overrides outgoing; a product found only at take-over.
   - Take over: first session uses the counts; normal take-over locks the previous and carries final counts as opening
     (zeros dropped); refused while Open; shift order (earlier date, same date earlier or equal start, same shift twice).
   - Close: refused with a pending batch; `count_missing`; correction replaces lines and waste; refused when Locked.
   - Batches: own-only edit and delete (Admin passes); not after approval; approve needs an open session; approver's
     quantity (including 0) wins; counts in the open session's `produced`.
   - `StockTime.Today` at 17:30 UTC is the next day.
   - Reports: summary over locked sessions only; the three difference kinds, zero differences excluded; current stock
     for Open, Closed and none.
8. **Docs**: CLAUDE.md stock paragraph (sessions, take-over, lock, `StockTime`, the one-unlocked index); `../spec.md`:
   plan 4 done, the plans table rows, the ledger section's "stored when the shift is closed" becomes "computed at close,
   final at the next take-over".

## Done when

- `dotnet build ChefLan.slnx -c Release -warnaserror`; `dotnet test tests/ChefLan.Logic.Tests`.
- `make stock-migrate` on the **local** database; the migration reviewed (additive only); `make stock-script` succeeds.
- Curl through the local BFF (`:5060`) against the local stock API (`:5061`) and courses API (`Smtp__Host=` empty),
  with the seeded Admin and two test staff accounts in `@example.com` (a baker group with `stock.production.write`, a
  seller group with `stock.shift.operate` and `stock.reports.read`), on two products and two shifts:
  1. first take-over with starting counts; baker enters two batches; seller approves one as is and one with a different
     quantity; close is 409 while a third batch waits; approve it; close without a required count is 400; close properly
     with sold, waste and counts; correct it once.
  2. take over the next shift with one disagreeing count: the previous session is Locked, the new one opens with the
     carried counts.
  3. reports: session detail, summary, differences (one of each kind), current stock in Open and Closed state.
  4. permissions: baker gets 403 on approve, close, take over and reports; seller gets 403 on `POST batches`; the baker
     cannot edit the seller's batch (403) and cannot edit an approved one (409).
  Clean up the test accounts' groups afterwards (accounts stay, inactive).
- Implementation notes added here.

## Implementation notes

**Built as planned.** Migration `20261225034709_StockWorkflow`: four new tables, their indexes and the raw
`uq_shift_sessions_one_unlocked` index. Additive only, so backwards-compatible for one release.

**Files**

- Domain: `Stock/Entities/{ShiftSession,ShiftSessionLine,Batch,WasteEntry}`, `Enums/{ShiftSessionStatus,BatchStatus,WasteReason,SalesSource}`.
- Commons: `ICurrentUser.Name` (`CurrentUser`, `HttpCurrentUser`).
- DB: four configurations, `StockDbContext` sets, the migration.
- Logic `Stock/`: `StockTime`, `Services/{ShiftLedger,BatchService,ShiftSessionService,StockReportService,StockActor}`,
  contracts, ports, `Mapping/StockWorkflowMappings`, `Validators/StockWorkflowValidators`, errors, `StockModule`.
- Infrastructure: `ShiftSessionRepository`, `BatchRepository`, `ProductRepository.GetByIdsIncludingDeletedAsync`.
- Stock API: `BatchesController`, `ShiftSessionsController`, `StockReportsController`, `StockActorExtensions`.
- Tests: `StockWorkflowTests`; `FakeStock` gained the include-deleted lookup.

**Differs from the plan**

- Take-over uses **two `SaveChanges` in one transaction**, not one: the previous session must be locked before the new
  one is inserted, or the one-unlocked index (unknown to EF, so it cannot order the statements) may refuse it.
- A take-over count of **0** for a product the last session has no line for adds no line (there is nothing to show). A
  line that is added has `counted = 0`, so it appears as both a Count and a Handover difference.
- A take-over is also 409 `stock.shift_order` when that date already has a session of the shift (possible after a
  shift's hours are edited).
- Limits the plan did not state (400): quantities at most 1,000,000, at most 1000 waste entries, waste note 500, so
  integer sums cannot overflow.
- Not-found codes `stock.batch_not_found`, `stock.session_not_found`.
- In a Count difference `enteredByName` is who closed and `approvedByName` is null.
- `GET sessions` defaults to the usual page size (12); `GET batches` to 50. Both cap at 100.
- Summary and differences load the range's locked sessions with their lines and add up in Logic, not in SQL.

**Verified** (2026-12-25, local)

- `dotnet build ChefLan.slnx -c Release -warnaserror`: 0 warnings. Tests: 181 logic, 40 BFF, all pass.
- `make stock-migrate` on the local `cheflan` database; `make stock-script` succeeds and runs a second time without
  error. No pending model changes.
- Curl-style end-to-end through the BFF (5060) to the stock API (5061) and courses API (5059, SMTP and Discord empty),
  everything under "Done when" plus: parallel first and later take-overs (one 201, one 409), a second unlocked session
  refused by the database, a product deleted mid-shift, a repeated correction, direct call without a token 401. It ran
  on a throwaway database `cheflan_be4` on the local server (dropped afterwards), so no test sessions are left in
  `cheflan`; test groups deleted and accounts deactivated there before the drop.

**Not verified**

- The `xmin` race between approve and close was not forced on a real database.
- Nothing was run against a deployed environment.
- In the parallel cases the request log shows the losing request as 500 although the client gets 409 (the request
  logger runs inside the exception handler; same as before this plan).
