// The image field of the product form. A chosen file is sent to the server at once (staged) and attached to the product
// only by Save, so a form error does not lose it. Without this script the file is sent with Save instead.
// The checks here are a convenience: the server checks size and format again, by content.
(() => {
    const field = document.getElementById('product-image-field');
    if (!field) return;
    const form = field.closest('form');
    const input = field.querySelector('input[type="file"]');
    const stagedId = field.querySelector('input[name="StagedImageId"]');
    const remove = field.querySelector('input[name="RemoveImage"][type="checkbox"]');
    const preview = document.getElementById('image-preview');
    const previewImage = preview.querySelector('img');
    const previewEmpty = preview.querySelector('span');
    const status = document.getElementById('image-status');
    const error = document.getElementById('image-error');
    const saveButtons = form.querySelectorAll('button[type="submit"]');
    const maxBytes = Number(input.dataset.maxBytes);
    const savedSrc = field.dataset.savedSrc || null;
    const failed = 'The image could not be uploaded. Please try again.';
    const kept = 'New image – it is kept when you save.';

    const show = src => {
        previewImage.hidden = !src;
        if (src) previewImage.src = src; else previewImage.removeAttribute('src');
        previewEmpty.hidden = !!src;
        preview.classList.toggle('admin-image-empty', !src);
    };

    const showError = message => {
        error.textContent = message;
        error.classList.toggle('field-validation-error', !!message);
    };

    const setStatus = text => {
        status.hidden = !text;
        status.textContent = text ?? '';
    };

    // Save waits for the upload, so it never sends an id the server does not have yet.
    const setBusy = busy => saveButtons.forEach(button => { button.disabled = busy; });

    const stage = async file => {
        const body = new FormData();
        body.append('image', file);
        body.append('__RequestVerificationToken', form.querySelector('input[name="__RequestVerificationToken"]').value);
        const response = await fetch(field.dataset.stageUrl, { method: 'POST', body });
        const result = await response.json().catch(() => null);
        if (!response.ok) throw new Error(result?.error ?? failed);
        return result;
    };

    input.addEventListener('change', async () => {
        const file = input.files[0];
        showError('');
        if (!file) return;
        if (file.size > maxBytes) {
            showError(`The image cannot be larger than ${maxBytes / 1024 / 1024} MB.`);
            input.value = '';
            return;
        }

        setBusy(true);
        setStatus('Uploading the image…');
        try {
            const result = await stage(file);
            stagedId.value = result.stagedImageId;
            if (remove) remove.checked = false;
            show(result.previewUrl);
            setStatus(kept);
        } catch (e) {
            showError(e instanceof Error && e.message ? e.message : failed);
            setStatus(stagedId.value ? kept : null);
        } finally {
            // Staged (or refused): the file must not be sent again with Save.
            input.value = '';
            setBusy(false);
        }
    });

    remove?.addEventListener('change', () => {
        if (remove.checked) {
            stagedId.value = '';
            setStatus(null);
            show(null);
        } else {
            show(savedSrc);
        }
    });
})();
