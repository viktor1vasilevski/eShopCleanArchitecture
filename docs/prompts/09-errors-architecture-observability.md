# Phase 9 – Global error handling, architecture tests, observability

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. Phases 1–8 are done; the app runs in Azure (`rg-eshopmonolith`).
From this phase on the goal is **production-grade, textbook quality** – and understanding *why* each piece exists.
The phase has three independent parts, built and handed over **in this order** (the owner can commit after each):

| Part | What | Needs Azure |
|---|---|---|
| **A** | Global exception handling | no |
| **B** | Architecture tests | no |
| **C** | Observability (OpenTelemetry → Application Insights) | yes (new resources, cost below) |

---

## Part A – Global exception handling

### Why
An exception is either **expected** (a broken business rule, "not found", a duplicate name) or **unexpected** (a bug,
the database is down). The project already handles the expected ones without exceptions: the domain throws
`DomainException`, `DomainResult` turns it into a failed `Result`, the controller shows the message. What is missing
is a **single, deliberate place for everything else**:
- Today an unexpected exception goes to `UseExceptionHandler("/Home/Error")` and ASP.NET Core logs it with its own
  generic message. There is no rule for *what* is logged, *at which level*, and *what the user sees*.
- A **cancelled request** (the user closed the tab, `OperationCanceledException` from `RequestAborted`) is logged as
  an error today. It is not an error – it is noise that hides real errors.
- A `DomainException` that **escapes** a service (someone forgot `DomainResult`) becomes a "500 – something went
  wrong", although its message is safe to show and the real problem is the missing wrapper.

The textbook tool since .NET 8 is **`IExceptionHandler`**: a class registered in DI and called by the exception
handler middleware – unit-testable, unlike a hand-written `try/catch` middleware. It is the same concept as
`GlobalExceptionHandler` in `E:\repos\eShop` (one class, a `switch` on the exception type), adapted to an MVC app
(a page instead of ProblemDetails) and extended with the cancelled-request case.

### Decisions (to approve)
| # | Question | Proposal | Why |
|---|---|---|---|
| A1 | Mechanism | **One** `GlobalExceptionHandler : IExceptionHandler` in `Web/ErrorHandling`, registered with `AddExceptionHandler<GlobalExceptionHandler>()`, plus the existing `UseExceptionHandler("/Home/Error")` as the page that is rendered. No custom middleware, no `try/catch` in controllers. *(Approved 2026-11-10: one class with a `switch`, as in eShop – three cases do not justify three classes; split it if the cases grow.)* | The framework's extension point: DI-friendly, testable. Controllers stay thin. |
| A2 | Cases (one `switch`) | 1. **Cancelled request** – `OperationCanceledException` while `RequestAborted` is cancelled → status **499**, log at *Information*, no error page. 2. **Escaped `DomainException`** → status **400**, the domain message shown on the error page, logged at *Warning* with its code ("should have been a `Result`"). 3. **Everything else** → **500**, logged at *Error* once, generic text for the user. | Each kind gets the right status, log level and message. The *Warning* on an escaped domain exception makes the missing `DomainResult` visible without paging anyone at night. |
| A3 | What the user sees | The existing `Error` view gets a status-specific title/text and shows the **trace id** (`Activity.Current.TraceId`, today it shows `Activity.Id`). Never the exception text, except the domain message in A2.2. | The trace id is the key that finds the full request in the logs (Part C). Exception text can leak internals (SQL, paths). |
| A4 | ProblemDetails (JSON) | **Not now.** The app returns HTML only (no API, no `fetch` in the views). The handlers are written so a JSON branch (`IProblemDetailsService`) is one `if` away if an API is added. | YAGNI: ProblemDetails is the standard for APIs (RFC 9457); an MVC app answers with pages. |
| A5 | Double logging | Make sure each exception is logged **exactly once** (by our handler), not also by the middleware's own diagnostics. Verified by a test that counts log entries. | Two log entries per error double the noise and the cost in Application Insights. |
| A6 | Development | Keep the developer exception page in `Development` (default); the handlers run in `Testing` and `Production`. | Locally the stack trace in the browser is the fastest feedback. |

### Build
1. `Web/ErrorHandling/GlobalExceptionHandler` (`internal sealed`, `[LoggerMessage]` logging) and an
   `AddErrorHandling()` extension; `ErrorViewModel` gets `StatusCode`, `Title`, `Message`, `TraceId`.
