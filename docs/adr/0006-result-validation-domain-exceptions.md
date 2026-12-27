# 0006 – `Result` for expected failures, FluentValidation for input, `DomainException` for broken rules

**Status:** Accepted, Phase 1; global exception handling since Phase 9; validation inside the use case since Phase 39.

## Context
A use case can fail in expected ways (not found, duplicate name, stock changed, a stale form). Exceptions for these
make control flow invisible and expensive; returning `null` or `bool` loses the reason.

## Decision
- Services return **`Result` / `Result<T>`** with an `Error(Code, Message)`. Errors are static members of `*Errors`
  classes (`CommonErrors`, `OrderErrors`, `AccountErrors`, …).
- **Input is checked twice, on purpose**: a FluentValidation validator (`Validations/<Area>`, shape and friendly
  messages, one per field) and the domain (the real rules). **The use case runs the validator itself**, as its first
  step (`validator.CheckAsync`); a failure is a `ValidationError` – an `Error` with code `Validation.Failed` and one
  `FieldError` per problem. An entrance (controller, MCP tool) never validates: it only shows what comes back.
- A broken domain rule throws **`DomainException(code, message)`** with a code from `DomainErrorCodes`;
  `DomainResult.Try` turns it into a failed `Result` at the application boundary.
- Anything unexpected reaches one `GlobalExceptionHandler`: an escaped `DomainException` → 400 (*Warning*), the free
  database used up → 503 (*Warning*, with the reason and the date), anything else → 500 (*Error*), logged once, the page shows only the
  trace id.

## Consequences
- Controllers map a `Result` to a view or redirect; MCP tools map it to a tool error the model can act on.
- Tests assert on error codes, not message text.
- A failed `Result` marks its span as an error (`shop.error.code`) – a business failure is not an exception.
- A new entrance cannot forget validation: it never had to call it. Two architecture tests keep it so (Web does not
  use FluentValidation; every implementation that receives a validated request takes its `IValidator<T>`), and the
  compiler adds the last piece: an injected validator that is never read is CS9113, an error here.
- A controller first checks `ModelState`: input that could not be read (model binding, data annotations) is shown
  without calling the use case, whose request would hold placeholders. Without JavaScript the use case's own errors
  then appear one post later.
- `Error` is not sealed: `ValidationError` derives from it, so it travels through every `Result` unchanged.

## Alternatives
- **Exceptions for everything** – hidden control flow, noisy logs.
- **Validation only in the domain** – no friendly, field-level messages.
- **Validation at the entrances** (Phases 1–38) – each controller and MCP tool called the validator; one forgotten call
  sent unchecked input to the use case, and 14 places repeated the same step.

## Links
[`architecture.md`](../architecture.md) §4–5 and §7 (unhandled exceptions); [`39-validation-in-use-cases.md`](../prompts/39-validation-in-use-cases.md).
