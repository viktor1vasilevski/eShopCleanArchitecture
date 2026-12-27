// The shopping assistant's side panel (Views/Shared/_Assistant.cshtml).
// The conversation lives in this tab only (sessionStorage): the server keeps none. Everything from the server is
// shown with textContent, never as HTML: the model's text is untrusted.
(() => {
    const panel = document.getElementById('assistant');
    if (!panel) {
        return;
    }

    const storageKey = 'shop.assistant';
    const maxTurns = Number(panel.dataset.maxTurns) || 10;
    const maxTurnLength = Number(panel.dataset.maxTurnLength) || 2000;
    const list = panel.querySelector('[data-assistant-messages]');
    const status = panel.querySelector('[data-assistant-status]');
    const form = panel.querySelector('[data-assistant-form]');
    const input = form.querySelector('textarea');
    const send = form.querySelector('button[type="submit"]');
    const token = form.querySelector('input[name="__RequestVerificationToken"]').value;

    // Speaker values match AssistantSpeaker on the server.
    const Customer = 1;
    const Assistant = 2;

    const load = () => {
        try {
            return JSON.parse(sessionStorage.getItem(storageKey)) ?? [];
        } catch {
            return [];
        }
    };

    // { speaker, text, products } – products are the cards shown under an answer.
    let turns = load();
    const save = () => sessionStorage.setItem(storageKey, JSON.stringify(turns.slice(-maxTurns)));

    // The server refuses a longer turn. The cut may split an emoji; half of one is not valid text either.
    const forHistory = text => text.slice(0, maxTurnLength).replace(/[\uD800-\uDBFF]$/, '');

    const card = product => {
        const link = document.createElement('a');
        link.className = 'shop-assistant-card';
        link.href = product.url;

        if (product.imageUrl) {
            const image = document.createElement('img');
            image.src = product.imageUrl;
            image.alt = '';
            image.loading = 'lazy';
            link.append(image);
        }

        const name = document.createElement('span');
        name.className = 'shop-assistant-card-name';
        name.textContent = product.name;

        const price = document.createElement('span');
        price.className = 'shop-assistant-card-price';
        price.textContent = product.price;
        if (product.oldPrice) {
            const old = document.createElement('del');
            old.textContent = product.oldPrice;
            price.append(' ', old);
        }
        if (!product.isInStock) {
            price.append(' · out of stock');
        }

        link.append(name, price);
        return link;
    };

    const show = turn => {
        const item = document.createElement('li');
        item.className = turn.speaker === Customer ? 'shop-assistant-customer' : 'shop-assistant-answer';
        const text = document.createElement('p');
        text.textContent = turn.text;
        item.append(text);
        for (const product of turn.products ?? []) {
            item.append(card(product));
        }
        list.append(item);
        item.scrollIntoView({ block: 'end' });
    };

    const busy = isBusy => {
        send.disabled = isBusy;
        input.disabled = isBusy;
        status.textContent = isBusy ? 'Looking for products…' : '';
    };

    turns.forEach(show);

    form.addEventListener('submit', async event => {
        event.preventDefault();
        const message = input.value.trim();
        if (!message) {
            return;
        }

        const history = turns.slice(-maxTurns).map(t => ({ speaker: t.speaker, text: forHistory(t.text) }));
        const question = { speaker: Customer, text: message };
        show(question);
        input.value = '';
        busy(true);

        try {
            const response = await fetch(panel.dataset.endpoint, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', Accept: 'application/json', RequestVerificationToken: token },
                body: JSON.stringify({ message, history }),
            });
            // Signed out meanwhile: the request was redirected to the login page, which is HTML.
            const body = response.redirected ? null : await response.json().catch(() => null);

            if (!response.ok || !body) {
                busy(false);
                // The message is not part of the conversation: let the customer send it again.
                list.lastElementChild?.remove();
                input.value = message;
                status.textContent = response.redirected
                    ? 'Please log in again to use the assistant.'
                    : response.status === 429 && !body
                        ? 'Too many messages in a minute. Wait a moment and try again.'
                        : body?.message ?? 'The assistant is not available right now. Please try the search instead.';
                return;
            }

            const answer = { speaker: Assistant, text: body.text, products: body.products };
            turns.push(question, answer);
            save();
            busy(false);
            show(answer);
            status.textContent = body.remainingToday <= 3 ? `Messages left today: ${body.remainingToday}` : '';
        } catch {
            busy(false);
            list.lastElementChild?.remove();
            input.value = message;
            status.textContent = 'The assistant is not available right now. Please try the search instead.';
        }
        input.focus();
    });

    // Enter sends, Shift+Enter is a new line.
    input.addEventListener('keydown', event => {
        if (event.key === 'Enter' && !event.shiftKey) {
            event.preventDefault();
            form.requestSubmit();
        }
    });

    panel.querySelector('[data-assistant-clear]').addEventListener('click', () => {
        turns = [];
        sessionStorage.removeItem(storageKey);
        list.replaceChildren();
        status.textContent = '';
        input.focus();
    });

    panel.addEventListener('shown.bs.offcanvas', () => input.focus());
})();
