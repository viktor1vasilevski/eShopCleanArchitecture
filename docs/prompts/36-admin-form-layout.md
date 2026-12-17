# Phase 36 – Product and category forms that use the width

## Goal
On a wide screen the product form used about 60% of the width; on Create the right side was empty, on Edit it held
only two small cards (visibility, created/changed). The image sat at the bottom, under the description. The category
form had the same empty right side. After this phase:

1. **Product, Create and Edit**: two columns. Left: the details (name, category, price, stock, description). Right:
   the **image** with a large preview, then **visibility** and (Edit only) **created / changed**.
2. **Category, Edit**: right column with the **number of products** (view them, add one), created / changed and
   **Delete** (moved from the button row).
3. **Category, Create**: stays one narrow card – two fields do not fill two columns, and filler would not help.
4. On a phone the columns stack: details, image, the rest, then the buttons.

## Decisions
| # | Decision | Why |
|---|---|---|
| D1 | The product form element wraps both columns; a CSS grid places the details, the side column and the buttons. | The image field is part of the form, so it must be inside it. A grid puts the buttons under the details on a wide screen and after the image on a phone. |
| D2 | The visibility button (Edit) is inside the product form's markup but submits a separate, empty form after it (`form="visibility-form"`). | Forms cannot be nested; the `form` attribute keeps the button where it belongs visually with valid HTML. It is not the form's default button, so Enter still saves. |
| D3 | On Create the visibility card only says that a new product is visible at once. | The same place as on Edit, instead of a line under the form. |
| D4 | The category form model gets `ProductCount` (already in `CategoryResponse`). | "3 products – view them" is useful next to the form; no new query. |

## Build
- `Admin/Views/Products`: `Create`, `Edit`, `_ProductForm` (details only), `_ProductImageField` (a card of its own).
- `Admin/Views/Categories/Edit` + `CategoryFormViewModel.ProductCount`, set in `CategoriesController`.
- `admin.css`: the form grid; the preview fills the side column.
- Tests: the browser test still drives the product form (labels and buttons unchanged); an integration test for the
  product count on the category edit page.

## Not in this phase
- Other admin forms (discounts, orders) – same idea later if this one works well.

## Status
- [x] Plan approved (2026-12-17)
- [x] Built and tested: an integration test for the product count on the category edit page; the browser test also
  hides the product with the visibility button.
- [ ] Checked by eye on a wide screen and on a phone
