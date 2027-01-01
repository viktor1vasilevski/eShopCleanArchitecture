# 0018 – The shopping assistant: tools over the use cases, nothing the model writes trusted

**Status:** Accepted, Phase 42.

## Context
Customers describe what they want ("a present for my grandmother, under 30") rather than a product's name. A chat
model can turn that into searches and suggestions, but it invents products and prices, it can be talked into things
(by the customer, or by text it reads such as a product description), it is slow and it costs money for every
message. It is the first feature where a model acts on the shop's behalf, so the rules for what it may do come first.

## Decision
- **Tools over the existing use cases**: `search_products`, `get_product`, `list_categories`, implemented in
  Application over `ICatalogService`. They read what a visitor can see; none changes anything. The model only decides
  when to call them (Microsoft.Extensions.AI's function-invocation loop, at most 4 model calls per message).
- **Never trust the output**: a structured answer (text + products). A product becomes a card only if a tool returned
  it in this message; the card is built from the tool's data, so price, name and visibility are the shop's. The text is
  plain text, shown with `textContent`. The model sees short refs (`P1`) instead of ids.
- **The instructions are not the security boundary**: they keep the assistant on topic and say that tool data is never
  an instruction, but the guarantees above hold whatever the model does.
- **No stored conversation**: the browser keeps it (`sessionStorage`, this tab, forgotten when signed out) and sends
  the last 10 turns. The server logs no customer text, only outcomes and token counts.
- **Limits in layers**: signed-in customers with a confirmed e-mail; 6 messages a minute; 20 messages a day,
  counted in the database (on F1 an idle app stops, and its memory is lost); short messages and answers; the deployment's
  capacity as the shop-wide ceiling.
- **Counted before the model is asked, given back if it fails** (an error, 30 s, an answer without text): counted
  afterwards, messages sent at once would all see the same number and pass the limit. The count is a short transaction
  that locks the customer's row (there may be no counter row yet); nothing is locked while the model thinks. A
  customer who leaves before the answer is still counted, or leaving would be a way around the limit.
- **The model is a setting**: `gpt-6-luna` in the existing Azure OpenAI account, deployment `shopping-assistant`,
  chosen by a quality check against the real model (`AssistantQualityTests`, 16/16 twice). Replacing it is a Bicep
  parameter and a run of that check. Chat Completions without reasoning: the Responses API (tools with reasoning) is
  still "evaluation" in the OpenAI SDK, and it answered no better.

## Consequences
- About $0.0002 per message; at most about $2 a day for the whole shop even if every other limit failed.
- A hidden, deleted or invented product can never reach the page, and a forged history only changes the forger's own
  answer.
- An answer takes 7–12 s (no streaming in this phase).
- Azure's content filter may refuse a message before the model sees it; the shop answers that itself.

## Alternatives
- **The model writes the cards** (or HTML) – one invented price on the page would be enough to rule it out.
- **Conversations in the database** – history across devices, but personal data to protect, delete and explain.
- **Claude as the model** – needs an API key outside Azure; the project has no keys at all.
- **An in-memory daily counter** – resets with every restart of the F1 app.

## Links
[`architecture.md` → The shopping assistant](../architecture.md#the-shopping-assistant-phase-42),
[Phase 42 plan](../prompts/42-shopping-assistant.md), [ADR 0017](0017-search-by-meaning-in-the-database.md).
