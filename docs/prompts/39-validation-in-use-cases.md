# Phase 39 – Validation inside the use cases

## Goal
Every entrance validates a request with FluentValidation before it calls a use case. There are 14 entrances:
10 controllers and 4 MCP tool classes, with 27 calls in total. The service itself trusts its input. A new entrance
that forgets the call (a REST API, a new tool) sends unchecked input to the use case. The domain still stops broken
data, but a rule that lives only in a validator is lost. Two examples:
- `RegisterRequest.ConfirmPassword` is checked only by its validator.
- `AccountService.RegisterAsync` calls `request.Email.Trim()`, so a `null` e-mail becomes a 500.

[ADR 0006](../adr/0006-result-validation-domain-exceptions.md) lists this as an open follow-up.

After this phase:
- **The use case validates its own request**, first, before any database call.
- A failure is a `ValidationError`: the same `Result` the entrances already map, with one message per field.
- Controllers and MCP tools no longer know that validators exist. A new entrance cannot forget a check it never
  had to make.

The user sees the same messages next to the same fields, and Claude gets the same tool error text.

## Learning focus
- **Where validation belongs in Clean Architecture.** It is part of the use case's contract, not of the
  delivery mechanism. The entrance translates (form ↔ request, `Result` ↔ page). It does not decide what is valid.
- **Make the rule impossible to forget.** Discipline is replaced by three guards:
  - the type system: `ValidationError` travels inside the existing `Result`;
  - an architecture test: Web has no FluentValidation, and every implementation asks for its validator;
  - the compiler: an injected validator that is never used is warning CS9113, and warnings are errors.
- **Binding errors versus validation errors.** "I could not read your input" (MVC model binding, data annotations)
  is the web layer's business. "Your input breaks a rule" is the use case's business.

## Decisions
| # | Decision | Why |
|---|---|---|
| D1 | The class that implements the interface an entrance calls validates the request as its first step. In Application: `ProductService`, `CategoryService`, `DiscountAdminService`, `ReviewService`, `ReviewModerationService`, `CheckoutService`, `CustomerService`, `AccountService`. In Infrastructure: `CredentialService` and `TwoFactorService` (login, two-factor sign-in, change password, enable 2FA). | The entrances call those interfaces. Validating anywhere behind them would leave the same gap. The two Infrastructure services are use cases too; Identity only happens to live there (Phase 21). |
| D2 | New `ValidationError : Error` with code `Validation.Failed` and `IReadOnlyList<FieldError> Fields`, where `FieldError(Field, Message)`. `Error` stops being `sealed`. A helper `validator.CheckAsync(request, ct)` returns `ValidationError?`. | It flows through `Result` / `Result<T>` and every `Result.Failure(x.Error)` unchanged. Record equality keeps `result.Error == CatalogErrors.X` working: a `ValidationError` never equals a plain `Error`. |
| D3 | **One** validation, in the use case. The entrance keeps no copy. | One place for the rules. Running the validator twice gives the same answer for the price of drift. |
| D4 | Controllers: if `ModelState` already has errors (the input could not be read, or a data annotation failed), show the form and **do not** call the use case. Otherwise call it, and `AddResultError` spreads a `ValidationError` over the fields. Field renames move into that mapping: the discount form's `TargetId` / `…Utc` names, and the hidden link fields of confirm-e-mail and reset-password that go to the top. | After a binding error the request holds placeholders (`model.Stock ?? 0`), and a placeholder can pass the rules. Cost: a user without JavaScript who trips a data annotation sees the use case's own errors on the next post, not in the same round. With the browser's checks on, this cannot happen. |
| D5 | MCP: `ToolResults.Failed` recognises a `ValidationError` and writes today's text: "Validation failed. Nothing was changed." plus one `- Field: message` line each, with code `Validation.Failed`. `ToolResults.Invalid` becomes private, called only by `Failed`. | Claude sees exactly what it sees now. The tool descriptions need no change. |
| D6 | `IAccountService.RequestPasswordResetAsync` returns `Task<Result>` instead of `Task`. | It can now fail validation. A failed format check tells nothing about whether the address is registered, so enumeration stays impossible. |
| D7 | Guards: (a) architecture test "Web does not depend on FluentValidation"; (b) architecture test "every class implementing an `Application.Interfaces` method whose parameter type has a validator takes `IValidator<T>` in its constructor"; (c) one unit test per use case: invalid request → `ValidationError`, nothing saved. | (a) stops an entrance from validating on its own. (b) stops a service from forgetting. CS9113 then makes sure the injected validator is read. (c) shows it is read in the right method and before any change. |

## Build
- **Application**
  - `Responses/Shared`: `ValidationError`, `FieldError`; `Error` unsealed.
  - `Validations/ValidatorExtensions.CheckAsync`.
  - The eight services take their validators and call `CheckAsync` first.
  - `RequestPasswordResetAsync` returns `Result`.
- **Infrastructure**: `CredentialService`, `TwoFactorService` take their validators and call `CheckAsync` first.
- **Web**
  - Remove every `IValidator<>`, `AddValidationErrors(ValidationResult)` and the public `ToolResults.Invalid`.
  - `ModelStateExtensions.AddResultError` handles `ValidationError`, with an optional field-name mapping.
  - The `DiscountsController` and `AccountController` renames move into that mapping.
  - The admin review rejection shows the error's message (all field messages; only one field can fail there in
    practice).
- **Tests**
  - Application.Tests: services built with their real validators, plus one invalid-request test per use case.
    The validator tests stay: they test the rules, and the services now test the wiring.
  - ArchitectureTests: D7 (a) and (b), each with a test that shows the rule can fail.
  - Integration tests: the existing form and MCP tests must pass unchanged. That proves the same messages reach the
    same fields and the same tool text. Add one test that a form with a binding error does not change data.
- **Docs**
  - ADR 0006: Decision, Consequences, and Status ("validation in the use case since Phase 39"; the open follow-up
    is closed).
  - `architecture.md` §5, `mcp-server.md` (diagram, §6 "add a new tool"), `study-guide.md` tour 1.
  - `CLAUDE.md` "Where new code goes" (the service calls its validator).
  - `OVERVIEW.md` roadmap.

## Not in this phase
- Value objects as complex properties (point 2 of the same review). That is a separate phase.
- Client-side validation generated from the FluentValidation rules. The data annotations on the view models stay as
  they are.
- A validating decorator or pipeline (MediatR-style). [ADR 0005](../adr/0005-plain-application-services.md) keeps
  plain services; one line per use case is clearer than a hidden layer.

## Status
- [x] Plan approved (2026-12-21)
- [x] Built and tested: build 0 warnings; Architecture 32, Domain 113, Application 334 (16 new), Integration 270 (4 new),
  browser 5 – integration and browser tests twice, all green.
- [x] Docs updated: ADR 0006, `architecture.md` §5, `mcp-server.md`, `study-guide.md` (tours 1, 3, 8; a new
  "Try it too" with CS9113), `README.md`, `CLAUDE.md`, `OVERVIEW.md`
- [ ] Checked by the owner
