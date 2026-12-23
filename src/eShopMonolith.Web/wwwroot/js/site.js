// Shared by the shop and the admin area.

// The assistant's conversation (assistant.js) belongs to the signed-in customer: a page without the panel (signed out,
// an admin, the sign-in page) forgets it, so the next person in this tab does not see it.
if (!document.getElementById('assistant')) {
    sessionStorage.removeItem('shop.assistant');
}

// Asks before a destructive form is sent: <form data-confirm="Delete this review?">.
// Replaces inline onsubmit="return confirm(...)", which the Content Security Policy does not allow
// (script-src 'self': only code from our own files runs – an injected handler would not).
document.addEventListener('submit', event => {
    const form = event.target;
    const message = form instanceof HTMLFormElement ? form.dataset.confirm : undefined;
    if (message && !window.confirm(message)) {
        event.preventDefault();
    }
});

// Sends a form only once, however often its button is clicked: <form data-submit-once>, for a form that adds something.
// After the listener above and the validation scripts: a form they stopped was not sent, so its button stays usable.
document.addEventListener('submit', event => {
    const form = event.target;
    if (form instanceof HTMLFormElement && 'submitOnce' in form.dataset && !event.defaultPrevented) {
        form.querySelectorAll('button[type="submit"]').forEach(button => { button.disabled = true; });
    }
});

// The browser's Back button may bring the page back as it was left, with the button still disabled.
window.addEventListener('pageshow', event => {
    if (event.persisted) {
        document.querySelectorAll('form[data-submit-once] button[type="submit"]').forEach(button => { button.disabled = false; });
    }
});
