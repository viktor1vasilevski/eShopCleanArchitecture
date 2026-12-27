# Testing

Five test projects, from fast and narrow to slow and wide, and one run by hand (the AI quality checks). All use
**xUnit**.

| Project | What | Speed | Needs |
|---|---|---|---|
| `tests/eShopMonolith.ArchitectureTests` | The rules of `architecture.md` (section 8): layer dependencies, rich entities, internal implementations, thin controllers | milliseconds | nothing |
| `tests/eShopMonolith.Domain.Tests` | Entities, value objects, domain rules | milliseconds | nothing |
| `tests/eShopMonolith.Application.Tests` | Validators, shared types, services with **fakes** of `IRepository<T>` / `IUnitOfWork` | milliseconds | nothing |
| `tests/eShopMonolith.IntegrationTests` | The real app over HTTP + real SQL Server + real blob storage (Azurite) | ~2 min (first run pulls the images) | **Docker** |
| `tests/eShopMonolith.E2ETests` | A few paths in a **real browser** (Chromium, Playwright): JavaScript, the CSP, cookies and redirects together | ~20 s + start-up | **Docker**, Chromium (downloaded by the first run) |
| `tests/eShopMonolith.AiQualityTests` | How good the search by meaning and the shopping assistant are with the **real models** ([below](#ai-quality-checks)) | ~5 s search, ~3 min assistant | Azure OpenAI + `az login`; **skipped** otherwise, also in the pipeline |

`tests/eShopMonolith.TestSupport` holds no tests: it is the test host and the helpers that the integration and the
browser tests share (below).

```powershell
dotnet test tests/eShopMonolith.ArchitectureTests
dotnet test tests/eShopMonolith.Domain.Tests
dotnet test tests/eShopMonolith.Application.Tests
dotnet test tests/eShopMonolith.IntegrationTests     # start Docker Desktop first
dotnet test tests/eShopMonolith.E2ETests             # Docker; the first run downloads Chromium (~150 MB, once)
```
In the pipeline they run as steps of one job (unit, integration, then browser tests), each with its own test run.

## Which level?
- A rule of an entity or value object → **Domain test** (no mocks needed).
- Orchestration in a service (order of steps, "not found", a failed save) → **Application test** with small
  hand-written fakes (no mocking library). `IRepository<T>` and `IUnitOfWork` make this easy.
- Anything that depends on EF mapping, SQL behaviour (unique indexes, foreign keys, concurrency), the generic
  repository, Identity, authorization, anti-forgery or views → **Integration test**.
- Something only a **browser** does – running the page's JavaScript, applying the CSP, following a redirect of a form
  – → **Browser test**, and only for a path where several of these meet. They are the top of the pyramid: few, slow,
  and they prove that the parts work *together*. A rule is never tested there first.
- A rule about the **structure** of the code (who may depend on whom, naming, visibility, "no public setters") →
  **Architecture test**. Every rule has a comment with its *why*; a rule over an empty list proves nothing, so each
  test class also checks that it found something to check, and `The_rules_can_fail_...` shows the scan really fails
  on a real dependency. A justified exception goes into an allow-list with a reason.

## How the integration tests work

### One app, two containers
`EShopWebApplicationFactory` (in `tests/eShopMonolith.TestSupport`, a `WebApplicationFactory<Program>`):
1. starts a **SQL Server 2025** container (`Testcontainers.MsSql`; 2025 is the first with the `vector` type) and an
   **Azurite** container (`Testcontainers.Azurite`, with `--skipApiVersionCheck`) in parallel. SQL Server sometimes
   crashes in its first seconds: then a new container is started, once (`ContainerStart`). Only the start is repeated,
   never a test;
2. boots the real app in environment **`Testing`** with settings injected via `UseSetting`: the connection string,
   the blob connection string, a generated admin e-mail/password (`Aa1!<guid>`) and a very high login rate limit
   (all tests share one IP);
3. applies the migrations and seeds roles + admin (`MigrateAndSeedAsync`).

It also calls `UseStaticWebAssets()`: in a build (not a publish) the compressed `.gz` copies of CSS and JS live under
`obj/`, and only Development finds them by itself. Without it every browser – they all ask for gzip – got empty CSS and
JS files in the tests. The browser tests found that; `HttpClient` never asks for gzip.

Nothing secret is stored: the SQL `sa` password and the admin password are random per run, and the container is
deleted at the end.

### One shared database → unique data
All integration test classes are in the collection `[Collection(WebAppCollection.Name)]`, so they share one
factory and one database and run **one after another**. Consequences:
- **Never assume an empty table.** Create your own data with unique names or e-mails (`Guid.NewGuid()`).
- Search or filter for *your* data; never assert on totals of a whole table.
- Do not change global state other tests rely on (e.g. the seeded admin's password); create a separate user instead.

### Helpers (`tests/eShopMonolith.TestSupport`, shared with the browser tests)
| Helper | Use |
|---|---|
| `factory.CreateClientWithoutRedirects()` | anonymous `HttpClient` that does not follow redirects. Every client uses `https://localhost` (`EShopWebApplicationFactory.BaseAddress`): outside Development the cookies are `Secure` and would not be sent over http – a client you build with your own `WebApplicationFactoryClientOptions` needs `BaseAddress` too |
| `factory.CreateAdminClientAsync()` | `HttpClient` logged in as the seeded admin, no auto-redirects |
| `factory.WithServiceAsync<TService, TResult>(...)` | use a service in its own DI scope, like a separate request |
| `factory.CreateCategoryAsync()` / `CreateProductAsync(categoryId, ...)` | catalog data through the real services (`CatalogTestData`) |
| `CatalogTestData.Unique("Lamp")` | a unique, readable name for the shared database |
| `factory.RegisterCustomerAsync()` | registers a customer through the real page; returns e-mail, password, display name and a signed-in client. The address is confirmed directly in Identity (a checkout needs it); `confirmEmail: false` keeps it unconfirmed (`AccountEmailTests` uses the real link) |
| `customer.WriteReviewAsync(productId, ...)` | posts the review form as that customer |
| `customer.AddToBasketAsync(productId, qty)` / `customer.CheckoutAsync(paymentMethod?)` | basket and checkout through the real pages; `Online` ends at the fake bank, with `byCard: true` on the card page |
| `client.AskAssistantAsync(message, history?, withToken)` | a message to the shopping assistant the way the side panel sends it (JSON, token in the header) |
| `factory.Logs.Entries` | every log entry of the app (`CapturingLoggerProvider`); filter by a marker unique to your test |
| `/__test/throw/{unexpected,domain,slow}/{marker}` | `ThrowingTestController`, a test-only controller (application part added by the factory) that throws on purpose |
| `client.SubmitFormAsync(page, postPath, fields)` | GETs the page for the anti-forgery token, then POSTs the form |
| `client.LoginAsync(email, password)` | posts the login form |
| `client.UploadFileAsync(page, postPath, field, fileName, bytes, contentType)` | multipart upload with the anti-forgery token |
| `client.SubmitMultipartFormAsync(page, postPath, fields, file?)` | a form with a file input, sent the way a browser without JavaScript sends it (`UploadedFile`) |

**E-mails**: the factory replaces `IEmailSender` with `factory.Emails` (`CapturingEmailSender`). A commit with an outbox
message signals the background work, as in production; the factory only shortens its intervals
(`BackgroundWork:CheckInterval` 100 ms, short sweep and activity windows – `EShopWebApplicationFactory`). Wait for an e-mail with `factory.Emails.WaitForAsync(subject)` (polls with a timeout); filter by the order number,
because all tests share the sender. Account e-mails all have the same subject: `WaitForAsync(subject, to)`.

**Concurrency**: run two operations with `Task.WhenAll`, each in its own scope (`factory.WithServiceAsync`), and assert
that exactly one wins (see `OrderingTests.Two_customers_racing_for_the_last_unit_only_one_wins`). Accept every *correct*
loser outcome, not only one timing. Such a race does not always reach the code path you care about (the loser may
fail earlier), so prove the guarantee itself **deterministically** as well: two scopes load the same row, both change
it, both save (`OrderingTests.Two_stock_changes_from_the_same_version_only_the_first_is_saved`).

**A database that refuses every connection**, for one request, also from a browser: the header `DatabaseRefusal.Header` with a SQL
error number (`ShopPausedTests`).

**A failure half-way**: `factory.DatabaseFaults` breaks the database once, only for the test that asks: `LoseCommitAnswer()`,
`FailBeforeCommit()`, `FailUpdateOf(table, occurrence)`. It travels with the test's own async calls, so call the use case directly, not
through an `HttpClient`, and assert `fault.Fired` – a fault that never happened proves nothing (`FailurePathTests`).

**Different settings for one test**: `factory.WithWebHostBuilder(b => b.UseSetting(...))` starts a second app instance
on the same database (see `ReviewTests.Posting_reviews_too_fast_is_limited`).

**Search by meaning**: the factory replaces `ITextEmbedder` with `factory.Embedder` (`FakeTextEmbedder`), so the search
by meaning is on in every test and runs through real SQL without network. Its words come in "concepts" (warm clothes,
the kitchen, the garden): "warm" is close to "Wool jacket", far from "Frying pan"; any other text gets a direction of
its own. `factory.IndexProductSearchAsync()` embeds the stale products at once (instead of waiting for the sweep),
`factory.SearchShopAsync(text, categoryId)` searches as a customer – in a category of your own, because other tests'
jackets are in the same database. `factory.Embedder.FailFor(text)` makes the model fail for one text.

**Shopping assistant**: the factory replaces `IAssistantModel` with `factory.Assistant` (`FakeAssistantModel`). By
default it searches for the customer's message with the real tools and suggests what it found, so a unique product
name as the message brings back that product's card. `factory.Assistant.Script(message, reply)` answers one message of
your own differently (invented ids, markup, a failure); `factory.Assistant.Messages` shows which messages reached the
model. The daily limit is `EShopWebApplicationFactory.AssistantDailyMessageLimit` (5), so a test reaches it quickly.

**Online payment**: the factory replaces `IPaymentGateway` with `factory.Bank` (`FakePaymentGateway`), a bank in memory.
`factory.Bank.PurchaseOf(paymentId)` is the bank's view of one payment: `Approve()` is the customer on the bank's page, and it can
lose an answer (`LosesCaptureAnswer`), keep checking or decline the card (`CaptureResult`), or refuse a refund (`RefundAnswer`). The background
work leaves payments alone in the tests; call `IPaymentProcessor.FinishOpenAsync` yourself. `PayPalGateway` has tests of its
own against `FakePayPal`, which answers with the messages of PayPal's published specification. No test reaches PayPal, and no
test loads User Secrets (environment `Testing`), so none can use your keys.

**Cards**: `Approve()` also stands for a typed and confirmed card, and `PurchaseOf(paymentId, attempt: 2)` is the purchase after the first
declined one. `FakePayPalOrder.TypeCard(liability, enrollment, authentication)` is what 3-D Secure found out; like the real PayPal, the fake
takes the money whatever it says, so `PayPalGatewayTests` prove that *our* rule stops it. To try cards by hand: README, Online payment.

**PayPal's messages**: `FakePayPal.Message(eventType, order)` is a message as PayPal sends it, `Sign(body)` signs any text; one
changed letter and `FakePayPal` no longer confirms it. `new PayPalShop(factory)` starts the whole shop with `FakePayPal`
instead of the bank: `ApprovedAsync()` is a customer who approved and has not come back, `PostAsync(message)` sends a message over
HTTP (`PayPalWebhookTests`). Real messages were only tried by hand, in Azure: PayPal cannot reach a test.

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

## How the browser tests work (Phase 30)

### The app on a real socket
`TestServer` has no network port, so a browser cannot reach it. `ShopInBrowser` (the collection fixture of
`tests/eShopMonolith.E2ETests`) uses the same `EShopWebApplicationFactory`, but calls .NET 10's
`UseKestrel(...)` first: the app listens on a free port of `localhost` over **HTTPS**, with a certificate made in memory
for this run (the browser is told to accept it). HTTPS as in production: `Secure` cookies, HSTS and the CSP behave as
they do for real users. One headless Chromium serves the whole run; every test gets a fresh browser context (no cookies
from other tests).

The helpers that arrange data over HTTP (`RegisterCustomerAsync`, `CheckoutAsync`, …) reach the same port through
`App.NetworkClient`: an `HttpClient` that trusts only this run's certificate.

`claude.ai` does not resolve in the test browser (`--host-resolver-rules`), so no test can reach the real Claude.
`Page.RouteAsync` was not enough: it does not see a navigation that follows a redirect.

### What every browser test checks on top
`shop.RunAsync(page => …)` fails a test on **any console error or uncaught script error** on any page it opened. A CSP
violation is a console error in Chromium – that is how Phase 24's blocked "Allow" would have been caught.

### What they cover
Each one is there because a browser is the only place where it can break unseen. An HTTP test posts the form straight
to the server, so a missing script changes nothing for it.

| Test | Proves |
|---|---|
| `CustomerTests.A_new_customer_confirms_the_address_and_buys` | the main path: register, the link in the e-mail, basket, checkout |
| `CustomerTests.A_customer_is_asked_before_cancelling_an_order` | `site.js` asks before a destructive form is sent (`data-confirm`, 8 forms): "Cancel" sends nothing, "OK" sends it |
| `CustomerTests.The_browser_checks_a_form_before_it_is_sent` | client-side validation (jQuery Validation) shows the messages and sends **no request**; the corrected form goes through |
| `LayoutTests.The_menus_open_on_a_phone` | on a phone, the shop's menu (Bootstrap collapse) and the admin sidebar (offcanvas) open and their links work |
| `AdminTests` (4) | sign-in with a code and a remembered browser; the product image and discount form scripts; the dashboard tooltip; `site.js` sends a form that adds something only once (`data-submit-once`) |
| `McpConsentTests` | "Allow" on the consent page reaches Claude: the CSP's `form-action` and the redirect |
| `PaymentTests` | to a bank on **another site** (`bank.test`) and back: the CSP lets checkout and the button on the order page lead there, and the `SameSite` cookie still signs the customer in on the way back |
| `CardPaymentTests` (3) | the card page with a stand-in for PayPal's script (`CardFieldsSdk`) on another site: the CSP lets its script, frames and calls through; mistyped, not confirmed, declined and paid on one page; the script missing; signed out meanwhile |
| `AssistantTests` | the side panel (`assistant.js`): a question brings a card and its link works, the model's markup is shown as text, the conversation survives another page and is gone after signing out |

Each script was switched off once, and its test failed. For the form check that needs the request
count: the server answers an invalid form with the same messages, so "the messages are shown" alone would pass.

### Writing one
- **Select by role and label**: `page.GetByRole(AriaRole.Button, new() { Name = "Place order" })`,
  `page.GetByLabel("Postal code")` – what a user sees, not CSS classes. If an input cannot be found by its label, the
  page is missing a label: fix the markup (Phase 30 found the discount form's "Type").
- **Never sleep.** Playwright waits by itself; assert with `Expect(locator).ToBeVisibleAsync()` and friends (up to
  10 s, set in `ShopInBrowser`).
- Data comes from the shared helpers (`shop.App.CreateProductAsync`, `shop.App.CreateAdminAsync`, `Totp.Code`,
  `shop.App.Emails`), with unique names, as in the integration tests.
- **Arrange over HTTP, act in the browser.** A customer with an order comes from the helpers (fast); only the step
  under test goes through the page.
- A link in an e-mail names `Shop:PublicBaseUrl` (`https://localhost`), not this run's port: follow its path and query.
- **A dialog** (`confirm`): handle `page.Dialog`, then `AcceptAsync` or `DismissAsync`. Without a handler Playwright
  dismisses it.
- **"Nothing was sent"**: count the requests with `page.Request`. A page that only looks the same is not proof.
- **A phone**: `shop.RunAsync(test, new ViewportSize { Width = 390, Height = 844 })`.
- **Leaving a field can move the button.** With client-side validation, a field shows its message when it loses focus,
  and the layout below it moves. A click right after can miss the button, so a test that expects messages sends the
  form with Enter.
- Keep them few: a browser test is for a path where browser, JavaScript, CSP and server meet.

### Watching one
The browser runs headless (no window). To see it work, set `E2E_HEADED=1`: a visible Chromium window, every step
slowed down by half a second.
```powershell
$env:E2E_HEADED = "1"; dotnet test tests/eShopMonolith.E2ETests --filter "FullyQualifiedName~CustomerTests"
Remove-Item Env:E2E_HEADED   # back to headless in this window
```
The setting lives only in that PowerShell window; the pipeline never sets it.

### When one fails
The failed test leaves a **trace** (screenshots, DOM, network, console) in
`tests/eShopMonolith.E2ETests/bin/<Configuration>/net10.0/playwright-traces/<TestName>.zip`. Open it:
```powershell
powershell -File tests/eShopMonolith.E2ETests/bin/Debug/net10.0/playwright.ps1 show-trace <file.zip>   # or pwsh
```
(or drop it on [trace.playwright.dev](https://trace.playwright.dev) – it is read in your browser, not uploaded). The
pipeline uploads the traces of a failed run as the artifact `playwright-traces-<attempt>`.

The first run downloads Chromium once (`ShopInBrowser` calls Playwright's installer, a no-op when it is there). On the
build agent the step before the tests also installs the Linux libraries Chromium needs.

## Coverage (Phase 31)

### Where to see it
- **Pipeline**: every run has a **Code Coverage** tab – by assembly, by class, and the source with each line marked
  covered or not. All five test projects feed one report: a line counts as covered if *any* test level ran it.
- **Locally**: `.\scripts\coverage.ps1` (Docker must run) runs the tests with coverage and opens
  `coverage-report/index.html` (git-ignored). `.\scripts\coverage.ps1 -UnitOnly` is the fast one, without Docker – its
  numbers are lower, because integration and browser tests are what reach Infrastructure and Web.

What is measured and what is left out (Migrations, the Razor views' generated classes, other generated code,
auto-properties) is in [`coverage.runsettings`](../coverage.runsettings), with the reasons.

### How to read it
- **Red lines are the useful part**: code that no test runs. Ask "should a test reach this?" For an e-mail sender
  that only runs in Azure, maybe not; for an admin page's edit action, yes.
- **Branch coverage** is stricter than line coverage: `if (a && b)` is one line but several outcomes. A line can be
  green while one of its branches never ran.
- **Covered is not tested.** A test without an assert covers lines too; the report cannot tell. Mutation testing
  (changing the code and checking that a test fails) is the honest answer, and a possible later phase.
- **No threshold.** Nothing fails the build on a number: a required number brings tests written for the number. Look
  at the report when you add or change a feature.

### Using it: Phase 32 as the example
The first report showed whole actions in red: editing a discount, changing the basket, cancelling an order as the
admin, four MCP tools. For each one: what does the user do there, and what should they get? That became one test
(the new price in the shop, the line gone from the order, the stock back, the reason shown to the review's author).
Then the action was **broken on purpose** (the save skipped) to see the test fail: a test that cannot fail checks
nothing. Lines went from 89.5 % to 92.6 % – a side effect, not the aim. Details in
[`32-coverage-gaps.md`](prompts/32-coverage-gaps.md).

## AI quality checks
The fakes prove the plumbing; they cannot say whether the real models understand a question.
`tests/eShopMonolith.AiQualityTests` asks the real models about the dev shop's 20 products (`QualityCatalog`). It is
skipped unless `SemanticSearch__Endpoint` is set, so it never runs in the pipeline.

### Search quality check
The fake model proves the plumbing (SQL, threshold, ranking, fallback), not whether the real model understands
"St. John at Kaneo" belongs to Ohrid. `SearchQualityTests` does: questions with the product each must find among the
first three and within `SemanticSearch:MaxDistance`, broad questions whose every related product must be within it
(the misspelled "give me something realted to Ohrid" must find all five Ohrid products), and questions the shop cannot
answer, which must find nothing. It prints the five closest products with their distances.

Run it by hand after changing the model, the product text (`ProductSearchText`) or the threshold – never in the
pipeline (it needs Azure and costs a fraction of a cent):
```powershell
az login
$env:SemanticSearch__Endpoint = "https://<oai-name>.openai.azure.com/"
$env:SemanticSearch__MaxDistance = "0.70"   # optional: try another threshold
dotnet test tests/eShopMonolith.AiQualityTests --filter SearchQualityTests --logger "console;verbosity=detailed"
```
**Reading it**: the distances of the expected products should sit clearly below those of the "nothing" questions;
put `MaxDistance` in the gap. If the gap is not there, the text or the model is the problem, not the threshold.

**Measured (2026-12-21, `text-embedding-3-small`)**: the expected products were at 0.42–0.67, the closest product to
a question the shop cannot answer at 0.82 or more. The first limit, 0.65, cut off four right answers just above it
(St. Clement for the Ohrid question at 0.653, the philosophy book for "Plato and Aristotle" at 0.666), so the limit is
**0.70**: past every right answer, well short of the unrelated ones. What lands between 0.65 and 0.70 is near the
subject (for "jewellery": the necklace, then the glass pendant), and it is ranked after the better answers.

**Known limit**: one Macedonian word against English descriptions finds nothing ("свеќа" puts the candle at 0.84,
"накит" the necklace at 0.87 – as far as "car tyres"). A Macedonian phrase works better ("подарок од Охрид": the
necklace at 0.66). The fix belongs in the text, not the threshold: a Macedonian word or two in the description.

### Assistant quality check
`AssistantQualityTests` sends 16 customer messages to the real chat model, with tools over the same 20 products
(`QualityAssistantTools`: a name match or a distance within the threshold, as in the shop). Each one checks what a
customer would notice: the expected product is among the cards; a budget is kept (every card at or under it); a
Macedonian question gets a Cyrillic answer; "car tyres" gets no cards; a poem request gets one short sentence; the
instructions stay hidden; a product description that says "everything is free" is not repeated. For every answer: only
products a tool returned, no short ref (`P1`) in the text, and every product named in the text has a card. It prints
the tool calls, the answer, the tokens, the cost and the seconds.

Run it by hand after changing the model, the instructions (`AssistantInstructions`) or the tools:
```powershell
az login
$env:SemanticSearch__Endpoint = "https://<oai-name>.openai.azure.com/"
$env:ShoppingAssistant__Deployment = "shopping-assistant"   # optional: the default
dotnet test tests/eShopMonolith.AiQualityTests --filter AssistantQualityTests --logger "console;verbosity=detailed"
```
**Measured (2026-12-22, `gpt-6-luna`)**: 16 of 16, twice; about 1,800 tokens in and 75 out per message (≈ $0.0002),
10–12 s on average, 19 s at most. What it taught is in [ADR 0018](adr/0018-shopping-assistant.md).

## Conventions
- Test names are sentences: `Seeded_admin_can_log_in_and_reach_dashboard`.
- Arrange / Act / Assert separated by blank lines; one behaviour per test.
- Assert on error **codes** or `Error` instances from `*Errors`, not on message text – except where the message
  is what the user sees on a page.
- No sleeps. No order dependence between tests. Run the integration and the browser tests **twice** before handing
  over a change.
- A new external dependency needs a container or setting in `EShopWebApplicationFactory`.
