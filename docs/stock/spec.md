# Bakery stock module, staff permissions, admin BFF

Chef Lan's bakery needs to know, per product, how much was produced, how much was sold and how much is really on the
shelf, shift by shift, and to see where the numbers disagree. The people who enter those numbers are internal staff
(`identity.users`): bakers and sellers. That brings three things this backend does not have yet: permissions finer than
Admin/Staff, a screen to manage staff accounts, and a second API. The admin app reaches both APIs through a BFF.

## Decisions (confirmed with the user, 2026-12-24)

| | |
|---|---|
| Who | Only `identity.users` (staff). Customers are not involved |
| Backend | A new API, **`ChefLan.Stock.API`**, on the same five inner projects, with its own `StockDbContext`, schema `stock` and its own migrations history table, in the same Postgres. It is **internal only** (bound to `127.0.0.1`, no public host); only the BFF calls it |
| BFF | A new **`ChefLan.Admin.Bff`** (YARP). The admin app calls only the BFF (`admin.bonbocon.com/api/...`), for courses **and** stock. Admin login goes through the BFF; the API tokens live in an **encrypted httpOnly cookie** (ASP.NET Data Protection, keys persisted so a restart does not sign people out). Logout revokes the refresh token at the courses API. The customer website keeps calling the courses API directly; a BFF for the website is a later, separate project |
| Login | Staff still sign in against the courses API (it owns `identity`). The stock API only validates the staff (`Internal`) JWT and its permission claims |
| Permissions | **Function permissions stored in the DB.** The catalog of permission codes is defined in code and written to `identity.permissions` by migrations. Admin creates **groups**, ticks permissions for a group, and puts staff in one or more groups. `Role = Admin` keeps every permission. Endpoints declare the permission they need **in code**; the admin menu declares it **in frontend code**. No menu or endpoint mapping in the DB (unlike Torino) |
| Existing course admin | Every `/api/v1/admins/**` endpoint requires its own permission (`courses.manage`, `customers.manage`, `orders.manage`, ...). Existing `Staff` accounts are put in a seeded group "Quản lý khoá học" with those permissions, so nobody loses access |
| Staff on the website | Full access to every published course only with `courses.view_all`. A staff account without it (a baker, a seller) is treated as owning nothing |
| Staff management | Built in this module: Admin creates, edits, deactivates staff accounts and assigns groups, in the admin app |
| Products | Own catalog in `stock`: name, code (to match a KiotViet product code later), unit, category, sale price (VND), shelf life in days |
| Stock level | **Totals per product**, not batches. Leftovers **carry over** to the next shift and the next day. Expired bread is recorded as waste by the seller |
| Sales | **Entered by hand** by the seller at shift close (from the POS report) for now. KiotViet sync comes later; the sales source is kept behind a port so it can be swapped without changing the screens |
| Shifts | Defined by Admin (name, start, end). Counting and sales entry happen at the **end of each shift** |
| Approvals | A baker enters each batch; a seller on duty **approves** it. At shift close the outgoing seller counts and hands over; the next shift's seller **approves** the handover (the last shift of the day is approved by the first shift next morning). Anyone with the seller permission can approve; the system records who did. The approver may **enter their own number** instead of agreeing: both numbers and the difference are kept, the approver's number is used |
| Closing | A shift cannot be closed while a batch of that shift is still unapproved. A closed and approved shift is locked |

## KiotViet (research, 2026-12-24)

Sold quantities are now read from KiotViet FnB's internal web API, not the public API below: see [plan 10](plans/10-kiotviet-sales-sync.md).

