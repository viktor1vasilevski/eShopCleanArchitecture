# 0002 – Clean Architecture, enforced by architecture tests

**Status:** Accepted, Phase 1; tests since Phase 9.

## Context
With one context and navigations everywhere ([0001](0001-plain-monolith-one-dbcontext.md)), nothing in the compiler
stops a controller from using `AppDbContext` or a service from using EF Core. Rules that live only in a document drift.

## Decision
- Four projects, dependencies pointing inwards: `Web → Infrastructure → Application → Domain`.
  - **Domain**: no dependencies.
  - **Application**: Domain and FluentValidation only – no EF Core, Dapper, SqlClient, ASP.NET Core, `IConfiguration`,
    Azure SDK or OpenTelemetry (`System.Diagnostics` only).
  - **Infrastructure**: EF Core, Identity, OpenIddict stores, Azure SDKs, background work.
  - **Web**: references Infrastructure only for the composition root (DI, startup, the database health check).
- The rules are **executable**: `tests/eShopMonolith.ArchitectureTests` (NetArchTest + reflection) fails the build:
  `LayerDependencyTests`, `DomainConventionTests`, `ImplementationVisibilityTests`, `WebConventionTests`,
  `McpConventionTests`, `RazorContentSecurityPolicyTests`.
- An exception goes into a test's allow-list **with a reason** (today: `AppDbContext` is public), never by weakening
  the rule. Each test also proves it found something to check.

## Consequences
- Application is testable with in-memory fakes (238 fast tests).
- Controllers and MCP tools stay thin: they cannot reach repositories or `IUnitOfWork`.
- Implementations of Application interfaces are `internal`; only DI sees them.
- A new framework dependency in the wrong layer fails the pipeline, not a review.

## Alternatives
- **Vertical slices** – fewer layers, but not comparable with eShopAzure, which uses the same layers.
- **Rules only in a document** – drift; the reason for this ADR.

## Links
[`architecture.md`](../architecture.md) §1 and §8, [`09-errors-architecture-observability.md`](../prompts/09-errors-architecture-observability.md).
