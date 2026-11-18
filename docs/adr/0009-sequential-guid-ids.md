# 0009 – `SequentialGuid` ids in SQL Server order

**Status:** Accepted, Phase 12.

## Context
Entities get their `Id` in code (`Entity.Create`), so the id is known before saving and a child can point to a new
parent. A random GUID as the clustered key fragments the index and gives no stable creation order. A version 7 GUID
looks like the answer, but SQL Server's `uniqueidentifier` compares the **last** bytes (10–15) first, where a v7 GUID
is random.

## Decision
- `SequentialGuid.New()` puts the time into the bytes SQL Server compares first, so new rows go to the end of the
  clustered index and **"order by `Id`" is creation order**.
- `SequentialGuid.CreationOrder` compares the same way in memory, so the fakes of Application tests sort like SQL.
- Every entity's `Id` is mapped `ValueGeneratedNever` in `AppDbContext.OnModelCreating`. With EF's default
  ("generated on add"), a new child found through a navigation was taken for an existing row and its INSERT became an
  UPDATE that failed as a concurrency conflict.

## Consequences
- Default order of every list and page is by `Id`, stable for paging, no extra `CreatedAtUtc` index.
- The claim is proven against SQL Server's real ordering with `SqlGuid` in `SequentialGuidTests`.
- Ids reveal the approximate creation time – acceptable for this shop.

## Alternatives
- **`Guid.NewGuid()`** – fragmentation, no order.
- **`Guid.CreateVersion7()`** – ordered for .NET, random for SQL Server.
- **Database-generated `int` identity** – the id is unknown before saving.

## Links
[`architecture.md`](../architecture.md) §4, [`12-review-fixes.md`](../prompts/12-review-fixes.md).
