// Discount create/edit form. Convenience only: shows the product or the category picker and the help text for the
// chosen type. Without JavaScript both pickers stay visible and the server uses the one the scope needs.
(() => {
    // The id asp-for gives the select ("Type"), so its <label for="Type"> names it (Phase 30: a custom id had left the
    // field without a label for screen readers).
    const type = document.getElementById('Type');
    if (!type) return;
    const scopes = document.querySelectorAll('input[name="Scope"]');

    const update = () => {
        document.querySelectorAll('[data-for-type]').forEach(el => el.hidden = el.dataset.forType !== type.value);
        const scope = [...scopes].find(s => s.checked)?.value;
        document.querySelectorAll('[data-for-scope]').forEach(el => el.hidden = scope !== undefined && el.dataset.forScope !== scope);
    };

    type.addEventListener('change', update);
    scopes.forEach(s => s.addEventListener('change', update));
    update();
})();
