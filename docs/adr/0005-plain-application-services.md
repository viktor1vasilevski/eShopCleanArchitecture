# 0005 – Plain application services, no CQRS or MediatR

**Status:** Accepted, 2026-11-09 (decision 2 in `OVERVIEW.md`).

## Context
The Application layer needs one place per use case. Common choices are a service per area, a handler per command and
query (often with MediatR), or vertical slices.

## Decision
- **One service per area** with an interface in `Application/Interfaces` and an `internal` implementation in
  `Application/Services`: `CheckoutService`, `ProductService`, `OrderAdminService`, `ReviewModerationService`,
  `AccountService`, … Each public method is one use case.
- Requests and responses are plain records in `Requests/<Area>` and `Responses/<Area>`.
- Cross-cutting behaviour (audit, timestamps, outbox signal) is in EF Core interceptors and the unit of work, not in a
  pipeline of behaviours.

## Consequences
- Directly comparable with eShopAzure: the only difference between the two projects is the monolith style.
- Navigation in the IDE is "go to implementation", not "find the handler for this message".
- A service can grow too large; `AccountService` was split in Phase 21 into the rules (Application) and two
  Identity-only services (Infrastructure).
- Controllers and MCP tools call the same service method – one use case, two user interfaces.

## Alternatives
- **CQRS with MediatR** – an extra package and indirection without separate read and write stores to justify it.
- **Vertical slices** – see [0002](0002-clean-architecture-enforced-by-tests.md).

## Links
[`architecture.md`](../architecture.md) §5, [`21-account-rules-to-application.md`](../prompts/21-account-rules-to-application.md).
