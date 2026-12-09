# Phase 33 – Product images through MCP

Read [`docs/mcp-server.md`](../mcp-server.md), [ADR 0012](../adr/0012-mcp-server-in-the-web-app.md) and
`ProductImageService` first.

## Goal
Claude (connected to the admin MCP server) can **set a product's image on its own**: it reads the products, builds a
keyword URL such as `https://loremflickr.com/800/600/stained,glass`, and calls a tool with it. The **server** downloads
the picture, stores it in our Blob container and sets it on the product – exactly as an admin upload does. Nothing is
hotlinked: the shop serves its own copy from `/images/products/{productId}/{imageId}`.

## Learning focus
**The first time the server fetches a URL someone else chose.** That is the classic SSRF door (server-side request
forgery): "download this" can point at the cloud's metadata endpoint, an internal address, or a huge file. The answer
here is a short list of rules that each close one door:
- only `https`, only hosts from an **allowlist**;
- redirects are followed **by hand** and **every hop** is checked against the same list (loremflickr and picsum send
  you to another host – and so could an attacker's page);
- a **timeout** and a **size limit counted while reading**, not taken from `Content-Length` (which can lie or be absent);
- the **bytes** decide whether it is an image, not the `Content-Type` header.

## Today's state (2026-12-09)
- `Product.Image` (owned value object `ProductImage`: `ImageId`, `BlobName`, `ContentType`, `SizeInBytes`) in the
  Products table; files in a private Blob container (`IProductImageStorage`); served by `ImagesController`.
- `IProductImageService.UploadAsync/RemoveAsync`: bytes checked by `ImageFormatDetector`, max 2 MB
  (`ProductImage.MaxSizeInBytes`), new file uploaded → product saved → old file deleted. Used by the admin form.
  No concurrency token.
- MCP: 17 tools, none for images. `ListProducts`/`GetProduct` return `imageId` only. No outgoing HTTP call anywhere.

## Decisions
| # | Question | Decision | Why |
|---|---|---|---|
| I1 | Size limit | **2 MB**, the domain's `ProductImage.MaxSizeInBytes`, for downloads too (owner, 2026-12-09). | One rule for admin and Claude; a loremflickr 800×600 is 50–150 KB. |
| I2 | Where the download lives | `IProductImageDownloader` in Application, `HttpProductImageDownloader` (typed `HttpClient`) in Infrastructure; the use case `IProductImageService.SetFromUrlAsync` downloads and then takes the **same path as an upload**. | HTTP is infrastructure; the rule "download, then store like an upload" is the use case. The tool stays thin. |
| I3 | Allowlist | `ProductImages:AllowedHosts`, default `loremflickr.com`, `live.staticflickr.com`, `picsum.photos`, `fastly.picsum.photos`; exact host match, `https` only, port 443. | Exact names: no "ends with" tricks (`loremflickr.com.evil.example`). |
| I4 | Redirects | `AllowAutoRedirect = false`; at most **5**, each `Location` resolved and checked like the first URL. | An automatic redirect would leave the list after the first hop. |
| I5 | Limits | Timeout 15 s for the whole download; `Content-Length` above 2 MB refused before reading; the body read in chunks and stopped at 2 MB + 1 byte. | A lying or missing `Content-Length` cannot get past the counter. |
| I6 | Concurrency | `UploadAsync`, `RemoveAsync` and `SetFromUrlAsync` take a **concurrency token**; the MCP tools require it (from `GetProduct`), the admin form sends none (unchanged). A stale token: `Common.ConcurrencyConflict`, nothing changed, the downloaded file not kept. | Same protection as `UpdateProduct`: Claude must not replace an image the admin just changed. |
| I7 | Tools | `SetProductImage(productId, imageUrl, concurrencyToken)` and `RemoveProductImage(productId, concurrencyToken)`, both `Destructive = true`; `SetProductImage` also `OpenWorld = true` (it reaches the internet). They return the product as `GetProduct` does. | Annotations tell the client what a call may do. |
| I8 | Image URL | `ListProducts` and `GetProduct` (and the two new tools) add `imageUrl`: the absolute address from `Shop:PublicBaseUrl`, `null` without an image. | Claude can show or check the picture and skip products that have one. |
| I9 | Descriptions | Tell Claude: `GetProduct` first for the token; build `https://loremflickr.com/800/600/<keywords>` from English keywords of the name/category (e.g. `candle`, `stained,glass`, `orthodox,icon`); skip products that already have an image unless asked to replace. | The tool description is the only manual the model reads. |
| I10 | ADR | **0015**: outgoing downloads from user-chosen URLs, the rules above. | A new kind of risk, a decision to keep. |

## Build
1. Application: token on `UploadAsync`/`RemoveAsync` (`ProductImageService` uses `IProductRepository`),
   `IProductImageDownloader`, `SetFromUrlAsync`, errors in `CatalogErrors`.
2. Infrastructure: `ProductImageDownloadOptions` (`ProductImages`), `HttpProductImageDownloader`, registration.
3. Web: the two tools in `ProductTools`, `imageUrl` in the product results, server instructions; admin controller
   passes no token.
4. Tests (HTTP mocked by a fake handler – no test touches the internet):
   - downloader: happy path, `http`, host not allowed, redirect to a host not allowed, relative redirect, too many
     redirects, `Content-Length` too large, too large without `Content-Length`, a server error;
   - Application: token conflict on upload/remove/set, a failed download changes nothing;
   - integration through MCP: set (the picture is served at `imageUrl`), not an image, host not allowed, stale token,
     replace (old file gone), remove; `ListProducts`/`GetProduct` show `imageUrl`; `McpConventionTests` names.
5. Docs: `mcp-server.md`, `configuration.md`, ADR 0015 + index, `OVERVIEW.md`, this Status.

## Azure
Nothing new is expected: App Service may call the internet by default, the Blob container exists, `Mcp:Enabled` is on.
`ProductImages:AllowedHosts` goes into `infra/main.bicep` only if a different list is wanted. A Claude connection that
was made read-only must be made again with "Allow changes".

## Not in this phase
- Image search or picking by Claude beyond the URL it builds.
- Resizing or re-encoding images.
- Other hosts than the four (a configuration change, not code).

## Status
Approved 2026-12-09 by the owner (size limit 2 MB). Built on branch `feature/mcp-product-images`, I1–I10 as planned.
- **Application**: `IProductImageService` takes a token on `UploadAsync`/`RemoveAsync` (the admin form passes `null`)
  and has `SetFromUrlAsync`; the service uses `IProductRepository` (for the token). `IProductImageDownloader`.
- **Infrastructure**: `HttpProductImageDownloader` (typed client `ProductImages`, `AllowAutoRedirect = false`),
  `ProductImageDownloadOptions` validated at start-up.
- **Web**: `SetProductImage`, `RemoveProductImage` in `ProductTools`; `ProductImageLinks` adds `imageUrl` to
  `ListProducts`, `GetProduct` and both new tools; server instructions name the two tools.
- **A finding worth keeping**: the stale-token test proves the row version also guards a change of the picture only
  (the owned `ProductImage` lives in the Products row), so no extra "touch" of the product was needed.
- **Tests**: Application +6 (token, download failure, not an image, unknown product); `ProductImageDownloaderTests`
  21 cases without Docker (allowlist, look-alike host, metadata address, user info, redirects on and off the list,
  relative redirect, more than 5, size with and without `Content-Length`, exactly 2 MB, error answers, unreachable);
  `McpTests` +9 (set and serve, replace and delete the old file, stale token, off the list, not a picture, remove,
  `imageUrl` in `ListProducts`, read-only connection, the open-world annotation). `FakeImageHost` in TestSupport
  stands in for the internet.
- **Red checks**: checking only the first URL, not counting the bytes, and ignoring the token each made tests fail.
- **Azure**: nothing to configure; see "Azure" above.
