# Testing

Four test projects, from fast and narrow to slow and wide. All use **xUnit**.

| Project | What | Speed | Needs |
|---|---|---|---|
| `tests/eShopMonolith.ArchitectureTests` | The rules of `architecture.md` (section 8): layer dependencies, rich entities, internal implementations, thin controllers | milliseconds | nothing |
| `tests/eShopMonolith.Domain.Tests` | Entities, value objects, domain rules | milliseconds | nothing |
| `tests/eShopMonolith.Application.Tests` | Validators, shared types, services with **fakes** of `IRepository<T>` / `IUnitOfWork` | milliseconds | nothing |
| `tests/eShopMonolith.IntegrationTests` | The real app over HTTP + real SQL Server + real blob storage (Azurite) | ~40 s (first run pulls the images) | **Docker** |

```powershell
dotnet test tests/eShopMonolith.ArchitectureTests
dotnet test tests/eShopMonolith.Domain.Tests
dotnet test tests/eShopMonolith.Application.Tests
dotnet test tests/eShopMonolith.IntegrationTests     # start Docker Desktop first
```
In the pipeline both kinds run as steps of one job (unit tests first), each with its own test run.

## Which level?
- A rule of an entity or value object → **Domain test** (no mocks needed).
- Orchestration in a service (order of steps, "not found", a failed save) → **Application test** with small
  hand-written fakes (no mocking library). `IRepository<T>` and `IUnitOfWork` make this easy.
- Anything that depends on EF mapping, SQL behaviour (unique indexes, foreign keys, concurrency), the generic
  repository, Identity, authorization, anti-forgery or views → **Integration test**.
- A rule about the **structure** of the code (who may depend on whom, naming, visibility, "no public setters") →
  **Architecture test**. Every rule has a comment with its *why*; a rule over an empty list proves nothing, so each
  test class also checks that it found something to check, and `The_rules_can_fail_...` shows the scan really fails
  on a real dependency. A justified exception goes into an allow-list with a reason.

## How the integration tests work

### One app, two containers
`Infrastructure/EShopWebApplicationFactory` (a `WebApplicationFactory<Program>`):
1. starts a **SQL Server** container (`Testcontainers.MsSql`) and an **Azurite** container (`Testcontainers.Azurite`,
   with `--skipApiVersionCheck`) in parallel;
2. boots the real app in environment **`Testing`** with settings injected via `UseSetting`: the connection string,
   the blob connection string, a generated admin e-mail/password (`Aa1!<guid>`) and a very high login rate limit
   (all tests share one IP);
3. applies the migrations and seeds roles + admin (`MigrateAndSeedAsync`).

Nothing secret is stored: the SQL `sa` password and the admin password are random per run, and the container is
deleted at the end.

