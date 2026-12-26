# Plan 11: stock quantities can be fractional (0.5), up to 3 decimals

Why: the KiotViet live check (2026-12-26) found a sale of 0.5 of a panini (`SP000015`). The shop really sells half
items, so a half must be kept as a half, both in the KiotViet sales count and in our own stock ledger. Today every
stock quantity is an `int`, and the sync rounds 0.5 up to 1 with a Warning.

## Decisions (confirmed)

| | |
|---|---|
| Scope | **Every stock quantity**: batches (baker's and approved quantity), session lines (opening, produced, sold, waste, expected, counted, handover counted, final counted, variance), waste entries, the KiotViet daily and per-session sales. |
| Precision | `numeric(12,3)` in the database, `decimal` in C#. Up to 3 decimals. |
| Input | Any decimal with at most 3 places (2.25 and 0.125 are fine); more places is a 400, not a silent rounding. |
| Products | All products, no per-product setting. |
| KiotViet | Stored as KiotViet sends it (0.5 stays 0.5). A value with more than 3 decimals is rounded to 3 (half away from zero) with a Warning. No more rounding to whole items. |
| Display | Admin concern (admin plan 31): `1,000,000.5` (comma thousands, dot decimals). The API sends plain JSON numbers. |

## API contract

No route, field or status code changes. Every stock quantity field that was an integer is now a **JSON number that may
have up to 3 decimals**. Requests: `BatchRequest.quantity`, `ApproveBatchRequest.quantity`, `CountRequest.quantity`
(starting stock, take-over), `CloseLineRequest.sold` / `counted`, `WasteRequest.quantity`. Responses: batch
`quantity` / `approvedQuantity`, session line `opening` .. `variance`, waste `quantity`, report summary
`produced` / `sold` / `waste` / `variance`, differences `entered` / `actual` / difference, current stock quantity,
KiotViet sales `quantity` / `totalQuantity` and session sales `quantity`.

- Validation: batch and waste quantities `> 0` (was `>= 1`); the others `>= 0`; all `<= 1,000,000`; at most 3 decimal
  places (FluentValidation `PrecisionScale(12, 3, ignoreTrailingZeros: true)` or equivalent). Failure is the usual 400
  `ValidationProblemDetails`.
- Responses should not carry trailing zeros: send `5` and `2.5`, not `5.000` / `2.500` (a `numeric(12,3)` read back
  from Postgres has scale 3). Normalize in the mapping (e.g. `value / 1.000000000000000000000000000000000m` or a small
  `StockQuantity.Normalize` helper in Logic), not with a global JSON converter (the courses API's VND decimals must
  not change).
- Counts (`productCount`, `sessionCount`, `varianceLineCount`, `rowCount`, ...) stay integers.

## Build

1. **Domain** (`src/ChefLan.Domain/Stock/Entities/`): `Batch.Quantity` / `ApprovedQuantity`, every quantity on
   `ShiftSessionLine`, `WasteEntry.Quantity`, `KiotVietDailySale.Quantity`, `KiotVietSessionSale.Quantity` become
   `decimal` / `decimal?`. `ShiftSession.ApprovedBatchCount` stays `int` (a count, and the concurrency bump).
2. **DB configurations** (`src/ChefLan.DB/Configurations/Stock/`): `HasPrecision(12, 3)` on each of those columns.
   Check constraints: `ck_batches_quantity_positive` becomes `quantity > 0`, `ck_waste_entries_quantity_positive`
   becomes `quantity > 0`; the `>= 0` ones stay as they are. `shift_session_lines.opening` keeps its default 0.
3. **Migration** `make stock-migration NAME=FractionalQuantities`: `ALTER COLUMN ... TYPE numeric(12,3)` (widening,
   existing whole numbers convert exactly), plus the two changed check constraints. Check the generated SQL (`make
   stock-script`): it must be ALTER TYPE, never drop and re-add a column. No data is lost; not a breaking migration
   for the new code. Note for rollback: the previous image reads these columns as `int`; that is fine as long as no
   fractional value has been saved, so say so in the Implementation notes after checking how Npgsql reads `numeric`
   into an `int` property.
4. **Logic**:
   - Contracts (`BatchContracts`, `SessionContracts`, `ReportContracts`, `KiotVietSalesContracts`) and
     `KiotVietSoldLine` (`IKiotVietSalesRepository.cs`): the quantity fields listed in the contract become
     `decimal` / `decimal?`.
   - `ShiftLedger`: `Produced` returns `Dictionary<long, decimal>`; the maths is unchanged. Decimal arithmetic is exact
     at this precision, so no rounding is needed there. `MissingCounts` / `active` keep their `> 0` meaning.
   - `StockReportService` (sums, `LineDifference(entered, actual)`), `StockTracking`, `BatchService`,
     `ShiftSessionService`, mappings (`StockWorkflowMappings`, `StockMappings`): follow the type change; normalize
     trailing zeros in responses (contract above).
   - Validators (`StockWorkflowValidators.cs`): `StockQuantities.Maximum` becomes a `decimal` 1,000,000; rules as in
     the contract. The comment "keeps sums inside an int" goes away; keep the 1000-entry waste cap.
   - `KiotVietSalesSync.Totals`: sum the lines of a code as `decimal`; if the sum has more than 3 decimals, round to 3
     (`MidpointRounding.AwayFromZero`) and log a Warning (never an Error: Dozzle would alert); skip a code whose total
     is `<= 0` as today. `KiotVietParser` already reads `Quantity` as `decimal`.
   - `KiotVietSalesService` / its contracts: `totalQuantity` and item quantities as `decimal`.
5. **Infrastructure** (`KiotVietSalesRepository`): the raw upsert SQL takes the `decimal` quantity (check that the
   parameters are sent as `numeric`, not `integer`); the cancellation subtraction (`ExecuteUpdate`, floor at 0) works
   unchanged with `decimal`. Other stock repositories: follow the type change.
6. **Tests** (`tests/ChefLan.Logic.Tests`):
   - `KiotVietSalesTests`: replace `Lines_of_one_code_are_summed_and_fractions_rounded_away_from_zero` with: lines of
     one code are summed exactly (`1` + `0.5` = `1.5`, two `0.5` lines = `1`), no Warning; a quantity with 4 decimals
     (`0.1235`) is stored as `0.124` with a Warning; a cancellation of a `0.5` invoice subtracts `0.5`.
   - `StockWorkflowTests`: a close with `sold = 2.5`, `counted = 0.5` and a waste of `0.5` gives the right expected and
     variance; a take-over carries `0.5` forward as opening; validators accept `0.5`, `2.125`, refuse `0.1234` and a
     batch/waste quantity of `0`.
   - Existing tests updated for the type change only.
7. **Docs**: `docs/stock/spec.md` row 11; plan 10's rounding sentence ("A fractional `Quantity` is rounded half away
   from zero and logged as a Warning") replaced by a pointer to this plan; the CLAUDE.md stock workflow section gets
   one line: stock quantities are `numeric(12,3)` / `decimal`, up to 3 decimals, because the shop sells halves.

## Done when

- `make build` with no warnings; `dotnet test tests/ChefLan.Logic.Tests` green.
- `make stock-migrate` on the local database applies; `make stock-script` shows `ALTER ... TYPE numeric(12,3)`.
- Against the local stock API (`dotnet run --project src/ChefLan.Stock.API`, KiotViet off, local admin token), curl:
  a batch of `0.5` is created and approved as `1.5`; a close with `sold: 2.5` saves and the session line shows
  `2.5` and whole numbers without trailing zeros (`5`, not `5.000`); `quantity: 0.1234` is a 400; batch `quantity: 0`
  is a 400.
- `GET /api/v1/stock/kiotviet/sales` still answers (the local database already has today's KiotViet rows from the
  live check; they must read back unchanged).
- Do **not** enable the KiotViet sync and do not call KiotViet.

## Implementation notes

Done 2026-12-26.

**Files.** Domain: the five stock entities with a quantity. DB: their configurations, migration
`20261226091338_FractionalQuantities`. Logic `Stock/`: the four contract files, `IKiotVietSalesRepository`,
`StockQuantity` (new: `Decimals`, `Normalize`), `StockWorkflowMappings`, `ShiftLedger`, `StockReportService`,
`KiotVietSalesSync`, `KiotVietSalesService`, `StockWorkflowValidators`. Tests: `StockWorkflowTests`,
`KiotVietSalesTests`. Docs: CLAUDE.md (one line, stock workflow), spec row 11, plan 10's rounding sentence.
No Infrastructure change was needed; `BatchService`, `ShiftSessionService`, `StockTracking` and `StockMappings`
needed none either.

**Migration SQL.** `ALTER COLUMN ... TYPE numeric(12,3)` on the 15 quantity columns (no drop or re-add of any column),
`SET DEFAULT 0.0` again on the five line columns with a default, and `ck_batches_quantity_positive` /
`ck_waste_entries_quantity_positive` dropped and re-added as `quantity > 0`. EF prints "may result in the loss of
data" while scaffolding; `Up` only widens. `Down` would round fractions back to integers. The `ALTER TYPE` rewrites the
tables under an exclusive lock, which is trivial at this size.

**Rollback (Npgsql reading `numeric` into `int`).** Checked with `NpgsqlDataReader.GetInt32` on `numeric(12,3)`, the
call EF makes for an `int` property: `5.000` reads as 5, but `0.500` reads as 0, `2.500` as 2 and `-0.375` as 0.
**It truncates silently, it does not throw.** So the previous image is safe only while no fractional value has been
saved (the KiotViet sync counts). After that it shows wrong numbers, and a close correction or take-over there would
write the truncated values back. Fix forward instead of rolling back.

**Verified.** Release build with `-warnaserror` (0 warnings), 265 tests pass. Local stock API with
`KiotViet__Enabled=false` (log: sync off): batch 0.5 approved as 1.5; close with `sold 2.5`, waste 0.5 saved; take-over
with a count of 3.125 gives final count 3.125 and variance -0.375; reports and current stock agree; responses carry `5`
and `2.5`; 0.1234 and batch or waste 0 are 400. Migration applied locally; the 83 KiotViet daily rows read back
unchanged, in SQL and through `/kiotviet/sales`. The repository's raw upsert and subtraction were run against Postgres
from a scratch harness: the values are sent as decimals (0.5 + 2.125 - 0.5 = 2.125). The test rows (two shifts, two
sessions and what hung off them, the fake KiotViet code) were deleted afterwards.

**Not verified.** No live KiotViet call. The previous image was not run against the new schema; the rollback finding
rests on the reader test above.

**Edge left as is.** The 1000-entry waste cap stays, but 1000 entries of exactly 1,000,000 for one product sum to one
more than `numeric(12,3)` holds (999,999,999.999) and would fail on save. Not a realistic input.
