# Phase 41 – Search by meaning

Read [`docs/architecture.md`](../architecture.md) (data access, outbox and background work), `CatalogService` and
`BackgroundWorkService` first.

## Goal
Today the shop's search box finds a product only if its **name contains** the typed text. After this phase it also
finds products by **meaning**:

- *"something warm for winter"* finds the wool jacket and the scarf, although neither name has "warm" or "winter";
- *"топла јакна"* (Macedonian) finds "Winter jacket": the embedding model knows many languages;
- *"Nike Air"* still finds exactly that product, first, as today.

A new product is found by name at once and by meaning a few minutes later (the next background round). If the AI
service is slow, down or not configured, the search works by name only, exactly as today. Nobody sees an error.

This phase is also the groundwork for Phase 42 (a shopping assistant): the assistant's "find products" tool will be
this search.

## Learning focus
- **Embeddings**: a text becomes a list of 1536 numbers; texts with similar meaning get vectors that point in a
  similar direction. **Cosine distance** measures that: 0 = same meaning, larger = further apart.
- **The `VECTOR` type in SQL**: Azure SQL (and SQL Server 2025) stores vectors in a column and compares them with
  `VECTOR_DISTANCE`. EF Core 10 maps it (`SqlVector<float>`, `EF.Functions.VectorDistance`). No separate search
  service: the vectors live in the database the shop already has.
- **Hybrid search**: matching the name and matching the meaning together, in one SQL query with one ranking.
- **Graceful degradation**: the AI part is an extra, never a new way to fail. Timeout, fallback, a log entry.
- **Eventual consistency, on purpose**: the vector is computed after the save, in the background, not in the admin's
  request. The admin's Save never waits for an outside service.
- **Managed identity to Azure OpenAI**: keys switched off on the resource; the app signs in as it does to SQL and Blob.
- **Measuring search quality**: a small fixed list of questions and expected products, run against the real model.
  This is how you find out whether a change to the model, the text or the threshold made the search better or worse.

## Today's state (2026-12-21)
- `CatalogService.GetProductsAsync`: active products, optional category, `Name.Contains(search)`, ordered by name,
  paged. `PagedRequest.Search` is trimmed, blank = no filter, no length limit.
- The admin's product list (`ProductService`) and the MCP tool `ListProducts` also search by name.
- `BackgroundWorkService` runs `ISweepTask`s every 5 minutes, **only while the database is awake anyway**
  (`DatabaseActivity`); the outbox is for e-mails (`OutboxMessage` requires a customer).
- Tests run on `mcr.microsoft.com/mssql/server:2022-latest` (Testcontainers). Local development: `Server=.`.
- No outgoing call to an AI service anywhere. Application references no `Microsoft.Extensions.AI`.