### One shared database → unique data
All integration test classes are in the collection `[Collection(WebAppCollection.Name)]`, so they share one
factory and one database and run **one after another**. Consequences:
- **Never assume an empty table.** Create your own data with unique names or e-mails (`Guid.NewGuid()`).
- Search or filter for *your* data; never assert on totals of a whole table.
- Do not change global state other tests rely on (e.g. the seeded admin's password); create a separate user instead.

### Helpers (`tests/eShopMonolith.IntegrationTests/Infrastructure`)
| Helper | Use |
|---|---|
| `factory.CreateClientWithoutRedirects()` | anonymous `HttpClient` that does not follow redirects. Every client uses `https://localhost` (`EShopWebApplicationFactory.BaseAddress`): outside Development the cookies are `Secure` and would not be sent over http – a client you build with your own `WebApplicationFactoryClientOptions` needs `BaseAddress` too |
| `factory.CreateAdminClientAsync()` | `HttpClient` logged in as the seeded admin, no auto-redirects |
| `factory.WithServiceAsync<TService, TResult>(...)` | use a service in its own DI scope, like a separate request |
| `factory.CreateCategoryAsync()` / `CreateProductAsync(categoryId, ...)` | catalog data through the real services (`CatalogTestData`) |
| `CatalogTestData.Unique("Lamp")` | a unique, readable name for the shared database |
| `factory.RegisterCustomerAsync()` | registers a customer through the real page; returns e-mail, password, display name and a signed-in client. The address is confirmed directly in Identity (a checkout needs it); `confirmEmail: false` keeps it unconfirmed (`AccountEmailTests` uses the real link) |
| `customer.WriteReviewAsync(productId, ...)` | posts the review form as that customer |
| `customer.AddToBasketAsync(productId, qty)` / `customer.CheckoutAsync()` | basket and checkout through the real pages |
| `factory.Logs.Entries` | every log entry of the app (`CapturingLoggerProvider`); filter by a marker unique to your test |
| `/__test/throw/{unexpected,domain,slow}/{marker}` | `ThrowingTestController`, a test-only controller (application part added by the factory) that throws on purpose |
| `client.SubmitFormAsync(page, postPath, fields)` | GETs the page for the anti-forgery token, then POSTs the form |
| `client.LoginAsync(email, password)` | posts the login form |
| `client.UploadFileAsync(page, postPath, field, fileName, bytes, contentType)` | multipart upload with the anti-forgery token |

**E-mails**: the factory replaces `IEmailSender` with `factory.Emails` (`CapturingEmailSender`). A commit with an outbox
message signals the background work, as in production; the factory only shortens its intervals
(`BackgroundWork:CheckInterval` 100 ms, short sweep and activity windows – `EShopWebApplicationFactory`). Wait for an e-mail with `factory.Emails.WaitForAsync(subject)` (polls with a timeout); filter by the order number,
because all tests share the sender. Account e-mails all have the same subject: `WaitForAsync(subject, to)`.

**Concurrency**: run two operations with `Task.WhenAll`, each in its own scope (`factory.WithServiceAsync`), and assert
that exactly one wins (see `OrderingTests.Two_customers_racing_for_the_last_unit_only_one_wins`). Accept every *correct*
loser outcome, not only one timing. Such a race does not always reach the code path you care about (the loser may
fail earlier), so prove the guarantee itself **deterministically** as well: two scopes load the same row, both change
it, both save (`OrderingTests.Two_stock_changes_from_the_same_version_only_the_first_is_saved`).

**Different settings for one test**: `factory.WithWebHostBuilder(b => b.UseSetting(...))` starts a second app instance
on the same database (see `ReviewTests.Posting_reviews_too_fast_is_limited`).

Blob storage: resolve `BlobServiceClient` from `factory.Services` to check which blobs exist (see `ProductImageTests`).
Fake images only need the right first bytes (the app checks the header, it does not decode the picture).

### Pages or services?
- Test **through HTTP** when the behaviour is about the web: authorization (redirect to login / access denied),
  anti-forgery, form validation messages, redirects, what a page shows.
- Call **services directly** for setup and for flows that do not need a page.
- Razor HTML-encodes text. Use `WebUtility.HtmlDecode` before searching page content with special characters.
- A page with a search box repeats the search text. To check that a product is *not* listed, look for its card
  (`shop-product-name">{name}<`), not just the name.
- Application tests use `FakeRepository<T>` (in-memory list; the services' expressions are compiled and run on it)
  and `FakeUnitOfWork` (counts saves, can return a failure such as `CommonErrors.Duplicate`). Every application service
  has its own test class there; a new service gets one too.
- A row version is a shadow property of EF Core, so the fake repositories only check the token's **format**
  (`ConcurrencyTokens.Invalid` is "a conflict"); the real conflict is tested against SQL Server. `CreatedAtUtc` is
  set by the persistence layer – a test that filters by it sets it with `entity.CreatedAt(...)` (`EntityTimestamps`).
- **What the fakes cannot prove.** They run the same LINQ in memory, and memory is not SQL Server: `Contains` is
  case-sensitive there (case-insensitive in SQL), a null navigation throws (SQL just gives NULL), and nothing checks
  indexes, foreign keys, CHECK constraints or concurrency tokens. So a green Application test proves the service's
  decisions; whether the query and the rules hold in the database is proven only by an integration test. The default
  order matches SQL Server's on purpose (`SequentialGuid.CreationOrder`).

## Conventions
- Test names are sentences: `Seeded_admin_can_log_in_and_reach_dashboard`.
- Arrange / Act / Assert separated by blank lines; one behaviour per test.
- Assert on error **codes** or `Error` instances from `*Errors`, not on message text – except where the message
  is what the user sees on a page.
- No sleeps. No order dependence between tests. Run the integration tests **twice** before handing over a change.
- A new external dependency needs a container or setting in `EShopWebApplicationFactory`.
