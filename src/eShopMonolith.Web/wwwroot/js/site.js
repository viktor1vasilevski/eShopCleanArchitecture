// Shared by the shop and the admin area.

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
