// Product image upload on the product edit page. Convenience only: the server checks size and format again
// (by content, not by name). The preview uses a blob: URL – allowed by the Content Security Policy (img-src blob:).
(() => {
    const form = document.getElementById('image-upload-form');
    if (!form) return;
    const input = document.getElementById('image-file');
    const error = document.getElementById('image-error');
    const preview = document.getElementById('image-preview');
    const previewImage = preview.querySelector('img');
    const previewEmpty = preview.querySelector('span');
    const previewNote = document.getElementById('image-preview-note');
    const savedSrc = previewImage.getAttribute('src');
    const maxBytes = Number(input.dataset.maxBytes);
    let previewUrl = null;

    const check = () => {
        const file = input.files[0];
        const tooLarge = file !== undefined && file.size > maxBytes;
        error.textContent = tooLarge ? `The image cannot be larger than ${maxBytes / 1024 / 1024} MB.` : '';
        error.hidden = !tooLarge;
        return !tooLarge;
    };

    // Show the chosen file right away (it is only saved when Upload is clicked).
    const showPreview = () => {
        if (previewUrl) URL.revokeObjectURL(previewUrl);
        const file = input.files[0];
        previewUrl = file ? URL.createObjectURL(file) : null;
        const src = previewUrl ?? savedSrc;
        previewImage.hidden = !src;
        if (src) previewImage.src = src;
        previewEmpty.hidden = !!src;
        preview.classList.toggle('admin-image-empty', !src);
        previewNote.hidden = !previewUrl;
    };

    input.addEventListener('change', () => { check(); showPreview(); });
    form.addEventListener('submit', event => { if (!check()) event.preventDefault(); });
})();
