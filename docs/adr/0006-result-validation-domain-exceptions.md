# 0006 – `Result` for expected failures, FluentValidation for input, `DomainException` for broken rules

**Status:** Accepted, Phase 1; global exception handling since Phase 9.

## Context
A use case can fail in expected ways (not found, duplicate name, stock changed, a stale form). Exceptions for these
make control flow invisible and expensive; returning `null` or `bool` loses the reason.

## Decision
- Services return **`Result` / `Result<T>`** with an `Error(Code, Message)`. Errors are static members of `*Errors`
  classes (`CommonErrors`, `OrderErrors`, `AccountErrors`, …).
- **Input is checked twice, on purpose**: FluentValidation validators (`Validations/<Area>`, shape and friendly
  messages) at the entrance – controller or MCP tool – and the domain (the real rules) inside.
- A broken domain rule throws **`DomainException(code, message)`** with a code from `DomainErrorCodes`;
  `DomainResult.Try` turns it into a failed `Result` at the application boundary.
- Anything unexpected reaches one `GlobalExceptionHandler`: an escaped `DomainException` → 400 (*Warning*), anything
  else → 500 (*Error*), logged once, the page shows only the trace id.

## Consequences
- Controllers map a `Result` to a view or redirect; MCP tools map it to a tool error the model can act on.
- Tests assert on error codes, not message text.
- A failed `Result` marks its span as an error (`shop.error.code`) – a business failure is not an exception.
- Validation exists only at the entrances; a new entrance must call the validator (open follow-up, plan 26).

## Alternatives
- **Exceptions for everything** – hidden control flow, noisy logs.
- **Validation only in the domain** – no friendly, field-level messages.

## Links
[`architecture.md`](../architecture.md) §4–5 and §7 (unhandled exceptions).