## Decisions
| # | Question | Decision | Why |
|---|---|---|---|
| S1 | Where the vector lives | A **separate table** `ProductSearchEmbeddings` (1:1 with `Products`, key = `ProductId`, cascade delete): `Vector VECTOR(1536)`, `SourceText` (the text that was embedded), `EmbeddedAtUtc`. Entity `ProductSearchEmbedding` in Domain. | A 6 KB column on `Product` would be read on every product load and every checkout. Changing the vector must not touch the product's row version, otherwise the admin would get a concurrency conflict caused by the background job. |
| S2 | What is embedded | `"{name}. Category: {category}. {description}"`, built in **one place** (`ProductSearchText`, Domain). | Name, category and description carry the meaning; price and stock do not. One place, because the background task and its SQL comparison must agree. |
| S3 | When it is computed | An `ISweepTask` (`ProductEmbeddingTask`): every 5 minutes **while the database is awake**, it finds active products **without a vector or whose `SourceText` differs** from today's text, up to 50, embeds them in **one** API call and saves. No flag on `Product`, no outbox message. | The comparison catches every kind of change, including a renamed **category**, without remembering to set a flag in each use case. The admin's save keeps the database awake, so the sweep runs within 5 minutes. The first run fills in the vectors for all existing products: no data migration. |
| S4 | The port | `ITextEmbedder` in Application (`EmbedAsync(IReadOnlyList<string>)` → vectors as `float[]`). Infrastructure implements it with **`Microsoft.Extensions.AI`** (`IEmbeddingGenerator`) and the Azure OpenAI client. Application keeps no AI package. | The same pattern as `IEmailSender`: Application states what it needs; the library is a detail. Phase 42 can use a different provider for chat without touching Application. |
| S5 | The search query | A specific repository method `IProductRepository.SearchCatalogAsync(text, queryVector?, categoryId, paging)`. **One** SQL query: active products where the name contains the text **or** the cosine distance ≤ `MaxDistance`; order: name matches first, then by distance, then by name. Paging as today. | `EF.Functions.VectorDistance` is EF Core, so it belongs in Infrastructure ([ADR 0003](../adr/0003-repositories-and-unit-of-work.md)). One query keeps paging correct. A vector search always finds a "nearest" product, so without a threshold every search would return the whole shop. |
| S6 | When the AI part is skipped | No search text; semantic search not configured; the embedding call fails or takes longer than **2 s**. Then `queryVector = null` → name only, as today. A warning in the log and a metric (`shop.search.semantic` with `outcome` = used / skipped / failed). **The search text is never logged.** | A customer must never see an error because of an extra feature. The text may contain anything the customer typed. |
| S7 | Length | The text sent to the model is cut at **200** characters. | A search box needs no more; it limits cost and abuse. |
| S8 | Where it is used | The **shop's** search only (`CatalogService`). The admin list and MCP `ListProducts` keep exact name search. | An admin looks for a known product by name; a customer describes what they want. Phase 42 decides what the assistant uses. |
| S9 | Threshold | `SemanticSearch:MaxDistance`, starting value found with the quality check (S11) during the build, written into this plan. | It depends on the model and on our texts; guessing it would be wrong. |
| S10 | Azure resource | **Azure OpenAI** (`Microsoft.CognitiveServices/accounts`, kind `OpenAI`, SKU S0) with one deployment `text-embedding-3-small`, **Global Standard**, capacity **10** (10,000 tokens per minute). `disableLocalAuth: true` (no keys at all); role *Cognitive Services OpenAI User* for the app's identity and for the developer group. A parameter `openAiLocation` (default = `location`) in case the region does not offer the model. | Same approach as SQL and Blob ([ADR 0011](../adr/0011-azure-free-tier-managed-identity.md)). The small capacity is also a **cost ceiling**: more calls are refused (429) and the search falls back to names. |
| S11 | Quality check | `tests/eShopMonolith.SearchQualityTests`: about 15 questions with expected products (English and Macedonian, synonyms, a misspelling, one question that must find **nothing**). Runs **only when** `SemanticSearch:Endpoint` is set (locally, by hand); skipped in the pipeline. Prints the distance of every hit. | Ordinary tests use a fake model and prove the plumbing, not the quality. Real calls cost (a little) and need Azure, so they do not belong in every build. |
| S12 | Tests without Azure | `FakeTextEmbedder` in TestSupport: a small word → "concept" table (warm, winter, jacket, coat → one direction; kitchen, pan, knife → another), so integration tests are deterministic and prove "warm" finds "jacket" through real SQL. | The SQL, the threshold and the ranking are tested on a real database, without network or cost. |
| S13 | SQL Server in tests | Testcontainers image → `mcr.microsoft.com/mssql/server:2025-latest`. | `VECTOR` exists from SQL Server 2025 on. Azure SQL already has it. |
| S14 | ADR | **0017**: search by meaning in the existing database (vectors in Azure SQL, background embedding, fallback to names). | A new kind of dependency (an AI service) and how the shop behaves without it. |

