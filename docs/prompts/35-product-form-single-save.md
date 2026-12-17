# Phase 35 – One Save for a product and its image

Read [`docs/prompts/03-product-images.md`](03-product-images.md), [`docs/architecture.md`](../architecture.md) and
`ProductImageService` first.

## Goal
Today an admin creates a product, lands on the edit page, and saves the image there with a **separate Upload button**
(and removes it with another). The data and the image are saved by different buttons, so a changed price is lost when
the admin clicks Upload instead of Save. After this phase:

1. The admin fills in name, price, stock, category **and chooses an image on the same form** – on Create and on Edit.
2. The image is sent to the server **at once, in the background**, and kept in a waiting area (`temp/` in the images
   container). A preview shows it.
3. **One Save** stores the product and its image. If the form comes back with an error, the chosen image is not lost.
4. An image that is never saved (the admin cancels or closes the page) is deleted automatically after a day.

This is the pattern of the big shop platforms (Shopify's *staged uploads*, the WordPress media library): upload early,
attach on save.

## Learning focus
- **Staged upload**: a file uploaded before the record it belongs to exists, attached by one save, and cleaned up when
  that save never comes.
- Still **no transaction across the database and blob storage** (Phase 3): the order of the steps keeps them
  consistent – the database never points to a missing file; at worst an unused file is left for the clean-up.
- **Blob lifecycle management** in Bicep: the storage deletes the leftovers itself, no code and no job.
- **Progressive enhancement**: the form also works without JavaScript (the file is then sent with Save).

## Today's state (2026-12-17)
- Create: one form (no image) → redirect to Edit "You can add an image now".
- Edit: three forms – Save (data, with the row-version token), Upload / Remove image (`UploadImage`, `RemoveImage`,
  **no** token), Hide / Show.
- `ProductImageService.StoreAsync`: bytes checked (`ImageFormatDetector`, 2 MB) → upload
  `products/{productId}/{imageId}.ext` → `SetImage` → `SaveChangesAsync` → delete the old file; save fails → delete the
  new file. Also used by the MCP tool `SetProductImage`.
- `product-image.js`: client-side size check and a `blob:` preview (CSP allows `img-src blob:`).
- Bicep: storage account and the private `product-images` container; no lifecycle policy.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| D1 | The forms | Create and Edit: **one form** with the image field inside it and **one Save**. Upload and Remove image buttons go; Remove becomes a **"Remove image" checkbox** applied on Save. **Hide / Show stays a separate button.** | One place that saves the data. Hide / Show is an action, not editing. |
| D2 | Staging | Choosing a file → `product-image.js` posts it to `POST /Admin/Products/StageImage` (antiforgery, admin only) → the bytes are checked like an upload → stored as **`temp/{stagedImageId}`** → `{ stagedImageId, previewUrl }`. The form keeps `StagedImageId` in a hidden field and clears the file input. | The file is on the server before Save, so a validation error does not lose it. |
| D3 | What the form may send | Only the **Guid**. The server builds the name `temp/{guid}` itself and on Save **checks the staged bytes again** (format, size) – nothing about the file is taken from the form. | A hidden field can be edited: no path, type or size from the client. |
| D4 | Preview | `GET /Admin/Products/StagedImage/{id}` (admin only, `Cache-Control: no-store`). | The preview survives a round trip with a validation error; a `blob:` URL would not. |
| D5 | Without JavaScript | The form is `multipart/form-data`; a file that arrives with Save is staged first and then takes the same path. | Works without JS; the integration tests (no browser) use this path. One path in Application. |
| D6 | Order on Save | 1. validate the data (validator, then the domain); 2. read the staged file and check it; 3. write `products/{productId}/{imageId}.ext`; 4. **one** `SaveChangesAsync` – data + image columns, guarded by the row version; 5. delete the old image and the staged file. Step 4 fails → delete the file from step 3; the staged file stays, so Save can be tried again. | The database never points to a missing file. A failed delete is only logged (as today). |
| D7 | How the file is "moved" | **Through the app**: read `temp/…`, write `products/…` (at most 2 MB). No server-side blob copy. | Same code for Azurite and Azure; a server-side copy with Entra tokens needs extra source authorisation. |
| D8 | Clean-up | **Lifecycle management rule** in `infra/main.bicep`: delete blobs with prefix `product-images/temp/` **1 day** after their last change. Runs once a day, so a leftover lives 1–2 days. Locally (Azurite) nothing deletes them – development data, acceptable. | Free (lifecycle management has no charge, deletes are free), no code, no job. Alternative: a background service in the app – more code, would also clean locally. |
| D9 | Concurrency | The image change now goes with the form's **row-version token**. A stale token → conflict, nothing saved, the staged file kept. | Closes today's gap: Upload and Remove image sent no token. |
| D10 | After Create | Back to the product list with "Product … was created." (like Edit). | Going to Edit only existed to add the image. |
| D11 | Where the code goes | Application: `IProductImageService.StageAsync(stream)` → `Result<Guid>`, `OpenStagedAsync(id)`; `CreateProductRequest` / `UpdateProductRequest` get `StagedImageId` (`Guid?`), `UpdateProductRequest` gets `RemoveImage`. `ProductService` runs D6; the file steps shared with the MCP path move into one `internal` helper, so both follow the same rules. Error `CatalogErrors.StagedImageNotFound` ("The chosen image is no longer available; choose it again."). | One use case = one service call = one save. |
| D12 | MCP | Unchanged: `SetProductImage` / `RemoveProductImage` keep their own calls (a URL, not a form). | A separate step per call fits a tool. |
| D13 | ADR | **0016 – Staged image uploads**: upload early, attach on save, lifecycle clean-up. | A new pattern and a changed Phase 3 decision (9: "an image needs an existing product"). |

## Build
1. **Application**: the helper (check bytes → `ProductImage.Create` → write), `StageAsync`, `OpenStagedAsync`,
   `CreateAsync` / `UpdateAsync` with the staged image and `RemoveImage`; the error; `UploadAsync` stays for MCP only
   if still needed, otherwise removed.
2. **Web**: `StageImage`, `StagedImage` actions (request size limit 10 MB as today); `Create` / `Edit` take the file
   (D5), `StagedImageId`, `RemoveImage`; `UploadImage` / `RemoveImage` actions removed; the image card moves into
   `_ProductForm` (Create and Edit); `product-image.js` rewritten (stage on change, preview, error, Save disabled while
   uploading).
3. **Infra**: `Microsoft.Storage/storageAccounts/managementPolicies` with the `temp/` rule.
4. **Tests**
   - Application (fakes): create with a staged image; staged file missing → error, nothing saved; save fails → new
     file deleted, staged file kept; replace → old and staged files deleted; remove checkbox; stale token → no file
     written to `products/`; invalid data → no file written.
   - Integration (Azurite): `StageImage` accepts an image, rejects a non-image and a too-large file, admin only;
     Create with a file (no-JS path); Edit replace and remove; stale token; the old `ProductImageTests` adapted.
   - E2E (Playwright): choose a file → preview → Save → the image is in the shop; a validation error keeps the preview.
5. **Docs**: ADR 0016 + index, `architecture.md` (images), `study-guide.md`, `deployment.md` (lifecycle rule), this
   Status.

## Azure
No new resource and no cost: one lifecycle policy on the existing storage account, deployed by the pipeline.

## Not in this phase
Several images per product, thumbnails/resizing, CDN, direct browser-to-storage upload (SAS).

## Status
- 2026-12-17: plan written and **approved** by the owner (remove image as a checkbox, clean-up by the lifecycle rule –
  nothing local, see README –, back to the list after Create). Built on branch `feature/product-form-single-save`.
- **Domain**: `ProductImage.EnsureAllowed` – the file rules without a product, for staging.
- **Application**: `ProductImageFiles` (internal, shared by `ProductService` and `ProductImageService`): stage, store,
  store a staged file (checked again), clean up after a save. `IProductImageService`: `StageAsync`, `GetStagedAsync`;
  `UploadAsync` removed (no caller left), `RemoveAsync` now always needs a token (only MCP calls it).
  `CreateProductRequest.StagedImageId`, `UpdateProductRequest.StagedImageId` / `RemoveImage`;
  `CatalogErrors.StagedImageNotFound`.
- **Web**: `StageImage` (JSON) and `StagedImage` (preview, `no-store`); `Create` / `Edit` take the file without JS and
  the staged id; `UploadImage` / `RemoveImage` actions removed; `_ProductImageField` inside `_ProductForm`;
  `product-image.js` rewritten. The CSP lost `img-src blob:`: the preview now comes from the server.
- **Infra**: `managementPolicies` rule `delete-unsaved-product-images` (`product-images/temp/`, 1 day).
- **Tests**: Domain +3, Application: `ProductImageServiceTests` rewritten around staging and URLs, `ProductServiceTests`
  +8 (one save, gone/invalid staged file, failed save, replace, remove, token); integration `ProductImageTests`
  rewritten (no-JS form, form error keeps the image, unknown staged id, `StageImage` JSON, preview, admin only);
  E2E: create with an image across a server-side form error.

### Differences from the plan
| What | Why |
|---|---|
| The preview action is `StagedImage`, the JSON record `StageImageResult` | An action and a nested type cannot share a name. |
| `UploadAsync` removed rather than kept | After this change nothing called it; the MCP path uses the shared `ProductImageFiles`. |
| The CSP no longer allows `blob:` images | Not planned, but the only user of `blob:` was the old preview. |
