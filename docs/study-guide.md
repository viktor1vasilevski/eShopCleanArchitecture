# Study guide – how to read this project

The other docs explain each part ([`architecture.md`](architecture.md)) and why it was decided ([`adr/`](adr/)). This
page gives the **reading order**. It is a set of tours. Each one follows one idea through the real code:

- **Why** – the problem, in two or three sentences.
- **Stops** – the files to open, in order, and what to notice in each.
- **Proof** – the test that keeps it true.
- **Try it** – break it on purpose, run the test and watch it fail, then undo the change (`git checkout -- <file>`).
  Every exercise was tried once (Phase 28): the named test really fails.

Read [`OVERVIEW.md`](OVERVIEW.md) first (what the shop is, and how it differs from eShopAzure). Then do the tours in
order; each one only needs the ones before it. Types are named, not line numbers: find them with *Go to definition* or
a search.

Commands for the exercises:

```powershell
dotnet test tests/eShopMonolith.Domain.Tests --filter "FullyQualifiedName~<TestName>"
dotnet test tests/eShopMonolith.Application.Tests --filter "FullyQualifiedName~<TestName>"
dotnet test tests/eShopMonolith.ArchitectureTests --filter "FullyQualifiedName~<TestName>"
dotnet test tests/eShopMonolith.IntegrationTests --filter "FullyQualifiedName~<TestName>"   # Docker Desktop must run
```

