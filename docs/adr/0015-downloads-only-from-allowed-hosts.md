# 0015 – The server downloads pictures only from allowed hosts, checking every redirect

**Status:** Accepted, Phase 33.

## Context
Claude, connected to the admin MCP server, should give products pictures on its own: it builds a keyword URL
(`https://loremflickr.com/800/600/candle`) and the **server** downloads it. Until now the app never called a URL that
someone else chose. Doing so opens the classic **SSRF** door (server-side request forgery): "download this" can point
at the cloud's metadata endpoint (`169.254.169.254`), an internal service, a port scan, or an endless file. The URL
comes from a language model that reads texts written by strangers (reviews, names), so it must be treated as
untrusted input even though only an admin can connect.

## Decision
- **https on the default port only**, and only hosts from **`ProductImages:AllowedHosts`** – exact names, no
  wildcards, no "ends with" (`loremflickr.com.evil.example`). Default: `loremflickr.com`, `live.staticflickr.com`,
  `picsum.photos`, `fastly.picsum.photos`. Checked at start-up.
- **Redirects by hand**: the handler has `AllowAutoRedirect = false`; the downloader follows at most 5 and checks
  **every hop** like the first URL. loremflickr and picsum redirect to other hosts – and so could anyone else.
- **One timeout** (15 s) for the whole download; the **2 MB** limit (the domain's, same as an upload) counted while
  reading, so a missing or lying `Content-Length` does not get past it.
- **The bytes decide** whether it is a picture (JPEG, PNG, WebP), not the `Content-Type` header – the same check as an
  admin upload, because after the download it *is* an upload (`IProductImageService`).
- **Our own copy**: the picture is stored in Blob Storage and served by the shop; nothing is hotlinked.
- The tool is annotated `OpenWorld = true`, needs `mcp:write` and the product's concurrency token.

## Consequences
- Claude can furnish the catalog by itself; the admin can still replace any picture by hand.
- A new image site is a configuration change (a Bicep app setting), not code – and a decision to take on purpose.
- The allowlist is about **names**: an allowed host whose DNS pointed inside our network would still be reached. For
  four public photo hosts that is an accepted risk; App Service has no private network here.
- Tests never reach the internet: `FakeImageHost` answers every URL (`ProductImageDownloaderTests`, `McpTests`).

## Alternatives
- **Hotlink the URL** – no download at all, but the shop would depend on another site, show whatever it serves later,
  and leak visitors' addresses to it.
- **Any https URL** – simplest, and exactly the SSRF door.
- **Let the handler follow redirects** – the second hop would never be checked.
- **Claude uploads the bytes itself** – MCP tool arguments are text; base64 images through the model are slow,
  expensive and limited by its context.

## Links
[`33-mcp-product-images.md`](../prompts/33-mcp-product-images.md), [`mcp-server.md`](../mcp-server.md) (Security,
"Downloads"), [ADR 0012](0012-mcp-server-in-the-web-app.md), OWASP *Server-Side Request Forgery Prevention Cheat Sheet*.
