# Group 6 Phase 0 baseline

Source `main` commit: `29bcdcd32382307d37f69b5d6afbf7badfc3ef93`.

Commit `0de4d1a170451999f2e3f355e75febee2918702a` is an ancestor of the fetched `main`.

Release restore and build succeeded. Test results from this checkout: **1416 passed** (12 architecture, 369 unit, 1035 integration).

Planning references: [Group 6 plan](PLAN-06-Promotions-Coupons.md) and [Group 6 ERD](../erd/ERD-06-Promotions-Coupons.md).

## Reference transactions

| Case | Existing behavior verified by the suite |
| --- | --- |
| Regular cash sale and repricing | An expected EGP 90 returns `409 sale_price_changed` with a new quote of EGP 100. The sale and stock stay unchanged until reconfirmation at EGP 100. The anonymous cash sale leaves zero due. See `SalePostingTests.Stale_price_returns_the_new_quote_and_the_anonymous_sale_can_be_reconfirmed`. |
| Manual discounts | Two units at EGP 30 reduced manually to EGP 25 and one at EGP 50 give EGP 110 gross and EGP 10 line discount. A 10% invoice discount takes EGP 10 off the EGP 100 charged goods. EGP 15 delivery gives a total of EGP 105. See `SaleCalculatorTests.Discount_is_based_on_the_charged_goods_price_and_excludes_delivery`. |
| Partial returns | Three units sold for EGP 100 net are refunded in shares of EGP 33.33, 33.34 and 33.33. The fourth return conflicts. Sales movement and finance profit show zero net goods for the returned sale. See `SaleCorrectionTests.Partial_returns_recover_every_piastre_and_stop_at_the_original_quantity`. |
| Exchange | A sale of EGP 100 exchanged for EGP 80 refunds EGP 20. An equal exchange creates no payment. A replacement of EGP 130 collects EGP 30. Missing replacement stock rolls back the return and numbering. See `SaleCorrectionTests.Exchange_posts_only_the_difference` and `Missing_replacement_rolls_back_return_stock_credit_and_numbering`. |

## Current API and pricing contracts

- `GET /api/v1/variants/search` and `GET /api/v1/variants/lookup` use `Products.View`. The sale item search and lookup are under `/api/v1/sale-invoices/items` and use `Sales.Create`.
- `POST /api/v1/sale-invoices/preview` and `POST /api/v1/sale-invoices` both use `Sales.Create`. The posting endpoint is idempotent and checks `ExpectedCatalogUnitPrice` and `ExpectedTotal`. Both services price from `ProductVariant.SalePrice` and require `Discounts.Apply` for manual discounts. The minimum-price override is owner-only via `Sales.SellBelowMinPrice`. `ProductVariant.WebPrice` is nullable. `WebPrice ?? SalePrice` is the Group 6 rule for web pricing.
- `SaleCalculator` distributes invoice discounts by largest remainder, with line number breaking ties. `Money` rounds amounts away from zero. `SaleReturnPreparation` reads stored line or serial net amounts. `/api/v1/sale-returns`, `/api/v1/exchanges` and `/api/v1/sale-invoices/{id}/cancel` already guard their writes with idempotency. Exchanges require both `SalesReturns.Create` and `Sales.Create`.
- `SaleMovementReader` and `FinanceReportReader` read the posted sale and return amounts. `FinancePostingTests` covers activation, transaction boundaries and balance consistency. Group 5's cutover history is available via `/api/v1/reports/finance/cutover-history`.

## Permissions and identity

| Area | Baseline |
| --- | --- |
| Staff administration | `ProductDiscounts` is Desktop CRUD. `WebDiscounts`, `Offers` and `Coupons` are Web CRUD. The catalog has no dedicated actions for campaign publication, coupon distribution or promotion reporting. The plan's permissions and new API routes remain proposals for later phases. |
| Staff sign-in | `/api/v1/auth` exposes `login`, `refresh`, `logout`, `change-password` and `me`. The login service reads `Users` for owner, desktop staff and web staff. Web client headers can select web refresh-cookie delivery. |
| Customer identity | `CustomerAccount` already has a unique `CustomerId` link to `Customer`, a unique email, and active and soft-delete state. It has no staff roles or permissions. Customer-facing login, cart and order routes are part of Group 9. Group 6's later web phases use the internal contracts in the plan for pricing and coupon eligibility. |