| # | Tour | You learn | Fails in |
|---|---|---|---|
| 1 | [A request end to end](#1-a-request-end-to-end-checkout) | the layers, one transaction | Application tests |
| 2 | [Rich entities and value objects](#2-rich-entities-and-value-objects) | rules in the entity, check before change | Domain tests |
| 3 | [Errors: `Result`, domain exceptions, validation](#3-errors-result-domain-exceptions-validation) | expected failure ≠ exception | Application tests |
| 4 | [Data access](#4-data-access-repositories-unit-of-work-ef-mapping) | repositories, unit of work, `Include` | Integration tests |
| 5 | [Concurrency](#5-concurrency-row-versions-and-row-locks) | row versions, stale forms, short row locks | Integration tests |
| 6 | [Outbox and background work](#6-transactional-outbox-and-background-work) | never lose an e-mail, never send it twice | Integration tests |
| 7 | [Security of the web app](#7-security-of-the-web-app) | CSP, cookies, 2FA, rate limits | Architecture tests |
| 8 | [MCP and OAuth](#8-mcp-server-and-oauth) | a second UI on the same use cases | Architecture tests |
| 9 | [Observability](#9-observability) | traces, metrics, what (not) to count | Application tests |
| 10 | [Tests](#10-the-tests-themselves) | the pyramid, rules as code | Architecture tests |
| 11 | [Azure](#11-azure-bicep-pipeline-managed-identity) | Bicep, pipeline, no secrets, cost | Bicep linter |
| 12 | [Search by meaning](#12-search-by-meaning) | embeddings, vectors in SQL, an AI service that may fail | Integration tests |
| 13 | [The shopping assistant](#13-the-shopping-assistant) | tools for a model, trust nothing it writes, limits and cost | Application tests |
| 14 | [Online payment](#14-online-payment) | two systems without a common transaction, steps that can be repeated | Integration tests |
| 15 | [A webhook](#15-a-webhook) | another system calls yours: who is speaking, and what to believe | Integration tests |

---

## 1. A request end to end (checkout)

**Why.** "Place an order" touches the basket, the stock, the order and an e-mail. In a plain monolith all of it is
saved in **one transaction**: everything or nothing. This tour shows the four layers and where each decision lives.
Explained in [`architecture.md` §1–2](architecture.md#1-layers-projects) and [ADR 0001](adr/0001-plain-monolith-one-dbcontext.md).

**Stops.**
1. [`CheckoutController`](../src/eShopMonolith.Web/Controllers/CheckoutController.cs) – thin: form → `CheckoutRequest`,
   call **one** service, map the `Result` to a redirect or the form again. No validator, no repository, no `DbContext`.
2. [`CheckoutRequestValidator`](../src/eShopMonolith.Application/Validations/Order/CheckoutRequestValidator.cs) – the
   *shape* of the input (friendly messages), run by the service as its first step. The real rules come later, in the
   domain.
3. [`CheckoutService`](../src/eShopMonolith.Application/Services/CheckoutService.cs) – the use case. Read the class
   comment, then follow `PlaceAsync` top to bottom: the validator, cheap checks, load, `Order.Place`, `basket.Clear()`, the
   outbox message, **one** `SaveChangesAsync`.
4. [`Order.Place`](../src/eShopMonolith.Domain/Entities/Order.cs) – checks every line before it changes anything; takes
   the stock; freezes name and price.
5. [`AppDbContext`](../src/eShopMonolith.Infrastructure/Context/AppDbContext.cs), the explicit
   `IUnitOfWork.SaveChangesAsync` – one `SaveChanges` = one transaction; SQL errors become `CommonErrors`.
6. [`ApplicationServiceCollectionExtensions`](../src/eShopMonolith.Application/Extensions/ApplicationServiceCollectionExtensions.cs)
   and [`Program.cs`](../src/eShopMonolith.Web/Program.cs) – how the pieces are wired (DI).

**Proof.** [`CheckoutServiceTests`](../tests/eShopMonolith.Application.Tests/Services/CheckoutServiceTests.cs)
(decisions, with fakes) and [`OrderingTests`](../tests/eShopMonolith.IntegrationTests/OrderingTests.cs) (the same
through the real database and pages).

**Try it.** In `CheckoutService`, delete the line `basket.Clear();`. Run
`Checkout_takes_stock_places_the_order_and_empties_the_basket_in_one_save` – it fails: the order exists, but the
customer could buy the same basket again.

---

## 2. Rich entities and value objects

**Why.** If any code can set `product.Stock = -3`, every caller must remember every rule. Here an entity can never be
in an invalid state: private setters, a factory, methods named after the intent. Explained in
[`architecture.md` §4](architecture.md#4-domain-model) and [ADR 0004](adr/0004-rich-entities-without-aggregates.md).

**Stops.**
1. [`Entity`](../src/eShopMonolith.Domain/Primitives/Entity.cs) and
   [`SequentialGuid`](../src/eShopMonolith.Domain/Primitives/SequentialGuid.cs) – the id exists before saving, and
   sorts like SQL Server sorts ([ADR 0009](adr/0009-sequential-guid-ids.md)).
2. [`ValueObject`](../src/eShopMonolith.Domain/Primitives/ValueObject.cs),
   [`StockQuantity`](../src/eShopMonolith.Domain/ValueObjects/StockQuantity.cs),
   [`UnitPrice`](../src/eShopMonolith.Domain/ValueObjects/UnitPrice.cs) – validation in `Create`; a change replaces
   the whole value.
3. [`Product`](../src/eShopMonolith.Domain/Entities/Product.cs) – `Create`, `ChangePrice`, `DecreaseStock`,
   `Deactivate`: each rule in one place.
4. [`Order`](../src/eShopMonolith.Domain/Entities/Order.cs) and
   [`OrderLine`](../src/eShopMonolith.Domain/Entities/OrderLine.cs) – the order owns its lines (no aggregates, but
   ownership); the status machine in the class comment; `Cancel` gives the stock back.
5. [`PriceCalculator`](../src/eShopMonolith.Domain/Services/PriceCalculator.cs) – a pure domain service: best
   discount wins, no database.

**Proof.** [`OrderTests`](../tests/eShopMonolith.Domain.Tests/Entities/OrderTests.cs),
[`ProductTests`](../tests/eShopMonolith.Domain.Tests/Entities/ProductTests.cs), and
[`DomainConventionTests`](../tests/eShopMonolith.ArchitectureTests/DomainConventionTests.cs) (no public setters, no
public constructors).

**Try it.** In `Order.Place`, delete the stock check inside the first loop (`if (Quantity.Create(quantity).Value >
product.Stock.Value) throw …`). Run `Not_enough_stock_changes_no_product` – it fails: the first product's stock is
taken before the second line fails. "Check everything, then change" is the rule that broke.

---

## 3. Errors: `Result`, domain exceptions, validation

**Why.** "Out of stock" is not a bug; a `NullReferenceException` is. The project keeps them apart: expected failures
are values (`Result`), broken domain rules are a `DomainException` turned into a `Result` at the boundary, and only
real bugs stay exceptions. Explained in [ADR 0006](adr/0006-result-validation-domain-exceptions.md).

**Stops.**
1. [`Result`](../src/eShopMonolith.Application/Responses/Shared/Result.cs),
   [`Result<T>`](../src/eShopMonolith.Application/Responses/Shared/ResultOfT.cs),
   [`Error`](../src/eShopMonolith.Application/Responses/Shared/Error.cs) – an error is a code plus a message.
2. [`OrderErrors`](../src/eShopMonolith.Application/Constants/OrderErrors.cs) and
   [`CommonErrors`](../src/eShopMonolith.Application/Constants/CommonErrors.cs) – every expected failure has a name.
3. [`DomainException`](../src/eShopMonolith.Domain/Exceptions/DomainException.cs),
   [`DomainErrorCodes`](../src/eShopMonolith.Domain/Exceptions/DomainErrorCodes.cs) – how the domain says "no".
4. [`DomainResult.Try`](../src/eShopMonolith.Application/Helpers/DomainResult.cs) – the boundary: catches *only*
   `DomainException`.
5. [`ValidationError`](../src/eShopMonolith.Application/Responses/Shared/ValidationError.cs) and
   [`ValidatorExtensions.CheckAsync`](../src/eShopMonolith.Application/Validations/ValidatorExtensions.cs) – the use
   case checks its own request first; the answer is an `Error` with one message per field.
6. [`ModelStateExtensions`](../src/eShopMonolith.Web/Extensions/ModelStateExtensions.cs) – a `Result` error on the form,
   a `ValidationError` next to its fields.
7. [`GlobalExceptionHandler`](../src/eShopMonolith.Web/ErrorHandling/GlobalExceptionHandler.cs) – the safety net: an
   escaped `DomainException` is a 400, anything else a 500 with a trace id and no internals.
8. [`ErrorPages`](../src/eShopMonolith.Web/ErrorHandling/ErrorPages.cs) – an error page must not need what is broken: no menu, no
   sign-in, no database. And an error the shop can explain (the free database is used up) says so, with a 503 and a date.

(../tests/eShopMonolith.ArchitectureTests/RequestValidationTests.cs),
[`ExceptionHandlingTests`](../tests/eShopMonolith.IntegrationTests/ExceptionHandlingTests.cs).

**Try it.** In `BasketService.AddAsync`, replace the three lines `var added = DomainResult.Try(…); if
(added.IsFailure) return added;` with a plain `basket.AddItem(product, quantity);`. Run
`A_hidden_product_cannot_be_added` – it fails with an exception instead of a failed `Result`. In the running app the
customer would see the generic error page instead of a message next to the product.

---

## 4. Data access: repositories, unit of work, EF mapping

**Why.** Application must not know EF Core, so it can be tested with fakes and the queries stay in one layer. Most
entities need only a generic repository; a specific one exists only where an entity must be loaded **with** its
children. Explained in [`architecture.md` §3](architecture.md#3-data-access-decision-1) and
[ADR 0003](adr/0003-repositories-and-unit-of-work.md).

**Stops.**
1. [`IRepository<T>`](../src/eShopMonolith.Application/Interfaces/IRepository.cs) and
   [`IUnitOfWork`](../src/eShopMonolith.Application/Interfaces/IUnitOfWork.cs) – the ports; filters and projections are
   plain LINQ expressions.
2. [`Repository<T>`](../src/eShopMonolith.Infrastructure/Repositories/Repository.cs) – reads are not tracked and
   projected; default order by id.
3. [`OrderRepository`](../src/eShopMonolith.Infrastructure/Repositories/OrderRepository.cs) – why it exists:
   `Include(Lines).ThenInclude(Product)`, the owner in the query, the order number from a SQL sequence.
4. [`OrderConfiguration`](../src/eShopMonolith.Infrastructure/Configurations/OrderConfiguration.cs) and
   [`ProductConfiguration`](../src/eShopMonolith.Infrastructure/Configurations/ProductConfiguration.cs) – owned types
   for value objects, CHECK constraints, the row version.
5. [`Migrations/`](../src/eShopMonolith.Infrastructure/Migrations/) – one set for the one context; never edited once on
   `main` ([`deployment.md`](deployment.md#4-migrations-in-azure)).
6. [`AuditInterceptor`](../src/eShopMonolith.Infrastructure/Interceptors/AuditInterceptor.cs) – timestamps set by the
   persistence layer, not by the domain.
7. [`ProductImageFiles`](../src/eShopMonolith.Application/Services/ProductImageFiles.cs) – the one place with two
   stores and no shared transaction: write the new file, save, then delete the old one. A file chosen on the form waits
   under `temp/` until Save ([ADR 0016](adr/0016-staged-image-uploads.md)).

**Proof.** [`RepositoryTests`](../tests/eShopMonolith.IntegrationTests/RepositoryTests.cs),
[`UnitOfWorkTransactionTests`](../tests/eShopMonolith.IntegrationTests/UnitOfWorkTransactionTests.cs),
[`LayerDependencyTests`](../tests/eShopMonolith.ArchitectureTests/LayerDependencyTests.cs) (no EF Core in Application),
[`ProductServiceTests`](../tests/eShopMonolith.Application.Tests/Services/ProductServiceTests.cs)
(`A_failed_save_deletes_the_new_file_and_keeps_the_staged_one_for_another_try`),
[`ProductImageTests`](../tests/eShopMonolith.IntegrationTests/ProductImageTests.cs)
(`A_chosen_image_survives_a_form_error_and_is_saved_with_the_corrected_form`).

**Try it.** In `OrderRepository`, delete `.ThenInclude(l => l.Product)`. Run
`OrderingTests.Cancelling_gives_the_stock_back` – it fails: the lines are loaded without their products, so
`Order.Cancel` cannot give the stock back (and says so instead of silently doing nothing).

---

## 5. Concurrency (row versions and row locks)

**Why.** Two admins open the same product; both save. Without a check the second silently overwrites the first. Two
customers buy the last unit; without a check both win. A row version makes the second save fail instead. Explained in
[`architecture.md` §4](architecture.md#4-domain-model) and [ADR 0010](adr/0010-optimistic-concurrency-rowversion.md).

**Stops.**
1. [`ProductConfiguration`](../src/eShopMonolith.Infrastructure/Configurations/ProductConfiguration.cs) – a shadow
   `RowVersion` property: the domain does not know it.
2. [`ProductRepository`](../src/eShopMonolith.Infrastructure/Repositories/ProductRepository.cs) and
   `Repository.TrySetRowVersion` – the token from the form becomes the original value EF compares.
3. [`ProductService.UpdateAsync`](../src/eShopMonolith.Application/Services/ProductService.cs) – the form carries the
   token; the rule "every form that overwrites what was read carries the token".
4. [`CheckoutService`](../src/eShopMonolith.Application/Services/CheckoutService.cs) – no token here: the product is
   read and saved within milliseconds of one request. There, *pessimistic* is the better fit:
   [`ProductRowLocks`](../src/eShopMonolith.Infrastructure/Repositories/ProductRowLocks.cs) locks the products before
   they are read, so another stock change waits instead of failing this one ([ADR 0013](adr/0013-short-row-locks-for-stock-changes.md)).
   Optimistic across a person's think time (a form), pessimistic inside one request.
5. [`ProductService.AddStockAsync`](../src/eShopMonolith.Application/Services/ProductService.cs) – the same stock, sent as a
   *change* ("20 more") instead of a *new value*. No token: it is right whatever was sold meanwhile. But "stock is 25"
   can be repeated without harm and "20 more" cannot: see `isCommitted` there and `data-submit-once` in
   [`site.js`](../src/eShopMonolith.Web/wwwroot/js/site.js).

**Proof.** [`CatalogPersistenceTests`](../tests/eShopMonolith.IntegrationTests/CatalogPersistenceTests.cs)
(`Second_save_with_a_stale_token_is_a_concurrency_conflict`),
[`OrderingTests`](../tests/eShopMonolith.IntegrationTests/OrderingTests.cs)
(`Two_stock_changes_from_the_same_version_only_the_first_is_saved`,
`Another_save_of_a_product_waits_for_the_checkouts_lock_instead_of_failing_the_checkout`,
`Adding_stock_waits_for_a_checkout_and_adds_to_what_it_leaves`),
[`FailurePathTests`](../tests/eShopMonolith.IntegrationTests/FailurePathTests.cs)
(`Added_stock_whose_commit_answer_is_lost_is_added_once`).

**Try it.** In `ProductService.UpdateAsync`, delete the check `if (!products.TrySetConcurrencyToken(…)) return …;`.
Run `Second_save_with_a_stale_token_is_a_concurrency_conflict` – it fails: the second admin's price wins and the
first one's change is lost without anybody noticing.
(Removing `.IsRowVersion()` from the mapping is no good exercise: the model then differs from the migrations, and
every integration test stops at start-up with *PendingModelChangesWarning* – which is itself worth seeing once.)

**Try it, too.** In `ProductRowLocks`, delete `WITH (UPDLOCK, ROWLOCK) `. Run `OrderingTests`: the race for the last
unit ends in "try again" instead of "out of stock", and the admin's rename no longer waits – it goes through and
makes the checkout fail.

**And try this.** In `ProductService.AddStockAsync`, delete the `isCommitted:` line. Run
`Added_stock_whose_commit_answer_is_lost_is_added_once` – 45 in stock instead of 25.

---

## 6. Transactional outbox and background work

**Why.** "Save the order, then send the e-mail" loses the e-mail when the app crashes in between; "send, then save"
sends an e-mail for an order that may never be saved. The outbox saves the e-mail **as a row in the same
transaction**, and a background loop sends it – at least once, never twice by two instances, and without waking the
serverless database for nothing. Explained in
[`architecture.md` → Order e-mails](architecture.md#order-e-mails--transactional-outbox),
[ADR 0007](adr/0007-transactional-outbox-in-the-web-app.md) and [ADR 0008](adr/0008-signal-driven-background-work.md).

**Stops.**
1. [`OrderEventRecorder`](../src/eShopMonolith.Application/Services/OrderEventRecorder.cs) – adds the message to the
   same unit of work as the order change.
2. [`OutboxMessage`](../src/eShopMonolith.Domain/Entities/OutboxMessage.cs) – attempts, back-off, lease, given up.
3. [`OutboxSignalInterceptor`](../src/eShopMonolith.Infrastructure/Interceptors/OutboxSignalInterceptor.cs) – wakes
   the background work only **after the commit**.
4. [`BackgroundWorkService`](../src/eShopMonolith.Infrastructure/Background/BackgroundWorkService.cs) – waits in
   memory: signal, known retry, or a sweep only while the database is awake anyway;
   [`FailureBackoff`](../src/eShopMonolith.Infrastructure/Background/FailureBackoff.cs) for a round that keeps failing.
5. [`OutboxRepository`](../src/eShopMonolith.Infrastructure/Repositories/OutboxRepository.cs) – the claim: one SQL
   statement with `UPDLOCK, READPAST, ROWLOCK` that writes a lease.
6. [`OutboxProcessor`](../src/eShopMonolith.Application/Services/OutboxProcessor.cs) and
   [`OrderEmailComposer`](../src/eShopMonolith.Application/Services/OrderEmailComposer.cs) – send, save after each
   message, retry later on failure.

**Proof.** [`OutboxTests`](../tests/eShopMonolith.IntegrationTests/OutboxTests.cs),
[`BackgroundWorkTests`](../tests/eShopMonolith.IntegrationTests/BackgroundWorkTests.cs),
[`BackgroundFailureBackoffTests`](../tests/eShopMonolith.IntegrationTests/BackgroundFailureBackoffTests.cs),
[`OutboxProcessorTests`](../tests/eShopMonolith.Application.Tests/Services/OutboxProcessorTests.cs).

**Try it.** In `OutboxRepository`'s claim SQL, delete the line
`AND ([LockedUntilUtc] IS NULL OR [LockedUntilUtc] < @now)`. Run
`Processors_running_at_the_same_time_send_every_message_exactly_once` – it fails: the locks last only for the
statement, so without the lease a second processor claims the same message a moment later and the customer gets the
e-mail twice.

---

## 7. Security of the web app

**Why.** The shop has customers' addresses and an admin who can change prices. The defaults are not enough: a strict
Content Security Policy, hardened cookies, rate limits, 2FA for the admin and no user enumeration. Explained in
[`architecture.md` §6–7](architecture.md#7-web).

**Stops.**
1. [`SecurityHeaders`](../src/eShopMonolith.Web/Security/SecurityHeaders.cs) – the CSP: `'self'` only, so views have
   no inline code (see [`site.js`](../src/eShopMonolith.Web/wwwroot/js/site.js) for `data-confirm`).
2. [`AuthCookieExtensions`](../src/eShopMonolith.Web/Extensions/AuthCookieExtensions.cs) – `Secure`, `HttpOnly`,
   `SameSite`; the security stamp is checked every 5 minutes
   ([`InfrastructureServiceCollectionExtensions`](../src/eShopMonolith.Infrastructure/Extensions/InfrastructureServiceCollectionExtensions.cs)),
   so a blocked customer is signed out soon.
3. [`RateLimitingExtensions`](../src/eShopMonolith.Web/Extensions/RateLimitingExtensions.cs) – per IP for sign-in, per
   customer for orders and reviews.
4. [`AdminControllerBase`](../src/eShopMonolith.Web/Areas/Admin/Controllers/AdminControllerBase.cs) – the admin area
   requires `amr = mfa`; [`ShopSignInManager`](../src/eShopMonolith.Infrastructure/Identity/ShopSignInManager.cs) and
   [`TwoFactorService`](../src/eShopMonolith.Infrastructure/Services/TwoFactorService.cs) for the second factor.
5. [`AccountService`](../src/eShopMonolith.Application/Services/AccountService.cs) – the account rules behind the
   [`IIdentityAccounts`](../src/eShopMonolith.Application/Interfaces/IIdentityAccounts.cs) port; "forgot password"
   answers the same for every address.
6. The dashboard charts ([`_SalesChart`](../src/eShopMonolith.Web/Areas/Admin/Views/Dashboard/_SalesChart.cshtml),
   [`_DonutChart`](../src/eShopMonolith.Web/Areas/Admin/Views/Dashboard/_DonutChart.cshtml)) – charts under the same
   CSP without a library: SVG drawn on the server sizes its marks with attributes (`height`, `stroke-dasharray`), not
   `style`; [`dashboard-charts.js`](../src/eShopMonolith.Web/wwwroot/js/admin/dashboard-charts.js) moves the tooltip
   through the CSSOM, which the CSP allows.

**Proof.** [`RazorContentSecurityPolicyTests`](../tests/eShopMonolith.ArchitectureTests/RazorContentSecurityPolicyTests.cs),
[`SecurityHeadersTests`](../tests/eShopMonolith.IntegrationTests/SecurityHeadersTests.cs),
[`WebHardeningTests`](../tests/eShopMonolith.IntegrationTests/WebHardeningTests.cs),
[`AdminTwoFactorTests`](../tests/eShopMonolith.IntegrationTests/AdminTwoFactorTests.cs).

**Try it.** Add `<script>alert(1)</script>` at the end of
[`Views/Home/Privacy.cshtml`](../src/eShopMonolith.Web/Views/Home/Privacy.cshtml). Run
`Views_have_no_inline_scripts` – it fails before any browser would have blocked the script silently.

---

## 8. MCP server and OAuth

**Why.** Claude can manage the shop through the MCP endpoint. That is a **second user interface**, not a second
application: a tool calls the same Application service as an admin page, with the same rules, transaction, outbox
and audit trail. The shop is its own OAuth server, so Claude never sees a password. The whole picture:
[`mcp-server.md`](mcp-server.md); decisions in [ADR 0012](adr/0012-mcp-server-in-the-web-app.md).

**Stops.**
1. [`CategoryTools`](../src/eShopMonolith.Web/Mcp/Tools/CategoryTools.cs) – a tool is a thin adapter: describe,
   call one service, map the `Result` ([`ToolResults`](../src/eShopMonolith.Web/Mcp/ToolResults.cs)).
2. [`McpExtensions`](../src/eShopMonolith.Web/Mcp/McpExtensions.cs) – off unless `Mcp:Enabled`; an authorization
   policy that names the OAuth scheme, so a token means nothing outside `/mcp`.
3. [`McpOAuthExtensions`](../src/eShopMonolith.Web/Mcp/OAuth/McpOAuthExtensions.cs) and
   [`AuthorizationController`](../src/eShopMonolith.Web/Controllers/AuthorizationController.cs) – OpenIddict, the
   consent page, PKCE.
4. [`McpOAuthAuthenticationHandler`](../src/eShopMonolith.Web/Mcp/OAuth/McpOAuthAuthenticationHandler.cs) and
   [`AdminLookup`](../src/eShopMonolith.Infrastructure/Services/AdminLookup.cs) – every call runs as the admin who
   approved, checked again each time.

**Proof.** [`McpConventionTests`](../tests/eShopMonolith.ArchitectureTests/McpConventionTests.cs),
[`McpTests`](../tests/eShopMonolith.IntegrationTests/McpTests.cs),
[`McpOAuthTests`](../tests/eShopMonolith.IntegrationTests/McpOAuthTests.cs).

**Try it.** In `CategoryTools`, remove `[Description("Page number, starting at 1.")]` from the `page` parameter. Run
`Every_tool_and_every_parameter_is_described` – it fails: a parameter Claude cannot understand is a parameter it will
guess.

---

## 9. Observability

**Why.** In Azure you cannot attach a debugger. Traces show what one request did; metrics show how often something
happens. The code is instrumented once with plain .NET types; *where* the data goes is configuration. Explained in
[`architecture.md` → Observability](architecture.md#observability-phase-9).

**Stops.**
1. [`ShopTelemetry`](../src/eShopMonolith.Application/Diagnostics/ShopTelemetry.cs) – one `ActivitySource`; a failed
   `Result` marks the span with its error code.
2. [`ShopMetrics`](../src/eShopMonolith.Application/Diagnostics/ShopMetrics.cs) – counters through `IMeterFactory`.
3. [`OrderService.CancelAsync`](../src/eShopMonolith.Application/Services/OrderService.cs) – a metric is counted only
   **after** a successful save.
4. [`ObservabilityExtensions`](../src/eShopMonolith.Web/Observability/ObservabilityExtensions.cs) and
   [`DropParentlessClientSpansSampler`](../src/eShopMonolith.Web/Observability/DropParentlessClientSpansSampler.cs) –
   the exporter by configuration; less noise, less cost.

**Proof.** [`OrderServiceTests`](../tests/eShopMonolith.Application.Tests/Services/OrderServiceTests.cs),
[`CheckoutServiceTests`](../tests/eShopMonolith.Application.Tests/Services/CheckoutServiceTests.cs),
[`ObservabilityTests`](../tests/eShopMonolith.IntegrationTests/ObservabilityTests.cs).

**Try it.** In `OrderService.CancelAsync`, remove `if (saved.IsSuccess)` so the metric is always counted. Run
`A_cancellation_that_fails_to_save_is_not_counted` – it fails: the dashboard would count a cancellation that was
rolled back.

---

## 10. The tests themselves

**Why.** Five test projects, each for a different question: is the rule right (Domain), is the decision right
(Application with fakes), does it hold in SQL Server and through the pages (Integration), does it work in a real
browser with its JavaScript and CSP (Browser), and is the architecture still the one in the docs (Architecture). Explained in [`testing.md`](testing.md) and
[ADR 0002](adr/0002-clean-architecture-enforced-by-tests.md).

**Stops.**
1. [`FakeRepository<T>`](../tests/eShopMonolith.Application.Tests/Fakes/FakeRepository.cs) – the services' own LINQ,
   run on a list; read [`testing.md`](testing.md) for what fakes cannot prove.
2. [`EShopWebApplicationFactory`](../tests/eShopMonolith.TestSupport/EShopWebApplicationFactory.cs)
   – the real app on a SQL Server and Azurite in Docker (Testcontainers).
3. [`ShopInBrowser`](../tests/eShopMonolith.E2ETests/ShopInBrowser.cs) – the same host on Kestrel over HTTPS, and
   Chromium; every browser test fails on a console error, so a CSP violation cannot pass unseen.
   [`McpConsentTests`](../tests/eShopMonolith.E2ETests/McpConsentTests.cs) is the Phase 24 bug as a test.
   [`CustomerTests`](../tests/eShopMonolith.E2ETests/CustomerTests.cs) and
   [`LayoutTests`](../tests/eShopMonolith.E2ETests/LayoutTests.cs) cover what only a browser runs: the confirm dialog,
   client-side validation (counting requests: nothing is sent) and the phone menus.
4. [`LayerDependencyTests`](../tests/eShopMonolith.ArchitectureTests/LayerDependencyTests.cs),
   [`WebConventionTests`](../tests/eShopMonolith.ArchitectureTests/WebConventionTests.cs),
   [`ImplementationVisibilityTests`](../tests/eShopMonolith.ArchitectureTests/ImplementationVisibilityTests.cs) – the
   rules of [`architecture.md` §8](architecture.md#8-rules-enforced-by-tests) as code.
5. [`DocumentationPathTests`](../tests/eShopMonolith.ArchitectureTests/DocumentationPathTests.cs) – keeps the paths in
   this guide alive.

**Try it.** Make [`ReviewModerationService`](../src/eShopMonolith.Application/Services/ReviewModerationService.cs)
`public` instead of `internal`. Run `Application_service_implementations_are_internal` – it fails: a public class
invites `new ReviewModerationService(...)` past DI.

**Try it, too.** In [`SecurityHeaders`](../src/eShopMonolith.Web/Security/SecurityHeaders.cs), make `PolicyFor` always
return `policy` (Phase 24's bug). Run `dotnet test tests/eShopMonolith.E2ETests`: `McpConsentTests` fails, with Chrome's
own CSP error from the consent page in the message, and the trace shows the click that went nowhere. Every HTTP test
stays green.

---

## 11. Azure: Bicep, pipeline, managed identity

**Why.** The app runs on Azure's free tiers with no passwords anywhere: the app reaches SQL, Blob Storage, Key Vault
and e-mail with its managed identity, everything is created by Bicep, and only the pipeline deploys. Explained in
[`deployment.md`](deployment.md), [`azure-setup.md`](azure-setup.md) and
[ADR 0011](adr/0011-azure-free-tier-managed-identity.md).

**Stops.**
1. [`infra/main.bicep`](../infra/main.bicep) – every resource, every app setting, the role assignments; the costs in
   the comments.
2. [`azure-pipelines.yml`](../azure-pipelines.yml) – build, Bicep build + lint (warnings fail), tests, then deploy:
   migrations, SQL access, restart, smoke test.
3. [`AzureCredentialExtensions`](../src/eShopMonolith.Infrastructure/Extensions/AzureCredentialExtensions.cs) and
   [`KeyVaultExtensions`](../src/eShopMonolith.Web/Extensions/KeyVaultExtensions.cs) – managed identity in Azure,
   your own sign-in locally.
4. [`scripts/grant-sql-access.cs`](../scripts/grant-sql-access.cs) – the app's identity becomes a SQL user (no SQL
   password exists).
5. [`HealthCheckExtensions`](../src/eShopMonolith.Web/Extensions/HealthCheckExtensions.cs) – `/health/ready` with a
   key, so no stranger can keep the serverless database awake (and billed).

**Proof.** The pipeline's "Check infrastructure" step, and
[`ReadinessKeyTests`](../tests/eShopMonolith.IntegrationTests/ReadinessKeyTests.cs).

**Try it.** In `infra/main.bicep`, give the `@secure()` parameter `healthReadyKey` a default value
(`param healthReadyKey string = 'a-default-key-that-is-long-enough-123'`). Run `az bicep lint --file infra/main.bicep`
– it warns `secure-parameter-default`, and the pipeline fails on any warning: a secret in the repository never reaches
`main`.

---

## 12. Search by meaning

**Why.** A customer types what they need ("something warm for winter"), not the product's name. An embedding model
turns texts into vectors that are close when their meanings are; SQL Server keeps one vector per product and measures
the distance. The model is an outside service, so the search must work without it. Explained in
[`architecture.md` → Search by meaning](architecture.md#search-by-meaning-phase-41) and
[ADR 0017](adr/0017-search-by-meaning-in-the-database.md).

**Stops.**
1. [`ProductSearchText`](../src/eShopMonolith.Application/Helpers/ProductSearchText.cs) – what a product's meaning is
   made of, as an expression that SQL can run too.
2. [`ProductSearchIndexer`](../src/eShopMonolith.Application/Services/ProductSearchIndexer.cs) and
   [`ProductSearchIndex`](../src/eShopMonolith.Infrastructure/Search/ProductSearchIndex.cs) – stale = the stored text is
   not today's text; one call to the model per 50 products.
3. [`ProductSearchEmbedding`](../src/eShopMonolith.Infrastructure/Search/ProductSearchEmbedding.cs) – the `vector(1536)`
   column, in a table of its own.
4. [`CatalogService`](../src/eShopMonolith.Application/Services/CatalogService.cs) – the 2-second timeout and the
   fallback to names; [`ProductRepository.SearchCatalogAsync`](../src/eShopMonolith.Infrastructure/Repositories/ProductRepository.cs)
   – name match **or** `VECTOR_DISTANCE`, names first.
5. [`AzureOpenAiClients`](../src/eShopMonolith.Infrastructure/AzureOpenAi/AzureOpenAiClients.cs) – an Entra token instead of
   a key.

**Proof.** [`SemanticSearchTests`](../tests/eShopMonolith.IntegrationTests/SemanticSearchTests.cs) (with
[`FakeTextEmbedder`](../tests/eShopMonolith.TestSupport/FakeTextEmbedder.cs)),
[`CatalogServiceSearchTests`](../tests/eShopMonolith.Application.Tests/Services/CatalogServiceSearchTests.cs), and by
hand [`SearchQualityTests`](../tests/eShopMonolith.AiQualityTests/SearchQualityTests.cs) against the real model.

**Try it.** In `ProductRepository.SearchCatalogAsync`, change `where nameMatches || distance <= maxDistance` to
`where nameMatches`. Run `SemanticSearchTests` – seven tests fail: "warm" no longer finds the wool jacket. The four
that still pass (hidden products, row version, delete, the fallback) never depended on the distance.

---

## 13. The shopping assistant

**Why.** A customer describes what they want ("a gift for my grandmother under 30") and a chat model suggests products.
A model invents things, may be talked into anything and costs money per message, so the shop decides what it is
allowed to do: find products with the shop's own read-only use case, show only products a tool returned, as cards from
the database, and count only what was answered. Explained in
[`architecture.md` → The shopping assistant](architecture.md#the-shopping-assistant-phase-42) and
[ADR 0018](adr/0018-shopping-assistant.md).

**Stops.**
1. [`ShoppingAssistant`](../src/eShopMonolith.Application/Services/ShoppingAssistant.cs) – the checks before the model
   (request, e-mail, daily limit) and after it (only shown products, at most five cards), the 30-second timeout.
2. [`AssistantTools`](../src/eShopMonolith.Application/Services/AssistantTools.cs) – the tools over `ICatalogService`,
   so a hidden product cannot reach the model; it remembers what it returned.
3. [`AssistantUsage`](../src/eShopMonolith.Domain/Entities/AssistantUsage.cs) – the daily counter as an entity: it
   refuses to count past the limit.
4. [`AzureOpenAiAssistantModel`](../src/eShopMonolith.Infrastructure/Assistant/AzureOpenAiAssistantModel.cs) and
   [`AssistantInstructions`](../src/eShopMonolith.Infrastructure/Assistant/AssistantInstructions.cs) – the tool loop,
   short refs (`P1`) instead of ids, a structured answer, the content filter.
5. [`assistant.js`](../src/eShopMonolith.Web/wwwroot/js/assistant.js) – the conversation in the tab only, everything
   shown with `textContent`.

**Proof.** [`ShoppingAssistantTests`](../tests/eShopMonolith.Application.Tests/Services/ShoppingAssistantTests.cs),
[`AssistantTests`](../tests/eShopMonolith.IntegrationTests/AssistantTests.cs) (with
[`FakeAssistantModel`](../tests/eShopMonolith.TestSupport/FakeAssistantModel.cs)), the browser's
[`AssistantTests`](../tests/eShopMonolith.E2ETests/AssistantTests.cs), and by hand
[`AssistantQualityTests`](../tests/eShopMonolith.AiQualityTests/AssistantQualityTests.cs) against the real model.

**Try it.** In `AssistantTools.Show`, delete the line `_shown[product.Id] = product;`. Run `ShoppingAssistantTests` –
four tests fail: without the memory of what the tools returned, no id from the model becomes a card. The shop never
trusts an id only because the model wrote it.

---

## 14. Online payment

**Why.** The shop's database and PayPal share no transaction: the shop can roll back, PayPal cannot. The answer to "take
the money" may get lost, the customer may close the browser, a cancel may cross with the payment. The answer is not a
cleverer transaction but steps that are saved one by one and can be repeated. Explained in
[`architecture.md` → Online payment](architecture.md#online-payment-phase-47) and
[ADR 0019](adr/0019-online-payment-behind-a-port.md).

**Stops.**
1. [`Payment`](../src/eShopMonolith.Domain/Entities/Payment.cs) and
   [`Order`](../src/eShopMonolith.Domain/Entities/Order.cs) (`ConfirmPayment`, `ExpirePayment`, `Cancel`) – where the money
   can be, and that late money is recorded instead of refused.
2. [`IPaymentGateway`](../src/eShopMonolith.Application/Interfaces/IPaymentGateway.cs) – the port and its two rules: every
   call may be repeated, and a failure means "we do not know".
3. [`PaymentService`](../src/eShopMonolith.Application/Services/PaymentService.cs) and
   [`PaymentCollector`](../src/eShopMonolith.Application/Services/PaymentCollector.cs) – ask, capture, record; what
   happens when somebody else was faster.
4. [`PaymentProcessor`](../src/eShopMonolith.Application/Services/PaymentProcessor.cs) and
   [`PaymentRefunder`](../src/eShopMonolith.Application/Services/PaymentRefunder.cs) – what the background work finishes
   when nobody comes back.
5. [`PayPalGateway`](../src/eShopMonolith.Infrastructure/Payments/PayPalGateway.cs) and
   [`PayPalMessages`](../src/eShopMonolith.Infrastructure/Payments/PayPalMessages.cs) – PayPal's words translated into
   ours; the payer's personal data is not even read.
6. [`PaymentsController`](../src/eShopMonolith.Web/Controllers/PaymentsController.cs) – there and back; the return page
   believes the provider, not the browser.
7. Pay by card ([ADR 0020](adr/0020-card-fields-of-the-provider.md)): `AllowsCharge` in `PayPalMessages` – the bank could not confirm the
   customer, PayPal would still take the money, so our server refuses; `AllowEmbeddedSite` in
   [`SecurityHeaders`](../src/eShopMonolith.Web/Security/SecurityHeaders.cs) – a foreign script on one page only;
   [`card-payment.js`](../src/eShopMonolith.Web/wwwroot/js/card-payment.js) – a page that never sees the card it takes.

**Proof.** [`PaymentFlowTests`](../tests/eShopMonolith.IntegrationTests/PaymentFlowTests.cs) (crossings and lost answers),
[`PayPalGatewayTests`](../tests/eShopMonolith.IntegrationTests/PayPalGatewayTests.cs) (with
[`FakePayPal`](../tests/eShopMonolith.TestSupport/FakePayPal.cs)),
[`PaymentServiceTests`](../tests/eShopMonolith.Application.Tests/Services/PaymentServiceTests.cs), and the browser's
[`PaymentTests`](../tests/eShopMonolith.E2ETests/PaymentTests.cs) and
[`CardPaymentTests`](../tests/eShopMonolith.E2ETests/CardPaymentTests.cs), with a bank on another site.

**Try it.** In `PayPalGateway.RefundAsync`, delete the two lines that return `Refunded` when the capture's status is already
`"REFUNDED"`. Run `Money_that_is_already_back_is_not_sent_again` – it fails: PayPal forgets a request id after some hours,
so a refund repeated the next day would be a second refund.

Or for cards: in `PayPalAuthentication.AllowsCharge`, change `_ => false` to `_ => true`. Run
`Nobody_takes_the_money_of_a_card_the_bank_did_not_confirm` – it fails three times: the page, the webhook and the background work would
each have charged the card.

---

## 15. A webhook

**Why.** The customer approved the payment and the phone died. Nobody comes back, and asking PayPal every minute would keep the
database awake. So PayPal calls the shop. But the address is public: anybody can send "order 5 is paid". And messages get
lost, repeated and mixed up. Explained in [`architecture.md` → Online payment](architecture.md#online-payment-phase-47) and
[ADR 0019](adr/0019-online-payment-behind-a-port.md); the keys in Azure in [`azure-setup.md`](azure-setup.md#paypal-phase-48).

**Stops.**
1. [`PaymentWebhook`](../src/eShopMonolith.Web/Webhooks/PaymentWebhook.cs) – the public address: a size limit that does not believe the
   sender, a rate limit, and status codes that tell PayPal whether to send the message again.
2. [`PaymentNotificationService`](../src/eShopMonolith.Application/Services/PaymentNotificationService.cs) – the order of the
   steps: first who is speaking, then the database. The message only names a payment; `PaymentCollector` from tour 14 does the rest.
3. [`PayPalNotificationReader`](../src/eShopMonolith.Infrastructure/Payments/PayPalNotificationReader.cs) – PayPal is asked
   "did you send this?". Three answers, not two: yes, no, and "we do not know".
4. [`RawJsonConverter`](../src/eShopMonolith.Infrastructure/Payments/RawJsonConverter.cs) – why the message is passed on byte by byte.
5. [`ProgramAddressExtensions`](../src/eShopMonolith.Web/Extensions/ProgramAddressExtensions.cs) – a program wants a status code, not a page.

**Proof.** [`PayPalWebhookTests`](../tests/eShopMonolith.IntegrationTests/PayPalWebhookTests.cs) (over HTTP: twice, crossing with the
customer, invented, too large, without a database),
[`PayPalNotificationTests`](../tests/eShopMonolith.IntegrationTests/PayPalNotificationTests.cs) and
[`PaymentNotificationServiceTests`](../tests/eShopMonolith.Application.Tests/Services/PaymentNotificationServiceTests.cs).

**Try it.** In `RawJsonConverter.Write`, read the message and write it again instead of passing it on:
`JsonDocument.Parse(value).RootElement.WriteTo(writer);`. Run `The_message_reaches_PayPal_letter_by_letter` – it fails: it is the same
JSON, but no longer the same text, and the signature is over the text.

---

## After the tours
- The history of each part, with the alternatives that were rejected: [`prompts/`](prompts/), one plan per phase.
- The modular version of the same shop, to compare: eShopAzure (`D:\repos\eShopAzure`).
- Adding something new: "Where new code goes" in [`CLAUDE.md`](../CLAUDE.md) and
  [`ways-of-working.md`](ways-of-working.md).