## What the owner must decide
1. **Local SQL Server.** The migration adds a `VECTOR` column, which needs **SQL Server 2025**. If your local
   instance (`Server=.`) is older, you install SQL Server 2025 Developer (free) before this phase, or the app will not
   start locally after the migration. Check: `SELECT @@VERSION`. I will not touch your local database.
2. **Locally, with or without the model.** Proposal: **without** by default (search by name, as today, nothing to
   set up). To try the real thing: set `SemanticSearch:Endpoint` in User Secrets and sign in with `az login`; the
   developer group gets the role in Bicep.
3. **The new Azure resource** (S10) and its cost, below.

## Cost
Prices from Microsoft's pricing page (Global Standard, checked 2026-12-21): `text-embedding-3-small` **≈ $0.022 per
1 million tokens**. The account itself has **no monthly fee**; only tokens are billed.

| What | Tokens | Cost |
|---|---|---|
| Embedding all products once (100 products × ~200 tokens) | 20,000 | ≈ $0.0005 |
| One search | ~10 | ≈ $0.0000002 |
| 10,000 searches a month | 100,000 | ≈ $0.002 |

In practice **under 1 cent a month**. The worst case is capped by the deployment's capacity (S10): 10,000 tokens per
minute is at most ~$0.30 a day, even under abuse. The `VECTOR` column costs nothing extra; the free SQL offer
(32 GB) is far from full. The sweep runs only while the database is awake, so it does not stop it from pausing.

## Build
1. **Domain**: `ProductSearchEmbedding` (create, `Replace(vector, sourceText, utcNow)`, the vector length checked),
   `ProductSearchText.For(name, category, description)`; tests.
2. **Application**: `ITextEmbedder`; `IProductRepository.SearchCatalogAsync` (+ fake); `CatalogService` builds the
   query vector (timeout, fallback, metric) and calls the repository when there is a search text; the indexing use
   case `IProductSearchIndexer.IndexStaleAsync` (find stale, embed in one call, save); unit tests with fakes: fallback
   on failure and timeout, no call without text, text cut at 200, stale detection, one call per batch.
3. **Infrastructure**: EF mapping (`vector(1536)`), the repository query, `AzureOpenAiTextEmbedder`
   (`Microsoft.Extensions.AI` + Azure OpenAI client, `DefaultAzureCredential`), `SemanticSearchOptions`
   (`Endpoint`, `Deployment`, `MaxDistance`, validated at start-up; no endpoint = off, `NullTextEmbedder`),
   `ProductEmbeddingTask` (`ISweepTask`), the migration `AddProductSearchEmbeddings`.
4. **Web**: nothing changes on the page; the search box already sends `search`. The placeholder text says
   "Search by name or describe what you need".
5. **Tests**: integration (SQL Server 2025, fake embedder): meaning finds a product, name match ranks first, the
   threshold keeps unrelated products out, an inactive product is never found, category filter and paging still work,
   the sweep fills in missing vectors and re-embeds after a rename of the product and of its **category**, an embedder
   that throws leaves name search working. Browser test: the shop search returns a product by meaning. The quality
   check (S11), run once by hand against Azure, its result written into Status.
6. **Bicep**: the Azure OpenAI account, the deployment, two role assignments, app settings `SemanticSearch__Endpoint`
   and `SemanticSearch__Deployment`.
7. **Docs**: `architecture.md` (search), `configuration.md`, `testing.md` (SQL Server 2025, the quality check),
   `azure-setup.md`, ADR 0017 + index, `study-guide.md` (one tour), `OVERVIEW.md`, README (SQL Server 2025 locally),
   this Status.

## Azure
New: the Azure OpenAI account and its deployment (cost above), created by the pipeline from Bicep. If the region
refuses the model, `openAiLocation` in `main.dev.bicepparam` is changed to one that offers it (as `sqlLocation` was).
The database gets the new table through the migration as usual (expand only: a new table, nothing removed).

## Not in this phase
- The shopping assistant (Phase 42).
- A vector **index** (DiskANN, `VECTOR_SEARCH`): still a preview feature in SQL, and EF Core 10 cannot call it. For a
  few hundred products exact search is fast; worth it from tens of thousands.
