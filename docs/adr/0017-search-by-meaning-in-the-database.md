# 0017 – Search by meaning: vectors in the shop's own database, made in the background

**Status:** Accepted, Phase 41.

## Context
The shop's search matched names only: "something warm for winter" found nothing, although the shop sells wool
jackets. An embedding model turns a text into a vector, and texts with a similar meaning get vectors that are close
(small cosine distance). That needs three things: somewhere to keep one vector per product, a moment to compute it,
and a rule for what the shop does when the model is not there. It is the first time the shop depends on an AI service,
so that last rule matters most.

## Decision
- **Vectors in Azure SQL**, in a `vector(1536)` column of their own table `ProductSearchEmbeddings` (one row per
  product, cascade delete). EF Core 10 maps it (`SqlVector<float>`) and translates `EF.Functions.VectorDistance` to
  `VECTOR_DISTANCE('cosine', …)`. Exact search: a few hundred products need no index.
- **Not in Domain**: the vector is technical data of the search (like the audit trail), and `SqlVector` is a SqlClient
  type. The *text* it is made from is a rule, kept in one Application expression (`ProductSearchText`) that both C#
  and SQL use.
- **Computed in the background** (`ProductSearchIndexingTask`, every sweep, only while the database is awake anyway):
  active products whose stored text differs from today's text (binary comparison) are embedded in batches of 50.
  No flag on `Product`: a renamed category makes its products stale without any use case knowing.
- **Hybrid query**: a name match **or** a distance up to `SemanticSearch:MaxDistance`; name matches first, then by
  distance. One SQL query, so paging stays right.
- **Fallback, never an error**: no endpoint configured, a failing model or one slower than 2 s → search by name only,
  a warning without the search text, and the metric `shop.search.semantic` (`used`/`skipped`/`failed`).
- **A visitor who searches too often is refused** (429, 30 a minute; added in Phase 45), not given the fallback: that is
  for a model that is down. The capacity below is shared, so without a limit one script could take the search by meaning
  away from everybody.
- **Azure OpenAI** `text-embedding-3-small`, Global Standard, capacity 10K tokens/min (also the cost ceiling), keys off,
  managed identity. Code against `IEmbeddingGenerator` (Microsoft.Extensions.AI) behind the port `ITextEmbedder`.

## Consequences
- A new or changed product is found by name at once and by meaning within one sweep (5 minutes).
- Tests run on SQL Server 2025 (the first with `vector`); locally too. Compatibility level does not matter.
- Search quality is measured, not assumed: `SearchQualityTests` (in `tests/eShopMonolith.AiQualityTests`) against the
  real model, by hand.
- The model sees product texts and customers' search texts (not logged by us); no personal data is sent on purpose.

## Alternatives
- **Azure AI Search** – hybrid search and ranking built in, but the Basic tier costs about $75 a month (the free one
  is for trying out), and the catalog would live in a second place to keep in step.
- **Vectors in memory** – no SQL Server 2025, but every instance would load every vector, and paging with the name
  filter would be done by hand.
- **Embedding in the admin's request** – simpler, but a save would wait for (and fail with) an outside service.
- **A vector column on `Products`** – 6 KB read with every product, and the background write would change its row
  version.

## Links
[`41-semantic-search.md`](../prompts/41-semantic-search.md), [`architecture.md`](../architecture.md) (search by
meaning), [ADR 0008](0008-signal-driven-background-work.md), [ADR 0011](0011-azure-free-tier-managed-identity.md).
