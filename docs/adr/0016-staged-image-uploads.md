# 0016 – Staged image uploads: the file first, the product with one Save

**Status:** Accepted, Phase 35. Replaces decision 9 of Phase 3 ("an image needs an existing product").

## Context
The admin saved a product's data with Save and its image with a separate Upload button on the edit page. Two buttons
for one product: a changed price was lost when the admin clicked Upload instead of Save, and the image change carried
no concurrency token. One Save for both looks simple, but a browser forgets a chosen file when the form comes back with
an error, and the database and Blob Storage still cannot share a transaction.

## Decision
- **Staged upload**, as the big shop platforms do it: the file is sent as soon as it is chosen (`POST
  /Admin/Products/StageImage`), checked like any image, and kept as `temp/{stagedImageId}` in the images container.
  The form keeps only the id; a preview is served to the admin (`StagedImage`, `no-store`).
- **One Save**: data + staged id (or "Remove the image") go to `IProductService`. Order: validate the data → read the
  staged file and **check it again** → write `products/{productId}/{imageId}.ext` → **one** `SaveChangesAsync`, guarded
  by the row version → delete the replaced file and the staged one. A failed save deletes the new file and keeps the
  staged one for another try (`ProductImageFiles.CleanUpAsync`).
- The form sends a **Guid only**; the server builds the blob name, so a hidden field cannot point at another file.
- **Clean-up by the storage**: a lifecycle rule in `infra/main.bicep` deletes `temp/` blobs a day after their last
  change. Azurite has no lifecycle rules, so locally they stay (see `README.md`, "Product images").
- **Without JavaScript** the file goes with Save and is staged first, so both ways share one path.

## Consequences
- One button; a form error keeps the image; the image change is protected by the concurrency token too.
- The id is generated in the domain, so a new product and its image are created in one Save.
- The file is "moved" through the app (read `temp/`, write `products/`, at most 2 MB) – no server-side blob copy, which
  with Entra tokens would need extra source authorisation.
- A staged file can outlive its form by up to two days (the rule runs once a day). Harmless: it is private.
- The MCP tools keep their own calls (`SetProductImage`, `RemoveProductImage`): a URL, not a form.

## Alternatives
- **Keep two buttons** – simplest, but the trap with the lost price stays.
- **The file only with Save** – one request, but every form error makes the admin choose the file again.
- **Browser straight to storage with a SAS URL** (Shopify's *staged uploads*) – less traffic through the app, but a
  SAS needs a key or a user-delegation key, and the bytes would be checked only after the upload.
- **A background job in the app** to delete leftovers – would also clean Azurite, but it is code, tests and a timer
  for what the storage does for free.

## Links
[`35-product-form-single-save.md`](../prompts/35-product-form-single-save.md),
[`03-product-images.md`](../prompts/03-product-images.md), [ADR 0010](0010-optimistic-concurrency-rowversion.md),
Azure docs *Optimize costs by automatically managing the data lifecycle*.