- Search by meaning in the admin list and in MCP `ListProducts`.
- Embedding reviews or images.
- "Did you mean …?" and suggestions while typing.

## Status
- [x] Plan approved (2026-12-21). The owner's answers:
  1. The local instance is SQL Server 2025 Developer (17.0); the database stays on **compatibility level 160** unless
     the build proves a higher one necessary, and then only after asking the owner.
  2. Locally without the model: no endpoint = search by name only.
  3. The Azure OpenAI resource is accepted, but **nothing is created or deployed in Azure** before the owner has seen
     exactly what will be created and approved it.
- [x] Built and tested on branch `feature/semantic-search` (2026-12-21):
  - **Application**: ports `ITextEmbedder`, `IProductSearchIndex`, `IProductSearchIndexer`;
    `IProductRepository.SearchCatalogAsync`; `ProductSearchText` (one expression for C# and SQL); `CatalogService`
    (2 s timeout, 200 characters, fallback, metric `shop.search.semantic`, `SearchesByMeaning`); `ProductSearchIndexer`
    (batches of 50, one call each).
  - **Infrastructure**: `Search/` – `ProductSearchEmbedding` + mapping (`vector(1536)`), `ProductSearchIndex` (stale =
    binary text comparison in SQL), `AzureOpenAiTextEmbedder` over `IEmbeddingGenerator`, `AzureOpenAiClients` (OpenAI
    client 2.15 against the v1 endpoint with an Entra token), `DisabledTextEmbedder`, `ProductSearchIndexingTask`;
    `SemanticSearchOptions`; migration `AddProductSearchEmbeddings` (one new table, nothing else).
  - **Web**: the placeholder invites a description only when the model is on.
  - **Tests**: Application +17 (fallback on failure and timeout, the customer's own cancellation, no call without text,
    200 characters, disabled = no database look, one call per batch, too few vectors, a concurrent save);
    `SemanticSearchTests` 11 on SQL Server 2025 with `FakeTextEmbedder` (meaning, Macedonian, names first, hidden,
    paging, product and **category** rename, row version untouched, cascade delete, fallback + log without the text,
    the shop page); one browser test; `SearchQualityTests` (16 questions + 2 without an answer), skipped without an
    endpoint. All suites green, integration and browser tests twice.
  - **Red check**: without `|| distance <= maxDistance` seven of the eleven integration tests fail (now the exercise of
    the study guide's tour 12).
  - **Different from the plan**: (S1/S2) the vector's entity is in `Infrastructure/Search`, not Domain – `SqlVector` is
    a SqlClient type and the vector is technical data like the audit trail – and the text rule is in Application, as
    an expression SQL can run; (S10) the developer's role goes to the developer's user (`developerUserObjectId`), like
    the other developer roles, not to a group; the constructor of the OpenAI client that takes a token policy is marked
    "evaluation" (`OPENAI001`), suppressed at that one line with the reason.
  - **Compatibility level** stays 160: the `vector` type works at every level (Microsoft's documentation); nothing
    needed changing.
  - **Threshold (S9)**: 0.65 was the starting value.
- [x] Migration shown to the owner before it is applied locally (the app applies it by itself when it starts in
  Development)
- [x] Azure resource shown to the owner and approved; the owner added the sixth role to the pipeline's ABAC condition
  before the merge (`docs/azure-setup.md`, step 4); merged in PR #8 and deployed
- [x] Threshold measured against the real model (branch `test/search-quality-dev-catalog`): `SearchQualityTests` now
  uses the dev shop's 20 products. Right answers at 0.42–0.67, unrelated questions at 0.82+, so **0.70**; one
  Macedonian word against English descriptions does not work (0.84–0.87). Details in `docs/testing.md`, "Search
  quality check". The test signs in with `AzureCliCredential`: `DefaultAzureCredential` on a developer machine stopped
  at the managed identity probe before it reached `az login`
