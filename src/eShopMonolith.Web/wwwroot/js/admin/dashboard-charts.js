// The dashboard's tooltip: the charts are drawn on the server, every mark carries its text in data-tip, and this
// script only shows that text next to the pointer. Without it the charts, the legends and the table still say it all.
(() => {
    const charts = document.querySelectorAll('.admin-chart');
    if (charts.length === 0) return;

    const tip = document.createElement('div');
    tip.className = 'admin-chart-tooltip';
    tip.setAttribute('role', 'tooltip');
    tip.hidden = true;
    document.body.append(tip);

    const offset = 12;

    // Kept inside the window: flipped to the left of the pointer near the right edge.
    const place = event => {
        const { innerWidth } = window;
        const width = tip.offsetWidth;
        const left = event.clientX + offset + width > innerWidth
            ? event.clientX - offset - width
            : event.clientX + offset;
        tip.style.left = `${Math.max(4, left)}px`;
        tip.style.top = `${event.clientY + offset}px`;
    };

    charts.forEach(chart => {
        chart.addEventListener('pointermove', event => {
            const mark = event.target.closest('[data-tip]');
            if (!mark || !chart.contains(mark)) {
                tip.hidden = true;
                return;
            }
            tip.textContent = mark.dataset.tip;
            tip.hidden = false;
            place(event);
        });
        chart.addEventListener('pointerleave', () => { tip.hidden = true; });
    });
})();
