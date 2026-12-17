# Phase 37 – Charts on the admin dashboard

## Goal
The dashboard showed only counters. After this phase the admin also sees, at a glance:

1. **Sales, last 30 days** – a column per day (UTC), the height is the revenue; hover shows the day, the number of
   orders and the revenue. A stat tile above it gives the 30-day total.
2. **Orders by status** – a donut (Placed, Shipped, Delivered, Cancelled) with the total in the middle and a legend
   with the counts; each legend row opens the order list with that status.
3. **Stock of visible products** – a donut: in stock, low (1–5), out of stock.
4. **Ratings** – horizontal bars, 5 stars to 1, approved reviews only.

The existing counters and quick links stay.

## Learning focus
- **Charts without a library**: SVG drawn on the server in Razor – no third-party script, the strict CSP stays as it
  is (presentation attributes are not styles), the charts render without JavaScript and are testable as HTML.
  A small script adds only the hover tooltip.
- **Grouping in the database through the repository**: `IRepository<T>.CountByAsync` becomes `GROUP BY` in SQL;
  Application still has no EF Core.
- **Accessible charts**: identity never by colour alone (legend with names and numbers, icons for stock levels),
  a table view for the sales chart, colours checked for colour blindness.

## Decisions
| # | Decision | Why |
|---|---|---|
| D1 | SVG on the server + `dashboard-charts.js` for the tooltip only. | Four simple charts do not justify a 200 KB library; CSP allows only own scripts. |
| D2 | `IShopStatisticsService.GetAsync` in Application returns everything the charts need, days without orders included (zeros). | The view only draws; the rules (which orders count, what "low" means) are tested with fakes. |
| D3 | Sales count every order except cancelled ones, by the UTC day it was placed. | A cancelled order brought no money; the admin area shows UTC times everywhere. |
| D4 | `CountByAsync(key, filter)` on `IRepository<T>`. | Status and rating counts in one query each instead of one per value. |
| D5 | Donuts, at the owner's request, each with a legend that carries names and exact counts. | A donut is weak for comparing close values; the numbers next to it make up for that. |
| D6 | Colours: order statuses = the first four categorical slots (blue, orange, aqua, yellow); stock = status colours (good, warning, critical) with an icon each; single-series charts = blue. | Validated for colour blindness (worst adjacent ΔE 11.8); three slots are below 3:1 contrast, so labels are always visible. |

## Build
- Application: `CountByAsync` (+ fake), `IShopStatisticsService` / `ShopStatisticsService`, responses in
  `Responses/Statistics`; unit tests with fakes.
- Infrastructure: `CountByAsync` in `Repository<T>`.
- Web: `DashboardViewModel` + chart models, the dashboard view and partials, `admin.css`, `js/admin/dashboard-charts.js`.
- Tests: integration test (a new order and products move the numbers; the page renders on SQL Server), browser test
  for the tooltip.

## Not in this phase
- Choosing the period (7 / 30 / 90 days), best-selling products – later, if wanted.
- Dark mode: the admin area has none.

## Status
- [x] Plan approved (2026-12-17)
- [x] Built and tested: unit tests for the rules (30 days with zeros, cancelled left out, statuses, stock levels,
  approved ratings), an integration test (a new order and products move the figures on SQL Server; the page renders),
  a browser test for the tooltip (it also fails on any CSP violation).
- [x] Looked at on screenshots with test data (wide screen, hover, phone) – by Claude.
- [ ] Checked by the owner