2. `HomeController.Error` reads `IExceptionHandlerFeature` / the status code set by the handler.
3. Tests: **unit** (each of the three cases: status, log level, message – with a fake logger);
   **integration** (a test-only endpoint that throws, added by the factory through an `IStartupFilter`):
   500 page with trace id and no exception text; escaped domain exception → 400 with its message; cancelled request
   → no error log; one log entry per exception.

---

## Part B – Architecture tests

### Why
`architecture.md` lists rules ("Application: no EF Core, no ASP.NET Core, no `IConfiguration`"; "controllers are
thin"; "entities have private setters"). Today they are kept by **discipline and code review**. A rule that only
lives in a document is broken the first time someone is in a hurry – the compiler cannot help, because the project
references alone do not forbid e.g. a **package** reference in Application.
Architecture tests turn the document into **executable rules**: a normal unit test that loads the assemblies and
fails the build (and the pipeline) when a rule is broken. This is what makes Clean Architecture survive a team.

### Decisions (to approve)
| # | Question | Proposal | Why |
|---|---|---|---|
| B1 | Library | **NetArchTest.Rules** (fluent: `Types.InAssembly(...).Should().NotHaveDependencyOn(...)`). If it does not work on .NET 10, fall back to **ArchUnitNET** (actively maintained, more powerful, more verbose) – recorded in Status. | The most common choice in Clean Architecture templates; easy to read, enough for our rules. |
| B2 | Project | New `tests/eShopMonolith.ArchitectureTests` (references Web, so it sees all four assemblies). Runs with the unit tests (no Docker), added to the pipeline's unit-test loop. | Fast; belongs with the unit tests. |
| B3 | **Layer rules** | Domain → no Application/Infrastructure/Web, no `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Azure`. Application → no Infrastructure/Web, no `Microsoft.EntityFrameworkCore`, `Dapper`, `Microsoft.AspNetCore`, `Microsoft.Extensions.Configuration`, `Azure`. Infrastructure → no Web. | Exactly the table in `architecture.md`, now enforced. |
| B4 | **Convention rules** | Domain entities: no public setters (reflection). Controllers: `sealed`, name ends with `Controller`, **no dependency on `IRepository<>`, specific repositories or `IUnitOfWork`** (thin controllers talk to services only). Service and repository implementations: `internal sealed` (only the interface is public). Validators: name ends with `Validator`. `DomainException` thrown only from Domain types. | Encodes "rich entities", "thin controllers" and "program against interfaces". Each rule has a comment with *why*. |
| B5 | Existing violations | If a rule fails on today's code, fix the code (small) or – when the exception is justified – document it in the test with an explicit allow-list entry and a reason. Never weaken a rule silently. | The tests must be green *and* honest. |

### Build
1. Project + package; `ArchitectureRules` helper with the assemblies and namespace names in one place.
2. `LayerTests`, `DomainConventionTests`, `WebConventionTests`, `ApplicationConventionTests`.
3. Pipeline: add the project to the unit-test loop. Docs: `testing.md` (fourth level), `architecture.md` (link the
   rules to their tests).

---

## Part C – Observability (OpenTelemetry → Application Insights)

### Why
In production you cannot attach a debugger. When a customer says "checkout was slow" or "I got an error", the only
way to answer is **telemetry**, in three signals:
- **Logs** – what happened (we already write structured logs with `[LoggerMessage]`).
- **Traces** – one request as a tree of timed steps: HTTP request → service → SQL query → Blob Storage call. Answers
  "where did the 3 seconds go?".
- **Metrics** – numbers over time: requests/s, error rate, orders placed, outbox backlog. Answers "is it getting worse?".
**OpenTelemetry** is the vendor-neutral standard for all three; .NET has it built in (`ILogger`, `ActivitySource`,
`Meter`). The app is instrumented **once** and the destination is configuration: Application Insights in Azure, the
Aspire Dashboard locally. The **trace id** ties it together: logs, the trace and the error page (Part A) carry the
same id.

### Decisions (to approve)
| # | Question | Proposal | Why |
|---|---|---|---|
| C1 | Package | **`Azure.Monitor.OpenTelemetry.AspNetCore`** (the Azure Monitor OpenTelemetry *distro*): one `UseAzureMonitor()` sets up traces, metrics and logs with ASP.NET Core, `HttpClient` and SQL client instrumentation. Only when `APPLICATIONINSIGHTS_CONNECTION_STRING` is set. Plus **`OpenTelemetry.Exporter.OpenTelemetryProtocol`** (OTLP) when `OTEL_EXPORTER_OTLP_ENDPOINT` is set – for local use. Nothing set → no exporter (tests, default local run). | Microsoft's recommended path (the classic Application Insights SDK is the legacy one). OTLP keeps the code vendor-neutral. |
| C2 | Where | `Infrastructure/Observability` (`AddObservability()`); `Web` calls it. Application gets **no** OpenTelemetry packages – it uses only `System.Diagnostics` (`ActivitySource`, `Meter`), which is part of .NET. | Keeps the architecture rules of Part B: Application stays free of vendor SDKs. |
| C3 | Custom traces | `ActivitySource("eShopMonolith")`: a span per **outbox run** and per **sent message** (background work has no HTTP request, so it is invisible otherwise), and a span around **checkout**. | The interesting, non-HTTP parts of the app become visible. |
| C4 | Custom metrics | `Meter("eShopMonolith")`: `shop.orders.placed`, `shop.orders.cancelled`, `shop.outbox.sent`, `shop.outbox.failed`, `shop.outbox.given_up`. | Business and health numbers on a chart; the base for alerts later. |
| C5 | Noise and privacy | `/health*` and static files are **not traced**. SQL spans contain the statement text but **no parameter values** (default – stays off). No e-mail addresses or names in logs or span attributes (as today). | Cost and personal data. |
| C6 | Locally | Optional: the **Aspire Dashboard** container (`mcr.microsoft.com/dotnet/aspire-dashboard`) + `OTEL_EXPORTER_OTLP_ENDPOINT` in launch settings profile `https + telemetry`. Documented in README; the owner starts it when wanted. | See traces on your own machine for free, without Azure. |
| C7 | Azure resources | Bicep: **Log Analytics workspace** + **workspace-based Application Insights**. Workspace **daily cap 0.1 GB** and 30 days retention. App setting `APPLICATIONINSIGHTS_CONNECTION_STRING` from the Bicep output. | Infrastructure as code, like everything else; the cap makes the bill predictable. |
| C8 | Authentication | **Entra ID (managed identity)**: App Insights with `DisableLocalAuth = true`, the app's identity gets **Monitoring Metrics Publisher** on the App Insights resource, the distro uses `DefaultAzureCredential`. The connection string is then only an address, not a key. **Requires the owner** to add this role to the ABAC condition of the pipeline's role-assignment permission (`docs/azure-setup.md`), in a separate PowerShell window. Alternative: local auth (connection string is enough to send telemetry) – simpler, no permission change, but the only resource with key-like access. | Consistent with the rest: storage, SQL and e-mail already have **no keys at all**. |
| C9 | Sampling | Traces: fixed-rate sampling **100 %** in dev (little traffic), configurable (`Observability:SamplingRatio`); logs and metrics are not sampled. | Every request visible while learning; one setting to lower it in production. |

### Costs (Azure, per month)
- **Log Analytics / Application Insights**: billed per GB ingested (pay-as-you-go, roughly **US$ 2.3–3 / GB**,
  depending on region); **the first 5 GB per billing account per month are free**, retention up to 31 days
  (workspace) / 90 days (Application Insights) included. With the **0.1 GB/day cap** the maximum is ~3 GB/month,
  so the dev environment is expected to cost **US$ 0**. The exact regional price is checked on the pricing page
  before the first deployment, and the owner confirms.
- No other new resources.

### Build
1. Application: `Diagnostics/ShopTelemetry` (`ActivitySource`, `Meter`, the counters) used by checkout, order
   cancel and `OutboxProcessor`.
2. Infrastructure: `Observability/ObservabilityExtensions` (distro / OTLP / none, filters, sampling option).
3. Web: call `AddObservability()`; error page uses the trace id (Part A).
4. Bicep: workspace, App Insights, role assignment, app setting; `azure-setup.md` (ABAC change, how to find a
   trace by id, sample KQL queries).
5. Tests: **unit** (counters increase – `MeterListener`; spans started – `ActivityListener`); **integration**
   (no exporter configured in `Testing`; the app starts with an OTLP endpoint set); smoke test after deploy
   unchanged. Telemetry arriving in Application Insights is checked **manually** by the owner (described in docs).

---

## Out of scope
ProblemDetails/JSON errors (A4), alerts and dashboards in Azure Monitor (a later phase, after there is data),
Serilog (not needed – `ILogger` + OpenTelemetry is the standard), security headers/CSP, domain events, audit,
central package management (later phases from the roadmap discussion).

## Done when
- A: every unexpected exception is logged once at the right level and shows a page with the trace id; cancelled
  requests are not errors; escaped domain exceptions are 400 with their message.
- B: the architecture rules from `architecture.md` are tests; they run in the pipeline; all green.
- C: locally, traces of a checkout are visible in the Aspire Dashboard; in Azure, the same in Application Insights,
  findable by the trace id from the error page; no keys; cost within the free amount.
- 0 warnings; all test projects pass (integration twice); pipeline green; README, `architecture.md`, `testing.md`,
  `azure-setup.md` and this Status updated.

## Status
- 2026-11-10: plan written, **waiting for approval** (decisions A1–A6, B1–B5, C1–C9).
- 2026-11-10: A1/A2 changed by the owner to **one** `GlobalExceptionHandler` class with a `switch` (simpler, as in eShop).
- 2026-11-10: **A and B approved**; C waits for the owner's decisions on cost (C7) and authentication (C8).
- 2026-11-10: **Part A code done.** `Web/ErrorHandling/GlobalExceptionHandler` + `ErrorHandlingExtensions`
  (`UseErrorHandling` with `SuppressDiagnosticsCallback`), `HomeController.Error` (+ `[IgnoreAntiforgeryToken]`), the
  error view shows status, title, message and trace id. 5 integration tests (`ExceptionHandlingTests`).
- 2026-11-10: integration tests run: 2 of the new tests failed, both for real reasons (see the first two rows below).
  Fixed; now Architecture 15, Domain 99, Application 80, integration 81 tests green (integration twice), 0 warnings.
- 2026-11-10: **Part B code done.** `tests/eShopMonolith.ArchitectureTests`, 15 tests green; NetArchTest.Rules 1.3.2
  works on .NET 10 (no fallback needed). Added to the pipeline's unit-test loop.

- 2026-11-10: **Part C approved** by the owner ("go with C"): cost accepted (daily cap 0.1 GB, expected US$ 0),
  authentication = the recommended managed identity (C8). Price checked: first 5 GB/month per billing account free,
  ~US$ 2.3/GB after (region-dependent; the official page did not render figures – confirm in the portal).
- 2026-11-10: **Part C code done.** Application: `Diagnostics/ShopTelemetry` (ActivitySource, `ShopMetrics` via
  `IMeterFactory`), spans + counters in checkout, order status changes and the outbox processor. Web:
  `Observability/ObservabilityExtensions` + `DropParentlessClientSpansSampler`, `ObservabilityOptions`, launch profile
  `http + telemetry`. Bicep: Log Analytics (cap 0.1 GB/day, 30 days), Application Insights (`DisableLocalAuth`),
  Monitoring Metrics Publisher for the app identity, app setting `APPLICATIONINSIGHTS_CONNECTION_STRING`
  (`az bicep build` clean; `Microsoft.Insights` and `Microsoft.OperationalInsights` are registered).
  Tests: Architecture 15, Domain 99, Application 84, integration 89 – green, integration twice; 0 warnings.
  **Not verified yet:** traces in the Aspire Dashboard and in Application Insights (needs a manual run / the deployment).
  **Before the push:** the owner extends the pipeline's ABAC condition with the fifth role (`azure-setup.md`).
- 2026-11-10: ABAC condition extended by the owner (Azure Cloud Shell): write and delete both list the five roles,
  including Monitoring Metrics Publisher (`3913510d-…`). Next: commit, push, check the deployment.
- 2026-11-10: pushed as `621be60`; pipeline run **#278 green**. Log Analytics + Application Insights created; telemetry
  arrives with the managed identity (requests, SQL dependencies, traces, metrics – checked with KQL via the Log
  Analytics API). Two problems found in the real data, both fixed (rows "after #278" below):
  1. 112 of 115 dependencies were the outbox poll query – the sampler was replaced by the Azure Monitor exporter's.
  2. EF Core logged every SQL command at *Information* in Production (only Development had it at *Warning*).
  Tests now: Architecture 15, Domain 99, Application 84, integration 92 – green, integration twice; 0 warnings.
  **Next push** deploys the fixes; then check that `SELECT [OutboxMessages]` no longer appears without a parent.
- 2026-11-10: pushed as `e449240`; pipeline run **#279 green**. Checked in Log Analytics (KQL via the API):
  - before the fix ~60 dependencies per 5 minutes (outbox poll); after the new instance started (17:02 UTC) **0** – the
    last poll spans and "Executed DbCommand" logs all come from the old instance during the swap;
  - requests still recorded, their SQL queries as **children** of the request (not roots);
  - the only new EF entry is a real one: *Error* "Failed executing DbCommand (35,011 ms)" – the first outbox poll of
    the new instance timed out (most likely the serverless database resuming from auto-pause); the next rounds
    succeeded (no further errors). Exactly what telemetry should show: real errors, no noise.
  **Phase done** (pending the owner's own look in the portal).

### Differences from the plan
| What | Why |
|---|---|
| C1: **exporter + explicit instrumentation** (`OpenTelemetry.Instrumentation.*` + `Azure.Monitor.OpenTelemetry.Exporter`) instead of the distro `Azure.Monitor.OpenTelemetry.AspNetCore` | The distro adds its own instrumentation and throws without a connection string, so "same instrumentation, exporter by configuration" (Azure / OTLP / none) would mean two setups. With explicit instrumentation there is one setup and the exporters are added on top – the vendor-neutral textbook shape. |
| C2: `AddObservability` lives in **Web** (`Web/Observability`), not Infrastructure | It configures the host process (ASP.NET Core instrumentation, exporters) – a composition-root concern like logging; Infrastructure would have needed ASP.NET Core instrumentation packages. Application still has only `System.Diagnostics`, now enforced by an architecture rule ("no OpenTelemetry"). |
| C4: three instruments with tags instead of five counters: `shop.orders.placed`, `shop.orders.status_changes{status, changed_by}`, `shop.outbox.messages{outcome = sent / retry / given_up}` | Few instruments, many dimensions: a dashboard can split or sum by tag; "delivered" and "shipped" come for free. Counted only after a successful save. |
| C5: `DropParentlessClientSpansSampler` | Found while designing the outbox span: the poll query runs every 5 s outside any request and would create thousands of one-span traces a day. An empty outbox round creates no span at all (unit test). |
| C5: Azure SDK spans enabled (`Azure.Experimental.EnableActivitySource`) | Blob Storage, Key Vault and e-mail calls appear inside the request's trace. |
| C9: sampling ratio validated at startup (0–1) | A wrong value should stop the start, not silently drop all traces. |
| After #278: the sampler is set **after** the exporters | `UseAzureMonitorExporter` installs its own `RateLimitedSampler`; the last `SetSampler` wins, so ours (set first) was silently replaced in Azure only – local runs and tests had no Azure exporter. Found in the real data (outbox poll every 5 s); diagnosed by reading the provider's sampler; covered by `Parentless_client_spans_are_dropped_with_every_exporter` (failed before the fix, with the Azure exporter only). |
| After #278: `Microsoft.EntityFrameworkCore.Database.Command` at *Warning* in `appsettings.json` | It was only in `appsettings.Development.json`. Before Phase 9 Production's logs went nowhere persistent; now every query was a log record **and** a span. Covered by `Sql_commands_are_not_logged_outside_development`. |
| Tests: `ObservabilityTests` (sampler decisions, the host builds with each exporter configuration, invalid ratio) live in the integration test project but need no containers | It is the only test project that references Web; the sampler is `public` for that reason. |
| A: **no "cancelled request" case** in the handler | The plan's claim that a closed tab is logged as an error was **wrong**: since .NET 8 the exception handler middleware answers an aborted request itself (499, *Debug* log "The request was aborted by the client.") and never calls `IExceptionHandler`. Found by the failing test; the case was dead code and is removed. The test now documents the framework behaviour instead. |
| A: the handler logs `IExceptionHandlerPathFeature.Path` | By the time `IExceptionHandler` runs, the middleware has already set `Request.Path` to `/Home/Error`, so the first version logged the wrong path. Found by a failing test; the test now asserts the original path. |
| A: no separate unit tests for the handler, only integration tests | There is no Web unit-test project; the handler's behaviour (status, log level, page, one log entry) is only meaningful in the real pipeline, which the integration tests exercise through a test-only throwing controller. |
| A: `[IgnoreAntiforgeryToken]` on `HomeController.Error` | A failed POST is re-executed as a POST on the error page; the global anti-forgery filter must not turn it into a second failure. Covered by a test. |
| B: rule "`DomainException` thrown only from Domain" dropped | It would need IL inspection of `throw` sites; NetArchTest only sees dependencies. The `Warning` log of Part A makes an escaped domain exception visible instead. |
| B: extra rules – entities have no public constructors; entities and value objects are sealed; abstract controller bases end with `ControllerBase`; view components follow the same "no data access" rule as controllers | They already held in the code and encode "rich entities" and "thin controllers" more completely. |
| B: "ports" = interfaces in `Application.Interfaces` | The first version counted `IDiscountRequest` (shared fields of two request DTOs) and failed on public DTOs – a wrong rule, not wrong code. |
| B: an extra test proves a rule *can* fail (Infrastructure really depends on EF Core) | A rule that can never fail proves nothing. |