Public API (retail edition docs, https://www.kiotviet.vn/huong-dan-su-dung-public-api-retail/): OAuth2 client
credentials at `https://id.kiotviet.vn/connect/token` (scope `PublicApi.Access`, token 24 h), calls to
`https://public.kiotapi.com` with headers `Retailer: <shop>` and `Authorization: Bearer`. `GET /invoices` filters by
branch, status and purchase date, 100 per page, with line items (product id/code, quantity). Webhook `invoice.update`.
GET limit 5,000/h. Counting units sold needs: skip cancelled invoices (status 2), subtract `/returns` (no webhook),
convert units (`masterProductId`, `conversionValue`), expand combos (`comboItems`), and bucket by shift ourselves.
Unconfirmed: which plans include the API and its price, whether the F&B edition has the same API, webhook signing.
The shop does not use KiotViet yet.

## The stock ledger (shared rule)

For a product in a shift:

```
expected = opening + produced (approved batches) - sold - waste
variance = counted - expected
```

`opening` is the previous shift's approved handover count (for the very first session, the counted starting stock).
The approver's number wins whenever the approver entered one. Everything above is stored per shift and product,
computed at close and final at the next take-over (which fixes the final count and the variance), so a report never
recomputes history from changed products.

## Permission catalog (codes never change once shipped)

| Code | Grants |
|---|---|
| `staff.manage` | staff accounts, groups, permissions screen |
| `courses.manage` | categories, courses, lessons, videos, images, included courses, uploads |
| `courses.view_all` | every published course on the website without owning it |
| `customers.manage` | customers, invitations, enrollments, lesson enrollments |
| `orders.manage` | orders, mark paid, staff-created orders, payments |
| `stock.catalog.manage` | stock products, product categories, shift definitions |
| `stock.production.write` | enter and correct own batches (baker) |
| `stock.shift.operate` | approve batches, close a shift, approve a handover (seller) |
| `stock.reports.read` | ledger and variance reports |

## Plans

| # | Repo | Plan | Status |
|---|---|---|---|
| 1 | chef-lan | [Staff permissions and staff management](plans/01-staff-permissions.md) | done |
| 2 | chef-lan | [Admin BFF](plans/02-admin-bff.md) (`ChefLan.Admin.Bff`, YARP, cookie session) | done |
| 3 | chef-lan | [Stock API foundation](plans/03-stock-api-foundation.md): project, `StockDbContext`, products, categories, shifts | done |
| 4 | chef-lan | [Stock workflow](plans/04-stock-workflow.md): batches and approval, take-over, close, ledger, reports | done |
| 5 | chef-lan | [Deploy](plans/05-deploy.md): BFF and stock containers, migrations, nginx `admin.bonbocon.com/api`, Dozzle | done, deployed 2026-12-25 |
| 6 | chef-lan | [Default temporary password](plans/06-default-temporary-password.md) for new and reset staff accounts (`Staff:DefaultTemporaryPassword`) | done |
| 7 | chef-lan | [Products not stock-tracked](plans/07-track-stock-flag.md) (`track_stock`) | done |
| 8 | chef-lan | [Product image](plans/08-product-image.md) (`image_url`; image upload also for `stock.catalog.manage`) | done |
| 9 | chef-lan | [KiotViet product import](plans/09-kiotviet-product-import.md) (.xlsx preview and apply, `kiotviet_code`) | done |
| 10 | chef-lan | [KiotViet sales sync](plans/10-kiotviet-sales-sync.md) (polling, sold per day and per shift; storage replaced by plan 12) | done, live check passed 2026-12-26 |
| 11 | chef-lan | [Fractional quantities](plans/11-fractional-quantities.md) (every stock quantity `numeric(12,3)`, the shop sells halves) | done |
| 12 | chef-lan | [KiotViet invoice lines](plans/12-kiotviet-invoice-lines.md) (sales stored per invoice line; time span and category filters) | done, backfill to be checked after deploy |
| 13 | chef-lan | [Import ticks apply to existing products; bakery groups tracked; Admin-only shift delete](plans/13-import-tracking-and-shift-delete.md) | done |
| A24 | chef-lan-admin | [Admin plan 24](../../../chef-lan-admin/docs/plans/24-bff-login-permissions.md): login through the BFF, menu and routes by permission | done, deployed 2026-12-25 |
| A25 | chef-lan-admin | [Admin plan 25](../../../chef-lan-admin/docs/plans/25-staff-and-groups.md): staff and groups screens | todo (after 6) |
| A26 | chef-lan-admin | [Admin plan 26](../../../chef-lan-admin/docs/plans/26-stock-screens.md): stock screens (batches, shift, reports, catalog) | todo (after 7) |
| W | chef-lan-web | Staff without `courses.view_all` owns nothing (if any web change is needed) | after 1 |

Each later plan is written just before it is handed out, against the code as it is then.
