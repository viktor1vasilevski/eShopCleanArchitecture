// The card page (Views/Payments/Card.cshtml), with PayPal's JavaScript SDK v6. The number, date and CVV are typed into
// PayPal's frames, so neither this script nor the shop ever sees them. Whether the order is paid, only the server says.
(async () => {
    const form = document.getElementById('card-payment');
    const button = form.querySelector('button[type="submit"]');
    const error = form.querySelector('[data-card-error]');
    const status = form.querySelector('[data-card-status]');
    const token = form.querySelector('input[name="__RequestVerificationToken"]').value;

    const showError = message => {
        error.textContent = message;
        error.hidden = !message;
    };

    const busy = (isBusy, text = '') => {
        button.disabled = isBusy;
        status.textContent = text;
    };

    const openFields = async () => {
        const sdk = await window.paypal.createInstance({ clientId: form.dataset.clientId, components: ['card-fields'] });
        const methods = await sdk.findEligibleMethods({ currencyCode: form.dataset.currency });
        if (!methods.isEligible('advanced_cards')) {
            throw new Error('Cards are not offered.');
        }

        const session = sdk.createCardFieldsOneTimePaymentSession();
        for (const place of form.querySelectorAll('[data-card-field]')) {
            const { cardField: type, placeholder } = place.dataset;
            place.append(session.createCardFieldsComponent(placeholder ? { type, placeholder } : { type }));
        }
        return session;
    };

    // Returns { reference }, { next } or { message }, as CardPaymentAnswerModel.
    const ask = async (url, whilePaused) => {
        const response = await fetch(url, { method: 'POST', headers: { Accept: 'application/json', RequestVerificationToken: token } });
        // Signed out meanwhile: the request was redirected to the login page, which is HTML.
        if (response.redirected) {
            return { message: 'Please log in again, then open your order to pay it.' };
        }
        if (response.status === 429) {
            return { message: 'Too many tries in a minute. Wait a moment and try again.' };
        }
        // The shop is closed until the next month and says so.
        if (response.status === 503) {
            return { message: `${(await response.json()).message} ${whilePaused}` };
        }
        if (!response.ok) {
            throw new Error(`The shop answered ${response.status}.`);
        }
        return response.json();
    };

    // The fields check themselves only when they are sent, and tell the mistake only in the text of the error.
    const mistakeIn = problem => {
        const field = /card (number|expiry|cvv) field/.exec(problem?.message)?.[1];
        return { number: 'Check the card number.', expiry: 'Check the expiry date.', cvv: 'Check the CVV.' }[field];
    };

    const pay = async session => {
        const started = await ask(form.dataset.startUrl, 'Nothing was charged.');
        if (!started.reference) {
            return started;
        }

        try {
            await session.submit(started.reference);
        } catch (problem) {
            const mistake = mistakeIn(problem);
            if (mistake) {
                return { message: mistake };
            }
            // Anything else may have happened after the bank said yes: the server knows.
        }

        status.textContent = 'Finishing the payment…';
        return ask(form.dataset.finishUrl, 'Open your order then to see whether the payment worked.');
    };

    let session;
    try {
        session = await openFields();
        busy(false);
    } catch {
        busy(true);
        showError('The card fields could not be loaded. Load the page again, or go back to the order.');
    }

    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (!session || button.disabled) {
            return;
        }

        showError('');
        busy(true, 'Do not close this page. Your bank may ask you to confirm the payment.');
        try {
            const answer = await pay(session);
            if (answer.next) {
                location.assign(answer.next);
                return; // still busy: the button must not work while the next page loads
            }
            showError(answer.message);
        } catch {
            showError('We could not find out whether the payment worked. Open your order to see it.');
        }
        busy(false);
    });
})();