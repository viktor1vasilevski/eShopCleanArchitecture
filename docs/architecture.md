# Architecture

eShopMonolith is a **plain monolith**: one ASP.NET Core MVC app, one database context, one transaction per use
case. Inside, it follows **Clean Architecture** (dependencies point inwards) and DDD tactical patterns
**without aggregates**. The decisions behind it: [`adr/`](adr/). Where it runs in Azure (topology, pipeline,
configuration): [`deployment.md`](deployment.md). Compare with [eShopAzure](../../eShopAzure/docs/architecture.md), the modular version of
the same shop.

## 1. Layers (projects)

```
eShopMonolith.Web ──► eShopMonolith.Infrastructure ──► eShopMonolith.Application ──► eShopMonolith.Domain
        └──────────────────────────────────────────────►┘
```

| Project | Contains | May reference |
|---|---|---|
| `Domain` | Entities, value objects, enums, domain rules, `DomainException`. | nothing |
| `Application` | Use cases (services), interfaces (`IRepository<T>`, specific repositories, `IUnitOfWork`), requests/responses, validators, errors. | Domain, FluentValidation. **No EF Core, no Dapper, no ASP.NET Core, no `IConfiguration`.** |
| `Infrastructure` | `AppDbContext`, configurations, migrations, repositories, Identity, interceptors, seeding. | Application, Domain |
| `Web` | Controllers, views, view models, MCP tools, Program.cs, rate limiting, health checks. | Application, Infrastructure – only for the composition root: DI and startup (`Infrastructure.Extensions`), `AppDbContext` for the database health check, `AppClaimTypes` for the display-name claim. Controllers and MCP tools never (tested). |

Controllers are thin: map the form to a request, validate, call one service, map the `Result` to a view or redirect.

## 2. One context, one transaction

| | eShopAzure (modular) | eShopMonolith (plain) |
|---|---|---|
| Contexts | 4, one schema each | **1** `AppDbContext`, schema `dbo` |
| Identity | its own context | **the same** context (`IdentityDbContext<AppUser>`) |
| References | ids only, no cross-module keys | **navigations and foreign keys** (`Order.Customer → AppUser`) |
| Reading other data | contracts (`ICatalogProductLookup`) | directly, through a navigation or a projection |
| Saving | one unit of work per module, compensation | **one** `IUnitOfWork.SaveChangesAsync` = one transaction |
| Migrations | one set per context | one set (`Infrastructure/Migrations`) |

`AppDbContext` *is* the `IUnitOfWork` (registered as the same scoped instance). Every repository in a request
shares that instance, so whatever a use case changed is written together or not at all.
`IUnitOfWork.SaveChangesAsync` is an explicit interface implementation: EF Core and Identity keep the normal
`SaveChangesAsync` (row count), while the application gets a `Result` and never sees EF Core types. Expected SQL
errors become `CommonErrors`: unique index → `Duplicate`, foreign key → `InUse`, concurrency → `ConcurrencyConflict`.

## 3. Data access (decision 1)

```
Application                         Infrastructure
IRepository<T>          ◄────────── Repository<T>            (open generic, every entity)
IOrderRepository : IRepository<Order> ◄── OrderRepository : Repository<Order>   (only when needed)
IUnitOfWork             ◄────────── AppDbContext
```

- **Writes**: `GetByIdAsync` or `FindAsync(predicate)` (tracked) → call the entity's intent-named methods →
  `IUnitOfWork.SaveChangesAsync`.
  New entities: `Add`; deletes: `Remove`.
- **Reads**: `FirstOrDefaultAsync` (one item, `TOP 1`), `GetAsync` (a list) / `GetPagedAsync` (a page) with a
  `selector` that projects straight into a response. A read says what it wants: one item is never "a list, then
  `[0]`" (Phase 20).
  A projection can follow navigations (`p => p.Category.Name`) without `Include`, is not tracked and fetches only
  the columns it needs. Default order is by `Id` (creation order, see `SequentialGuid` in section 4); paging always has a stable order.
- **Specific repository** only when an entity must be loaded **with** its children for a change
  (`Include`/`ThenInclude`, e.g. an order with its lines) or needs EF Core directly. The first one is
  `IProductRepository : IRepository<Product>` (Phase 2): it reads and sets the shadow `RowVersion` for optimistic
  concurrency; `IReviewRepository` (Phase 4), `IDiscountRepository` (Phase 6) and `ICategoryRepository` (Phase 20) do
  the same; `IBasketRepository` and `IOrderRepository` (Phase 5) load the entity **with** its lines and their products
  – for the checkout and the cancels, after locking those products (`GetForCheckoutAsync`, `GetForCancelAsync`; Phase
  29), and for the customer's cancel with the owner in the query (`GetForCancelByCustomerAsync`), so someone else's
  order is never loaded. `IProductRepository.GetForStockChangeAsync` locks for adding stock (Phase 46). The
  `Include` stays in Infrastructure.
- Filter **before** projecting to a response: EF cannot translate a `Where` on a constructed DTO.
- `CountAsync` for counters (dashboard) without loading rows; `CountByAsync(key, filter)` for a count per value in
  one `GROUP BY` (orders per status, reviews per rating – the dashboard charts, Phase 37). A value no row has is
  missing from the result, so the caller fills in the zeros.
- Filters and orderings are LINQ expressions (`System.Linq`), not EF Core – Application stays free of EF Core.

### Customers and Identity
- `AppUser` (Identity, Infrastructure) holds only sign-in data. The domain entity **`Customer`** (`UserId` → unique FK
  to `AspNetUsers`, cascade; `DisplayName`) is what reviews, baskets and orders point to. The admin is not a customer.
- **Account rules in Application, Identity behind ports** (Phase 21). Three services, one job each:
  - `IAccountService` (**Application**, `Services/AccountService`) – the shop's rules: registration, profile, deleting
    the account (open orders refuse it, finished ones are anonymised), the confirmation and reset e-mails (at most one
    of a kind every 2 minutes, none for a blocked customer or the admin), a reset link confirms the address.
  - `ICredentialService` (Infrastructure) – log in, the 2FA step, log out, refresh the sign-in, change the password.
  - `ITwoFactorService` (Infrastructure) – the admin's authenticator, recovery codes, remembered devices.

  The rules reach Identity only through **`IIdentityAccounts`** (find, create a *customer* user – the port has no
  parameter for a role –, check the password, delete, confirm, reset, sign in/out) and record security events
  through **`ISecurityEvents`**. No Identity or EF Core type reaches Application, and the rules have fast unit tests
  (`AccountServiceTests`).
