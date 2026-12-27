# Architecture Decision Records

One file per decision that shapes the code: the context, what was decided, what follows from it, and what was rejected.
The phase plans in [`../prompts/`](../prompts/) keep the full discussion; an ADR is the short version you can find by
topic.

| # | Decision | Phase |
|---|---|---|
| [0001](0001-plain-monolith-one-dbcontext.md) | A plain monolith with one `AppDbContext` | before 1 |
| [0002](0002-clean-architecture-enforced-by-tests.md) | Clean Architecture, enforced by architecture tests | 1, 9 |
| [0003](0003-repositories-and-unit-of-work.md) | No EF Core in Application: `IRepository<T>`, specific repositories, `IUnitOfWork` | before 1 |
| [0004](0004-rich-entities-without-aggregates.md) | Rich entities without aggregates; value objects as owned types | 1–5 |
| [0005](0005-plain-application-services.md) | Plain application services, no CQRS or MediatR | before 1 |
| [0006](0006-result-validation-domain-exceptions.md) | `Result` for expected failures, FluentValidation for input, `DomainException` for broken rules | 1, 39 |
| [0007](0007-transactional-outbox-in-the-web-app.md) | Transactional outbox, sent by the web app itself | 7, 12, 13 |
| [0008](0008-signal-driven-background-work.md) | Background work driven by signals, so serverless SQL can sleep | 18, 23 |
| [0009](0009-sequential-guid-ids.md) | `SequentialGuid` ids in SQL Server order | 12 |
| [0010](0010-optimistic-concurrency-rowversion.md) | Optimistic concurrency with a round-tripped `rowversion` | 2, 4–6, 20 |
| [0011](0011-azure-free-tier-managed-identity.md) | Azure free tier, managed identity, everything through Bicep and the pipeline | 8, 18, 19 |
| [0012](0012-mcp-server-in-the-web-app.md) | A remote MCP server inside the web app, OAuth only, admin with 2FA | 11, 22, 25 |
| [0013](0013-short-row-locks-for-stock-changes.md) | A short row lock for every stock change (checkout, cancel, add stock) | 29, 46 |
| [0014](0014-browser-tests-at-the-top.md) | A few browser tests (Playwright) at the top of the test pyramid | 30 |
| [0015](0015-downloads-only-from-allowed-hosts.md) | The server downloads pictures only from allowed hosts, checking every redirect | 33 |
| [0016](0016-staged-image-uploads.md) | Staged image uploads: the file first, the product with one Save | 35 |
| [0017](0017-search-by-meaning-in-the-database.md) | Search by meaning: vectors in the shop's own database, made in the background | 41 |
| [0018](0018-shopping-assistant.md) | The shopping assistant: tools over the use cases, nothing the model writes trusted | 42 |
| [0019](0019-online-payment-behind-a-port.md) | Online payment behind a port: order first, the provider asked, never the browser | 47, 48 |
| [0020](0020-card-fields-of-the-provider.md) | Pay by card: the provider's fields on a page of their own, charged only when the server allows it | 51 |

## Writing a new ADR
- Next number, file `NNNN-short-title.md`, sections: *Status*, *Context*, *Decision*, *Consequences*, *Alternatives*,
  *Links*. 30–40 lines.
- Written in the same branch as the change it records. A decision that is replaced is not deleted: its status becomes
  *Superseded by NNNN*.