- **One transaction although Identity saves on its own**: `IUnitOfWork.ExecuteInTransactionAsync(work, isolation)`.
  Application says *that* it is one transaction (registration: user + role + `Customer` + confirmation e-mail;
  deletion: `Serializable`; reset: password + confirmed address + event); `AppDbContext` knows *how* – the work runs
  inside the retrying execution strategy and a transaction, is committed only on a successful `Result`, and on a
  failure the change tracker is cleared (`UnitOfWorkTransactionTests`).
  - **A commit without an answer** (Phase 44): when the connection breaks during the commit, EF Core runs the work again,
    although it may be saved already – the customer read "Your basket is empty" after a successful order. The use case can
    pass `isCommitted`, a question that only the database can answer ("does this order exist?"); a "yes" returns the first
    result. Without it (password reset, the assistant's counter) such work runs twice.
  - **Password change, authenticator reset, "forget devices"** end the OAuth connections in the same transaction: both or
    neither. Block and unblock are one transaction too: a block that cannot end the sessions is no block. The cookie is
    renewed after the commit, because a cookie cannot be rolled back. A change that Identity refuses because of another tab
    is a `ConcurrencyConflict`, never a silent success (`FailurePathTests`).
- **E-mail confirmation and password reset** (Phase 14): a confirmed address (`AspNetUsers.EmailConfirmed`) is needed
  for **checkout only** (`CheckoutService`, `ICustomerDirectory.IsEmailConfirmedAsync`) – an order sends e-mails to the
  address and takes stock. Sign-in, basket and reviews stay open. Links: `/Account/ConfirmEmail` (the page has a button;
  a GET changes nothing, because mail scanners open links) and `/Account/ResetPassword`.
  - Lifespans: reset **1 hour** (own provider `PasswordResetTokenProvider`, own data-protection purpose), confirmation
    **3 days** (default provider). Both tokens are bound to the security stamp: a reset link works once, and blocking
    the customer kills a waiting one. A reset ends every other session, confirms the address, and **never lifts a
    lockout**.
  - No user enumeration: "forgot password" answers the same for an unknown address, the admin and a blocked customer;
    nothing is queued for them. Login takes the same time for both: an unknown address is checked against a dummy
    password hash, so the response time does not tell (Phase 20). At most one account e-mail of a kind per customer every 2 minutes
    (`AccountEmailMessage.MinInterval`), on top of the `auth` rate limit per IP. Known gap: registration still says
    "e-mail taken", and the sign-in says when an account is locked.
  - Tokens in URLs: the OpenTelemetry ASP.NET Core instrumentation records `url.query=userId=Redacted&token=Redacted`
    (measured, kept by a test); request logging is at *Warning*; the pages load nothing from other origins.
  - Links are built by `IAccountLinks` (Web, `LinkGenerator`) from **`Shop:PublicBaseUrl`** – the background sender has
    no request, and a request's `Host` header is chosen by the client.
- Account deletion is one `DELETE` of the `AppUser`; the database cascades it to `Customers` and `Reviews`.
- The display name is stored once; reviews read it through `Review.Customer` (eShopAzure copied it onto every review).
  The header shows it from a claim (`AppClaimsPrincipalFactory`), re-issued after a rename.

### Reviews
- `Review.Product` (FK, Restrict) and `Review.Customer` (FK, Cascade); one review per customer and product (unique
  index); `Rating` owned type with a check constraint; `RowVersion` + `IReviewRepository` for moderation conflicts.
- Status machine in the entity (`Pending → Approved / Rejected`, an edit goes back to `Pending`); a hidden product
  cannot be reviewed (domain rule).
- The rating average and count are computed **inside the catalog projection** (`p.Reviews.Where(approved).Average(...)`):
  one query per page, no stored totals.

### Basket and orders – one transaction
```
CheckoutService (one transaction):
  lock products (UPDLOCK) ──► basket (+ items + products, Include) ──► Order.Place(...) ──► basket.Clear() ──► SaveChanges ──► commit
                                                                        │ checks every line first (active, enough stock)
                                                                        └ product.DecreaseStock(qty) per line, name + price frozen
```
- Stock, order and basket are saved **together or not at all**. eShopAzure needed "reserve stock → save order →
  give stock back on failure" across two modules.
- **A short row lock for every stock change** (Phase 29, [ADR 0013](adr/0013-short-row-locks-for-stock-changes.md)):
  checkout, both cancels and adding stock lock their products (`UPDLOCK, ROWLOCK`, one per product, ordered by id – no
  deadlocks between them) before they read them, until the commit. Two buyers for the last unit: the second waits a few
  milliseconds, then reads the empty stock and gets a clear "out of stock". An admin's rename at that moment waits too,
  instead of failing the checkout. The `RowVersion` stays as the guard for everything without the lock (then
  `OrderErrors.StockChanged`). No conditional SQL `UPDATE` (it would write the stock past the domain), no reservation
  table.
- **Adding stock** (Phase 46) sends a *change* ("20 more"), the product form a *new value* ("stock is 25"). The change is
  right whatever was sold meanwhile, so it needs the lock and no concurrency token. The price: repeated, it counts twice.
  So a commit without an answer is checked by the row version that was just saved, and the form is sent once
  (`data-submit-once`). Left open: a lost answer **and** a sale of the same product before the retry; the message and the
  audit trail show it.
- At most `Order.MaxPlacedOrdersPerCustomer` (3) orders per customer may wait to be shipped (Phase 13): an order
  takes the stock at once and costs nothing until delivery, or until it is paid online. Checked by `CheckoutService` with a count
  (a rule over many orders needs the database) – a brake on abuse, not a hard invariant (two simultaneous checkouts
  of one customer could both pass).
- `Order.Cancel()` gives the stock back through `OrderLine.Product`, in the same save as the new status (and with the
  same lock as the checkout). `Order` has its own `RowVersion`, so a customer's cancel and an admin's ship at the same
  time cannot both succeed.
- `Basket` owns `BasketItem`, `Order` owns `OrderLine` (removed from the collection = deleted). Loading them with their
  children needs `Include` → `IBasketRepository`, `IOrderRepository` (also the order number from a SQL sequence).
- Order lines have a real FK to the product **and** a snapshot of the name and the price paid – a business rule, not a
  workaround.
- Account deletion: refused while an order is open; otherwise one transaction – finished orders are anonymised
  (`Orders.CustomerId` → `NULL`, `ON DELETE SET NULL`), then the user is deleted and the database cascades to the
  customer, basket and reviews. The open-order check runs **inside** that transaction, which is `Serializable`
  (Phase 12): reading the customer's orders takes a key-range lock, so a checkout cannot add an order between the
  check and the delete.
- The admin's customer list is one query over `Customers ⋈ AspNetUsers` with counts through `Customer.Orders` and
  `Customer.Reviews` (`ICustomerDirectory`, Infrastructure). Block = Identity lockout and a new security stamp, in one transaction.

### Online payment (Phase 47)
The customer pays at PayPal (sandbox only) before the order is shipped. The database and PayPal share no transaction, so
every step is saved before the next one starts and can be repeated. [ADR 0019](adr/0019-online-payment-behind-a-port.md).
```
Checkout [Online] ──► order AwaitingPayment + Payment Started, stock taken   (one transaction)
   └► PaymentService.StartAsync ──► IPaymentGateway.StartAsync ──► save reference + approval address ──► browser to PayPal
customer approves ──► /Payments/Approved/{order} ─┐
PayPal sends a message ──► /webhooks/paypal ──────┤
nobody reports it (1 h) ──► PaymentSweepTask ─────┴► PaymentCollector: ask ► capture ► compare amount ► Order.ConfirmPayment
                                                       paid ──► Placed, e-mail      not paid after 1 h ──► Cancelled, stock back
Cancel of a paid order ──► Payment RefundPending (same transaction) ──► PaymentRefunder, repeated by the sweep ──► Refunded
```
- **Port**: `IPaymentGateway`. `PayPalGateway` (Orders v2 and Payments v2 over `HttpClient`) is the only class that knows
  PayPal; without the keys in `PayPalUs` it is `DisabledPaymentGateway`, and checkout offers payment on delivery only.
- **PayPal's message** (`Web/Webhooks/PaymentWebhook` → `PaymentNotificationService`): public address, no cookie, no anti-forgery
  token. `IPaymentNotificationReader` asks PayPal whether it sent the message, byte by byte as it came, *before* the database is
  touched, so a stranger cannot wake it. Then the message only names a payment. Answers: 200 (done, or nothing to do – also for a
  payment this shop does not know), 400 (not from PayPal), 413 (over 64 KB), 429, 503 (PayPal or the database does not answer: PayPal
  sends it again). It can contain the buyer's name and e-mail, so it is never stored or logged. Without `PayPalUs:WebhookId` a 404.
- **Unknown is not "no"**: no answer (`ProviderUnavailable`) ends a sweep's round, an answer that does not help
  (`ProviderRejected`) skips one payment. Neither cancels anything. A state PayPal adds one day is not guessed.
- **Once, however often asked**: every changing request carries a `PayPal-Request-Id`. PayPal remembers it only for hours, so
  a refund first asks whether the money is already back.
- **Crossing**: the return page, a second tab, PayPal's message, a cancel and the sweep may meet. The row versions of `Order` and `Payment`
  let one win; the others read again (`PaymentCollector`, 3 attempts). Money for an order cancelled meanwhile goes back.
- **`Payment`** belongs to `Order` (1:1, own table and `RowVersion`, FK *Restrict*). It keeps nothing about the payer, so it
  stays when the account is deleted. An `AwaitingPayment` order cannot be shipped, is not in the sales figures, and blocks
  deleting the account like a placed one.
- **The approval address can pay**: it is in no log, page, audit value or MCP answer.
- **For a person** (`LogError`, so the daily alert): another amount than ordered, a refused refund, refused keys.
- **Another amount than ordered** is saved as `NeedsReview` with the transaction id, so it is reported once and the sweep leaves
  it alone. The order stays `AwaitingPayment` and cannot be paid again. The admin's order page says what to do: find the
  transaction at the provider, send the money back by hand, cancel the order. Nothing is refunded by itself: a refund would send
  the order's amount, and that is the number that is wrong.
- **The button is the choice**: checkout has one submit button per payment method (`_PayOnlineButton`). `_ProviderLogo` holds the
  provider's own logo files, unchanged and served by the shop (CSP); a provider without a logo is shown by its name.

### Pay by card (Phase 51)
The same order, payment, collector, sweep and refunds as above; only the customer stays in the shop.
[ADR 0020](adr/0020-card-fields-of-the-provider.md).
```
Checkout [Pay by card] ──► order AwaitingPayment + Payment Started (Channel Card) ──► /Payments/Card/{order}
click ──► POST StartCard ──► purchase at PayPal, reference saved ──► card-payment.js ──► PayPal's script sends the card,
                                                                                       the bank may ask the customer
      ──► POST ConfirmCard ──► PaymentCollector: ask ► does 3-D Secure allow it? ► capture
            paid ──► order page      declined ──► counted, the next click starts a new purchase      not confirmed ──► the same purchase again
```
- **The card never reaches the shop**: the three fields are frames of PayPal's site. The client id on the page is public by design.
- **`PayPalGateway` decides, PayPal does not**: it reads a card purchase as `Approved` only when 3-D Secure allows the charge
  (`PayPalAuthentication.AllowsCharge`), and looks at the money before anything else.
- **`ProviderPaymentStatus.Declined`** is an answer of its own only for a card. `Payment.RecordDecline` forgets the purchase and counts
  it once, also with two tabs; after `Payment.MaxDeclinedCards` the order takes no more. On PayPal's own page a declined card is
  PayPal's business.
- **The answers to the script** (`CardPaymentAnswerModel`) are 200 with a reference, a message or the next page: a declined card is
  a result, not an error. `StartCard` first collects what was confirmed before, as *Pay with PayPal* does.
- **A deployment or a rollback** meets both kinds: old rows and rows of the old app are `ProviderPage` by the column's default.

### Pricing and discounts
- Every shown or charged price goes through `IProductPricing`: one query for the discounts active now for a page of
  products, then `PriceCalculator.Quote` (pure domain code: best one wins, no stacking, tie → product discount).
  "Now" comes from `TimeProvider`.
- `Discount.Product` / `Discount.Category` are real navigations (FK, cascade); the status is computed, never stored.
- Checkout prices the basket and passes the quotes to `Order.Place`, which freezes list price, paid price and discount
  name on each line – in the same transaction as the stock and the order.
- Dates are UTC; only the Web layer knows the shop's time zone (`Shop:TimeZone`, `ShopTime`).

### Order e-mails – transactional outbox
```
Checkout / Ship / Cancel ──► order change + OutboxMessage   (one SaveChanges)
        commit ──► OutboxSignal (in memory)
BackgroundWorkService (signal | known retry | sweep) ──► OutboxProcessor ──► OrderEmailComposer ──► IEmailSender
                                                              LogOnlyEmailSender (local, tests) | AcsEmailSender (Azure)
```
- **Never wake the database just to look** (Phase 18). The serverless Azure SQL database pauses after 60 idle minutes
  and every awake minute uses the free monthly amount (past it, the database pauses until the next month), so `BackgroundWorkService` waits **in memory** and uses the database
  only for:
  - **a signal**: `OutboxSignalInterceptor` sees a save that adds outbox messages and, once it is **committed** (after
    the save, or after the caller's own transaction – registration), wakes the background work. Signalled before the
    commit, the claim would skip the still-locked row (READPAST);
  - **a known retry**: `OutboxProcessor.ProcessDueAsync` returns `OutboxRound.NextDueAtUtc` – the earliest back-off end
    or lease end of its round – and the background work wakes then;
  - **a sweep**: at most every `BackgroundWork:SweepInterval` (5 min), and only if a request used the database within
    `BackgroundWork:ActivityWindow` (5 min) – then it is awake anyway. One claim for messages nobody announced (a
    crashed instance's lease, retries from before a restart, another instance's message), then the `ISweepTask`s:
    outbox retention, audit retention, and in Production the identity seeding (once per process).
- "Used by a request" is `DatabaseActivity`, fed by `DatabaseActivityInterceptor` on every opened connection. The
  background work marks its own async flow (`AsyncLocal`), so its own connections never count – otherwise each sweep
  would allow the next. Metric `shop.database.connections` (tag `source` = `foreground` / `background`) shows it in
  Application Insights; on a quiet day the background count is zero.
- Nothing runs at start-up: a cold start of the free App Service plan does not wake the database. Proven by
  `BackgroundWorkTests` (an idle app opens no connection; an unannounced message waits until the database is used).
- **The platform's own request at a start** (Phase 53). App Service asks a container that has just started for a page, over plain
  HTTP and past its front end. In our log it was `/`, so every cold start read the products. `ASPNETCORE_HTTPS_PORT` stops
  that: `UseHttpsRedirection` answers plain HTTP with a 307
  before any page runs. Visitors always come over HTTPS. `WEBSITE_WARMUP_PATH` names `/health`, the documented way, but the
  platform still asked for `/` with it. To check: in Application Insights, a `GET /` right after "Application started" has the
  result 307 and no SQL call.
- **A round that keeps failing backs off** (Phase 23). If a round with real work throws (the database cannot be reached,
  a claim that no longer fits the schema, a permission taken away), the next try waits `BackgroundWork:FailureRetryDelay`
  (1 min). The wait doubles after each further failure, up to `BackgroundWork:MaxFailureRetryDelay` (1 h), and a
  success resets it (`FailureBackoff`). A lasting fault therefore wakes the database at most once an hour, not every
  minute. It logs one **Error** when the wait reaches the maximum; every other failure is a Warning. A new signal is
  still tried at once, because its request has just woken the database. Proven by `BackgroundFailureBackoffTests`.
- `OrderEventRecorder` adds the message in the same unit of work as the order change: never an order without its
  e-mail, never an e-mail for an order that was not saved. No message for *Delivered*.
- **Claim before send** (Phase 12): `IOutboxRepository.ClaimDueAsync` picks the due rows and writes a 2-minute lease
  (`LockedUntilUtc`) in **one** SQL statement with `UPDLOCK, READPAST, ROWLOCK` – a row another processor holds is
  skipped, not waited for. So two app instances (scale-out, or old and new instance during a restart) never send the
  same e-mail; a crashed instance's messages are due again when the lease runs out. Proven by
  `OutboxTests.Processors_running_at_the_same_time_send_every_message_exactly_once` (fails without the claim).
  The claim first sets `READ COMMITTED`: a pooled connection keeps the isolation level of its last transaction, and SQL
  Server refuses `READPAST` under `Serializable` (error 650), which account deletion uses.
- **Never send past the lease** (Phase 13): 5 messages per batch, each send at most 30 s (`OutboxProcessor.SendTimeout`,
  then it counts as a failed attempt), and a send starts only while at least that much of the lease is left – so no
  other instance can claim a message while it is still being sent. Each round has its own DI scope (fresh `DbContext`).
- At-least-once: the state is saved **after each message**, so a crash between "sent" and "saved as sent" repeats one
  e-mail, not the whole round. A failure waits longer each time (2, 4, 8 … s, max 5 min) and releases the lease; it is
  given up after 10 attempts (`FailedAtUtc`, logged as an error); it never blocks others.
- A state that **cannot be saved** (the account, and with it the message, was deleted while the e-mail was sent) is
  forgotten with `IOutboxRepository.Forget`: still tracked, it would make every later save of the round fail, and those
  customers would get their e-mail twice. Only that message, not `ChangeTracker.Clear()`: the others still have to be saved.
- **Retention**: at most once an hour, in a sweep, the background work deletes messages sent more than `Outbox:SentRetention` (30 days)
  and given up more than `Outbox:FailedRetention` (90 days) ago, 500 per statement (`ExecuteDeleteAsync`). Waiting
  messages are never deleted. Filtered indexes `IX_OutboxMessages_Sent` / `_Failed` keep it a seek.
- eShopAzure: outbox → Service Bus → Azure Function → e-mail. Here the web app sends the e-mail itself – same guarantee,
  no distributed system.
- The payload of an **order** e-mail contains the e-mail address: never logged (`ToString()` of the message types leaves
  it out); the messages go with the customer's account (FK cascade) and, at the latest, with the retention above.
- **Account e-mails** (Phase 14, type `AccountEmail.ConfirmEmail` / `AccountEmail.ResetPassword`) store **only the kind
  and the user id**. The token is a key to the account, so it never exists in the database: `AccountEmailComposer` asks
  `IAccountEmailContent` (Infrastructure, Identity) for the address and a **fresh token when it sends**. A retry gets a
  new token. A message whose user is gone, blocked or already confirmed is marked done without sending (outcome
  `skipped`).
- Locally (`LogOnlyEmailSender`) only the subject is logged – except in **Development**, where the body is logged too,
  so the developer can open the links.

### Audit trail (Phase 15)
```
any SaveChanges ──► AuditInterceptor (timestamps) ──► AuditTrailInterceptor ──► + AuditEntry per changed entity
                                                         │ who: ICurrentUser (Web: the request's user; else the system)
                                                         └ same SaveChanges = same transaction as the change
Identity saves (block, unblock, password reset, account deletion) ──► an explicit AuditEntry (security event)
Admin ▸ Activity ──► IActivityLog (Infrastructure) ──► AuditEntries ⟕ AspNetUsers (the actor's e-mail)
```
- **Who, what, when, which door**: actor user id, actor kind (`Admin` / `Customer` / `Anonymous` / `System`), channel
  (`Web` / `Mcp` / `Background` – from the MCP scheme's `auth_method` claim), action, entity type and id, the changed
  properties, the request's trace id (= `OperationId` in Application Insights).
- **Values only from an allow-list** (`AuditAllowList`): product price, stock and active; order status; discount value,
  dates and enabled; review status; payment status. Everything else by **name only** – names, addresses and review texts would
  otherwise be copied into a table that account deletion does not clean.
- Not audited: `OutboxMessage`, `Basket`, `BasketItem`, `AssistantUsage` (technical / high churn). A value object
  replaced by an equal one is no change; only the timestamps changed is no change.
- **A failed save writes nothing – also later.** The entries are tracked like any row; if the save fails, they are
  detached, so a later save of the same context cannot write them. Done from `AppDbContext`'s `SaveChangesFailed`
  **event**: for a concurrency conflict EF Core calls no interceptor (measured; a test fails without it).
- **Account deletion**: `AuditEntries.ActorUserId` is a foreign key to `AspNetUsers` with `ON DELETE SET NULL`: the
  entries stay, the link to the person goes – in the same `DELETE`. The deletion itself is one `AccountDeleted` event.
- **Blind spots** (documented): bulk SQL (`ExecuteDelete`, the outbox claim) and what the database cascades on its own
  (the deleted account's reviews and basket) never pass the change tracker.
- Retention: one year (`AuditTrail:Retention`), deleted at most once a day by `AuditRetentionTask` in a sweep of the
  background work (never at start-up, Phase 18), 1,000 rows per statement.
- `AuditEntry` lives in **Infrastructure**, not Domain: it describes the persistence of the entities, it is no entity.

### Product images (Blob Storage)
- `Product.Image` is an optional value object (`ProductImage`: `ImageId`, `BlobName`, `ContentType`, `SizeInBytes`),
  mapped as an optional owned type → four nullable columns on `Products`.
- Files live in the private container `product-images` (`products/{productId}/{imageId}.{ext}`, name generated by
  the domain). `IProductImageStorage` (Application) hides the Azure SDK; `BlobProductImageStorage` implements it.
- **No transaction spans SQL and Blob Storage** – one place where "one transaction" does not help even in a plain
  monolith. Order: upload new blob → save → delete old blob; a failed save deletes the new blob; a failed delete only
  logs (an orphan file is harmless). `ProductImageFiles` (Application) holds these steps for both callers.
- **One Save for the data and the image** ([ADR 0016](adr/0016-staged-image-uploads.md)): a file chosen on the product
  form is staged at once (`StageImage` → `temp/{stagedImageId}`); Save sends only the id, and `IProductService` checks
  the file again, writes it under `products/` and saves the product in one transaction with its row version. Unused
  staged files are deleted by a storage lifecycle rule (`infra/main.bicep`) after a day.
- The type is detected from the first bytes (`ImageFormatDetector`); the browser's file name and content type are ignored.
- Served by the app (`ImagesController`, `/images/products/{productId}/{imageId}`): one year `immutable` cache for
  customers, `private` for the admin, 404 for a hidden product's image.
- Settings: `BlobStorage:ServiceUri` + the managed identity (Azure, no keys; `AzureCredentialExtensions`) **or** `BlobStorage:ConnectionString`
  (Azurite). The container is created on first use.

### Search by meaning (Phase 41)
The shop's search box finds a product by its name **or** by what the text means ("something warm for winter" → a
wool jacket). [ADR 0017](adr/0017-search-by-meaning-in-the-database.md).
```
admin saves a product ──► Products (row version unchanged by anything below)
                              │  every sweep, only while the database is awake anyway
                              ▼
ProductSearchIndexingTask ─► IProductSearchIndexer: stale = active products whose ProductSearchText ≠ stored text
                              │  50 texts, one call            ▼
                              └──────► ITextEmbedder (Azure OpenAI) ──► ProductSearchEmbeddings: vector(1536) + text
customer searches "warm" ──► CatalogService: embed the text (≤ 200 chars, 2 s) ──► ProductRepository.SearchCatalogAsync:
                              name contains "warm" OR VECTOR_DISTANCE('cosine') ≤ MaxDistance; names first, then distance
```
- **Ports**: `ITextEmbedder` (the model; `IsEnabled` false without `SemanticSearch:Endpoint`), `IProductSearchIndex`
  (find stale, store), `IProductRepository.SearchCatalogAsync` (the hybrid query). Application has no AI package;
  Infrastructure implements the model with `IEmbeddingGenerator` (Microsoft.Extensions.AI) over the OpenAI client.
- **What is embedded**: `ProductSearchText` – name, category, description. One expression: SQL builds the same text
  when it looks for stale vectors, so a renamed category re-embeds its products without any flag.
- **The vector's table** (`ProductSearchEmbeddings`, `Infrastructure/Search`) is not a domain entity and not audited;
  writing it never touches `Products`, so an admin's concurrency token stays valid.
- **Never an error for the customer**: no model, a failure or more than 2 s → search by name only, a warning (without
  the search text) and `shop.search.semantic` with `outcome` = `used` / `skipped` / `failed`.
- Only the shop's search uses it; the admin list and MCP `ListProducts` still match names exactly.

### The shopping assistant (Phase 42)
A signed-in customer describes what they want in a side panel; a chat model finds products with the shop's own
read-only use case and suggests a few. [ADR 0018](adr/0018-shopping-assistant.md).
```
assistant.js ──POST /assistant/messages (JSON, anti-forgery token; last 10 turns from sessionStorage)──►
AssistantController [Customer, rate limit 6/min] ──► ShoppingAssistant:
   validate ► customer + confirmed e-mail ► count in AssistantUsage (today), or refuse at the limit
   ► IAssistantModel.ReplyAsync(conversation, AssistantTools)  ─ 30 s ─►  AzureOpenAiAssistantModel (IChatClient):
        up to 4 model calls; tools search_products / get_product / list_categories ──► ICatalogService (as a visitor)
   ◄ { text, product ids }  ► keep ids a tool returned in this message (≤ 5) ► cards from the tools' data
   ◄ failed / slow / no text ► give the count back
```
- **Ports**: `IAssistantModel` (the model; `DisabledAssistantModel` without `ShoppingAssistant:Deployment`) and
  `IAssistantTools` (one instance per message: what the model may read, and the memory of what it returned).
  Application has no AI package; Infrastructure maps the tools to functions with `Microsoft.Extensions.AI`.
- **Nothing the model writes is trusted**: a product id becomes a card only if a tool returned it in this message (so
  it exists, is visible and has today's price after discount); the text is plain text, shown with `textContent`.
  The model sees short refs (`P1`, `C1`), never ids: it copies them reliably, and a made-up one resolves to nothing.
- **Instructions** (`AssistantInstructions`) keep it on topic, but they are not a security boundary: the tools can
  only read what a visitor sees, and the tools' data is described to the model as data, never instructions.
- **Limits in layers**: 500 characters a message, 10 turns of history, 600 output tokens, 4 model calls, 6 messages a
  minute (`RateLimitPolicies.Assistant`), 20 messages a day (`AssistantUsage`, one row per customer and UTC
  day, unique), and the deployment's capacity (10K tokens a minute) for the whole shop.
- **Counted first, given back on failure**: `IAssistantUsageRepository.GetForCountingAsync` locks the customer's row for
  the short count, so messages sent at once cannot pass the limit. A failed or slow model (30 s), or an answer without
  text, gives the count back; the panel says "not available right now, try the search". A customer who leaves before
  the answer stays counted. Azure's content filter refusing a message is answered by the shop itself and counted.
- **An answer longer than 2,000 characters** is shown whole, but `assistant.js` sends only that much of it back as history:
  the server refuses a longer turn.
- **No conversation on the server**: not stored, never logged (a warning without the text on failure); metrics
  `shop.assistant.messages` (`answered` / `filtered` / `limited` / `failed`) and `shop.assistant.tokens` (`input` /
  `output`).
- The panel is in the layout for customers when the assistant is configured; the e-mail check is the server's, so a
  page costs no extra query.

## 4. Domain model
- **Rich entities**: private setters, private parameterless constructor for EF, a static factory (`Create`) and
  intent-named methods (`ChangePrice`, `Ship`). An entity is never in an invalid state.
- **No aggregates**, but an entity owns its child collections (`Order` adds its own lines; the collection is
  exposed read-only).
- **Base class** `Primitives/Entity`: `Id` (`SequentialGuid.New()` – known before saving; the time sits in the bytes
  SQL Server compares **first** (10–15), so new rows go to the end of the clustered index and "order by Id" is creation
  order. A version 7 GUID would not do that: it has the time at the front and random bytes at the end, where SQL Server
  looks first – proven with `SqlGuid` in `SequentialGuidTests`. In memory, `SequentialGuid.CreationOrder` compares the
  same way; mapped `ValueGeneratedNever` for every entity in `AppDbContext.OnModelCreating` – with EF's
  default "generated on add", a new child found through a navigation, e.g. a second basket line, is taken for an
  existing row and its INSERT becomes an UPDATE that fails as a concurrency conflict), `CreatedAtUtc`, `UpdatedAtUtc`. The timestamps have private setters and are filled by
  `AuditInterceptor` using `TimeProvider` – also when only an owned value object was replaced (the owner itself
  stays "Unchanged" for EF Core in that case). All times are **UTC** (`UtcDateTimeConverter` on every `DateTime`).
- **Optimistic concurrency**: a shadow `RowVersion` on `Category` (Phase 20), `Product`, `Review`, `Order` and
  `Discount`, round-tripped as base64 in a hidden form field (and in the MCP tools' `concurrencyToken`); set by
  `Repository.TrySetRowVersion`. The rule: **every form or tool that overwrites what was read carries the token.**
  Deletes and one-click state changes (block a customer) do not – they confirm one thing and overwrite nothing typed.
  On a conflict the form keeps the user's input and the old token, so saving keeps failing until they reload.
- **Value objects** (`ValueObject` base, equality by components): `CategoryName`, `ProductName`, `DiscountName`,
  `DisplayName`, `UnitPrice`, `StockQuantity`, `Quantity`, `Rating`, `DeliveryAddress`, `ProductImage`. Validation
  lives in their `Create`; a change replaces the whole value.
  Stored as EF **owned types** (`OwnsOne`) → plain columns of the owner's table (`Products.Name`, `Products.Price`).
  Queries use `.Value` (`p.Name.Value.Contains(search)`). Value converters were rejected: EF Core cannot translate
  `Contains`/`OrderBy` on `.Value` through a converter. Never share one value object instance between two entities.
  The database repeats the most important rules as CHECK constraints (`Products.Stock >= 0`, `Products.Price > 0`,
  order line quantity 1–99 and prices > 0, basket quantity, rating, discount target and dates), so hand-written SQL
  cannot break them either. A violation is SQL error 547 – the same number as a foreign key, so `IUnitOfWork` reports
  it as `CommonErrors.InUse`; the domain never lets it get that far.
- **Navigations**: `Product.Category` + `CategoryId` (FK, `Restrict`). `Category.Products` is read-only and only for
  queries (`c.Products.Count`); a product changes category through `Product.MoveToCategory(category)`.
- Broken rules throw `DomainException(code, message)`; codes are constants in `DomainErrorCodes`.
  `DomainResult.Try` turns one into a failed `Result` at the application boundary.
- Enums never use `0` as a meaningful value.
- **One currency, US dollars** (Phase 47): amounts are plain `decimal`s, never converted. `ShopCurrency.Format` is the only
  place that turns one into text ("$1,234.50"), for pages, e-mails and the assistant alike.

## 5. Application layer
- Services return **`Result` / `Result<T>`** with `Error(Code, Message)` for expected failures.
- Errors are static members of `*Errors` classes (`AccountErrors`, `CommonErrors`, …).
- Input is checked twice on purpose: **FluentValidation** (shape, friendly messages) and the **domain** (the real rules).
  The use case runs its validator first (`validator.CheckAsync`) and returns a `ValidationError` (one `FieldError` per
  problem); controllers and MCP tools never validate, they only show the result. A controller that already has
  `ModelState` errors (input it could not read) shows them without calling the use case.
  [ADR 0006](adr/0006-result-validation-domain-exceptions.md).
- `PagedRequest` clamps page and page size instead of rejecting them.

## 6. Infrastructure
- One `IEntityTypeConfiguration<T>` per entity in `Configurations/` (picked up by `ApplyConfigurationsFromAssembly`).
- Identity: `AppUser : IdentityUser` (display name, registration date) in the same context. `CredentialService`,
  `TwoFactorService` and the port `IdentityAccounts` wrap `SignInManager`/`UserManager` (Phase 21). Password: min. 8 characters; lockout after 5 failed attempts for 15 minutes.
- `IdentitySeeder`: roles `Admin`, `Customer`; the admin only from `Seed:Admin:Email` / `Seed:Admin:Password`, only if
  no admin exists; missing settings → warning, never a default password. The e-mail is not logged.
- **Two-factor sign-in for the admin** (Phase 16): TOTP (RFC 6238) through Identity's authenticator provider – any
  authenticator app, no SMS, no e-mail codes.
  - **Required for the admin area**: `AdminControllerBase` lets a session in only if its `amr` claim is `mfa` (Identity
    writes `pwd` after a password, `mfa` after password + code); otherwise every admin page redirects to
    `Admin/TwoFactor` (the one page marked `[AllowWithoutSecondFactor]`). Customers are never asked.
  - Set-up: the key is made on the first visit; the QR code is a PNG drawn on the server (`QRCoder`) in a `data:` image,
    so the strict CSP stays; the first valid code turns it on, signs the session in again as `mfa` and shows 10
    recovery codes once. "Reset authenticator" = a new key and set-up again.
  - **Remember this device** (Phase 17): the code page has "Don't ask for a code on this device for 30 days"
    (unticked by default, not for recovery codes). Identity then adds the cookie `Identity.TwoFactorRememberMe` (30 days
    from the code, not sliding, same flags as the sign-in cookie) and the next password sign-in from that browser skips
    the code step. Identity signs such a session in as `pwd`; `CredentialService.LoginAsync` signs it in again with
    `amr = pwd+remembered-device`, which `AdminControllerBase` accepts like `mfa` – otherwise the admin would be sent to
    the set-up page and signed out. One `amr` value only: `RefreshSignInAsync` keeps just the first.
  - The remember cookie is bound to the security stamp: "Forget remembered devices" (`Admin/TwoFactor`), a password
    change and an authenticator reset write a new stamp and so forget every device. Identity checks that stamp only for
    a cookie older than the validation interval (5 minutes); `ShopSignInManager.IsTwoFactorClientRememberedAsync`
    compares it on every password sign-in, so "forget" works at once.
  - Wrong codes count towards the lockout (5 / 15 minutes) – also wrong recovery codes, which Identity itself does not
    count. Identity does not ask for the lockout before a recovery code either; `CredentialService` does, so a right code does
    not help while locked, and is not used up. Recovery codes keep their dash (`ABCDE-FGHIJ`; Identity compares them exactly).
  - The security stamp check (every 5 minutes) builds the principal anew and would drop `amr`:
    `SecurityStampValidatorOptions.OnRefreshingPrincipal` carries it over (a test fails without it).
  - `/mcp` needs an admin with 2FA on (`AdminLookup`, on every call): a token is no way around it.
  - Security events in the audit trail (entity type `User`): turned on, reset, new recovery codes, device
    remembered, remembered devices forgotten.
  - Identity keeps the authenticator key and the recovery codes in `AspNetUserTokens` as they are; access to the
    database is already full control, so they are not encrypted on top (noted, not changed).
- Migrations run automatically only in `Development` (`MigrateAndSeedAsync`). Production seeds the roles and the admin
  in the background work's first sweep (`IdentitySeedingTask`), not at start-up (Phase 18).
- `DesignTimeDbContextFactory` lets the EF tools work without the web app's configuration.

## 7. Web
- Shop pages in the root; admin pages in `Areas/Admin` (`AdminControllerBase` requires the `Admin` role).
  The area route defaults to the dashboard, so `/Admin` and `/Admin/Dashboard` are the same page.
- Global anti-forgery filter on every unsafe method; local-only redirects.
- **Security headers** (Phase 10, `Security/SecurityHeaders`, first middleware, set in `OnStarting` so error pages and
  static files get them too): a strict CSP (`'self'` only, no `'unsafe-inline'`; `img-src` also `data:` for
  Bootstrap's icons; Development adds local WebSockets for hot reload),
  `X-Content-Type-Options`, `Referrer-Policy`, `X-Frame-Options`, `Permissions-Policy`, `Cross-Origin-Opener-Policy`;
  no `Server` header. Views therefore have no inline code: `wwwroot/js/site.js` (`data-confirm`,
  `data-submit-once`), `js/admin/*.js`, CSS classes (`stars-0 … stars-100` in `css/stars.css`, `shop-narrow`).
- **One CSP exception** (Phase 24): browsers apply `form-action` to the redirects that follow a form submission, too.
  The OAuth consent form posts to us, and we answer with a redirect to the app (`https://claude.ai/…`), which
  `form-action 'self'` would block. So **only the consent page** gets `form-action 'self' <origin>`, through
  `HttpContext.AllowFormTarget` (since Phase 47 also checkout and an order waiting for payment, with PayPal's constant
  origin). The origin is the one of the request's `redirect_uri`, which OpenIddict has already
  checked against the client's registered URIs. Every other response keeps `'self'`. Integration tests check the
  header; they cannot check the browser's behaviour.
- **The other CSP exception** (Phase 51): the card page may also run, frame and call PayPal's sandbox, one exact host
  (`HttpContext.AllowEmbeddedSite`). Every other response keeps `'self'`.
- Post/Redirect/Get with TempData messages (`TempDataKeys`); one fixed culture (`en-US`).
- Friendly status pages (`/Home/HttpStatus`, 404/429) – only through the status-code-pages middleware; called
  directly the page answers 404, so nobody can produce fake 500s with `?code=500`. Addresses that a program calls (`/mcp`,
  `/webhooks/paypal`) answer bare status codes, and 404 when switched off (`UseProgramAddress`).
- **Cookies** (Phase 12, `AuthCookieExtensions`): sign-in, anti-forgery and TempData are `Secure` outside Development
  (the anti-forgery cookie had no `Secure` flag before – its default is "never"); `HttpOnly`; sign-in `SameSite=Lax`.
  The security stamp is checked every **5 minutes** (default 30): a blocked customer or a changed password ends
  other sessions within that time.
- **Behind App Service** (Phase 12): TLS ends at the platform's front end, which sends `X-Forwarded-For` / `-Proto`.
  `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` (Bicep) makes ASP.NET Core use them – client IP for the rate limits,
  https for HSTS and Secure cookies – taking only the **last** address (the one the platform appended), so a client
  cannot fake its IP. Measured before the change: HSTS was already sent, so App Service on Linux sets it by itself;
  the setting makes it explicit. **No `UseForwardedHeaders` in code** as well – the header would be read twice and the
  client's own value would win. `AllowedHosts` = the app's host name (Bicep). Tested in `WebHardeningTests`.
- **Azure sign-in**: `AzureCredentialExtensions.CreateAzureCredential` – `ManagedIdentityCredential` for
  `AZURE_CLIENT_ID` in Azure (no credential chain, Microsoft's production guidance), `DefaultAzureCredential` locally.
- **Unhandled exceptions** (Phase 9): one `ErrorHandling/GlobalExceptionHandler : IExceptionHandler` decides status and
  log level – escaped `DomainException` → 400, *Warning*, its message shown; the free database used up → 503, *Warning*
  (below); anything else → 500, *Error*, generic text. `ErrorPages` then renders the page **on the spot**, in a plain layout:
  sending the request through the pipeline again would check the sign-in and count the basket in the database, and when that is what
  fails, a signed-in customer gets an empty page. Each exception is logged **once**, with the path that failed (the middleware's own log entry is
  suppressed). The error page shows the **trace id**, never exception internals. A request cancelled by the client is
  answered by the framework itself (499, *Debug*) and never reaches the handler. Development keeps the developer
  exception page.
- **The free database is used up** (Phase 52): Azure answers SQL error 42119 until the 1st of the next month, 00:00 UTC
  (`FreeDatabase.IsUsedUp`, also inside another exception). The visitor reads why the shop is closed and when it opens again;
  `ShopPausedViewModel` computes the date. 503 with `Retry-After`, never cached. A request that accepts JSON (the card page, the
  assistant) gets the same reason as `message`; the card page adds whether money may have been taken.
- Health: `/health` (liveness, no dependencies, open) and `/health/ready` (database + blob storage). When
  `Health:ReadyKey` is set (in Azure: a new random key per deployment, made by the pipeline and passed through Bicep),
  `/health/ready` answers only a caller with `X-Health-Key` (constant-time comparison, `SecretComparer`); everybody
  else gets a bare 404 and no check runs – an open probe would let anyone keep the serverless database awake (Phase 19).
- Rate limiting: `auth` (login and registration, per IP), `reviews`, `orders` and `assistant` (per customer), `mcp` (the MCP
  endpoint, per IP), `webhook` (PayPal's messages, per IP), `search` (per customer, otherwise per IP; only a request with a search text counts, so browsing and
  the way back from the 429 page stay free).
  A POST without a valid anti-forgery token is refused (400) before the limiter, so it does not count.
- Customer pages (`Profile`, `Reviews`) require the `Customer` role; someone else's review is "not found".

### MCP server and its OAuth (Phases 11, 22, 25)
The whole picture – tools, flow, tokens, connecting, adding a tool – is in [`mcp-server.md`](mcp-server.md). What
matters for the architecture:
- **A second user interface, not a second application.** A tool (`Web/Mcp/Tools`) does what an admin controller action
  does: validate, call **one** Application service, map the `Result`. Same rules, transactions, outbox and audit trail.
- **One more authentication scheme, not a second login.** `McpOAuth` is an *additional* scheme; the default stays the
  Identity cookie. Only the `/mcp` endpoint's policy names it, so a token means nothing to MVC.
- **The shop is its own authorization server** (OpenIddict, `Web/Mcp/OAuth/McpOAuthExtensions`); its stores live in
  `AppDbContext`, so connections are ordinary rows in the one database. Revocation on a password change, reset or
  "forget devices" goes through `OAuthGrants`, in the same transaction.
- **Runs as the admin who approved**, checked again on every call (`IAdminLookup`: `Admin`, not locked out, 2FA on);
  the principal's `auth_method = mcp` gives the audit trail its channel `Mcp`.
- **Off unless switched on** (`Mcp:Enabled`): nothing of MCP is registered otherwise, and `/mcp` answers 404.

### Observability (Phase 9)
```
Application  ShopTelemetry.ActivitySource ("Checkout", "Outbox.ProcessDue", "Outbox.Send")   System.Diagnostics only
             ShopMetrics (IMeterFactory): shop.orders.placed, shop.orders.status_changes{status,changed_by},
                                          shop.outbox.messages{outcome}, shop.payments{outcome}
Web          AddObservability(): OpenTelemetry SDK – ASP.NET Core, HttpClient, SqlClient, Azure SDK, runtime
             └─ exporter by configuration: APPLICATIONINSIGHTS_CONNECTION_STRING → Azure Monitor (managed identity)
                                           OTEL_EXPORTER_OTLP_ENDPOINT → OTLP (Aspire Dashboard locally) | none
```
- Instrumented once, exported anywhere: the code does not know Application Insights; the exporter is configuration.
- Application uses only `System.Diagnostics` (part of .NET) – enforced by `LayerDependencyTests` ("no OpenTelemetry").
- Metrics through `IMeterFactory` (DI-owned meters, isolated per test); counted only **after** a successful save.
- A failed `Result` marks its span as an error with `shop.error.code` – a business failure is not an exception.
- Noise and cost: `/health*` and static files are not traced; `DropParentlessClientSpansSampler` drops database/HTTP
  calls that belong to no request (the background work's outbox rounds and sweeps); an empty outbox round creates no
  span.
  The sampler is set **after** the exporters: the Azure Monitor exporter installs its own sampler, and the last one wins.
  EF Core's per-command log ("Executed DbCommand") is at *Warning* in every environment – the SQL span already has it.
  Traces are sampled by `Observability:SamplingRatio` (default 1.0); logs and metrics are not sampled.
- Privacy: no e-mail addresses or names in spans or logs; SQL spans carry the parameterised statement, never values.
- The error page's trace id (Part A) is the `OperationId` in Application Insights.
- **One alert** (Phase 43, `infra/main.bicep`): once a day an e-mail if a response was 500 or more, or the shop's own code
  logged an error (category `eShopMonolith…`). Errors of EF Core alone do not count: waking the paused database logs one
  almost every day, and the retry succeeds. So `LogError` in our code means "a person should look"; what is retried or
  has a fallback is a warning. It does not notice an app that is down while nobody uses it.

## 8. Rules enforced by tests
Since Phase 9 the rules of this document are **executable**: `tests/eShopMonolith.ArchitectureTests` fails the build
(and the pipeline) when one is broken.

| Rule (section) | Test |
|---|---|
| Layers point inwards; Domain without frameworks; Application without EF Core, Dapper, SqlClient, ASP.NET Core, `IConfiguration`, Azure, OpenTelemetry (1) | `LayerDependencyTests` (NetArchTest, reads the IL) |
| Rich entities: no public setters, no public constructors; immutable value objects; both sealed (4) | `DomainConventionTests` |
| Implementations of `Application.Interfaces` are `internal` (DI only); validators end with `Validator` (5, 6) | `ImplementationVisibilityTests` |
| Thin controllers: sealed, `*Controller` / `*ControllerBase`, no repositories, `IUnitOfWork` or Infrastructure types (7) | `WebConventionTests` |
| Views have no inline `<script>`, `on…=` handlers or `style=` – the Content Security Policy would block them (7) | `RazorContentSecurityPolicyTests` |
| An amount is shown only through `ShopCurrency.Format`, so no page shows a price without its currency (4) | `MoneyFormatTests` |
| MCP tools: in `Web.Mcp.Tools`, sealed, Application services only (no Infrastructure, EF Core, repositories, `IUnitOfWork`); every tool and parameter described; every tool says read-only or destructive; the tool list is exactly the agreed one (7) | `McpConventionTests` |
| Every link and every repository path (`src/…`, `tests/…`, `infra/…`, `scripts/…`) in `README.md`, `CLAUDE.md` and `docs/` exists – the phase plans in `docs/prompts/` excepted, they are a record of their time | `DocumentationPathTests` |

A justified exception goes into the test's allow-list **with a reason** (today: `AppDbContext` is public), never by
weakening the rule.

## 9. Folder conventions

```
Domain/         Entities/  ValueObjects/  Enums/  Exceptions/  Primitives/  Constants/  Helpers/  Services/
Application/    Interfaces/  Services/  Requests/<Area>/  Responses/<Area>/  Validations/<Area>/  Constants/  Helpers/  Extensions/  Diagnostics/
                Messaging/  Auditing/
Infrastructure/ Context/  Configurations/  Migrations/  Repositories/  Services/  Identity/  Interceptors/
                Converters/  Storage/  HealthChecks/  Options/  Seed/  Extensions/  Messaging/  Auditing/  Background/
                Search/
Web/            Controllers/  Areas/Admin/{Controllers,Models,Views}  Models/<Area>/  Views/  ViewComponents/  Services/  Extensions/
                Options/  ErrorHandling/  Observability/  Security/  Mcp/  Mcp/Tools/  Mcp/OAuth/
```
