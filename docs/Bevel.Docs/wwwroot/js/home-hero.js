// Progressive enhancement for the home hero Layered Press Workbench (`[data-hero-workbench]`).
// Handles two independent tablists (source files and output mode toggle) with click + ARIA arrow keys.
(() => {
    const root = document.querySelector('[data-hero-workbench]');
    if (!root) return;

    const gemChip = root.querySelector('.hh__gem-chip');
    const pulse = () => {
        if (!gemChip) return;
        gemChip.classList.remove('is-pulsing');
        void gemChip.offsetWidth;
        gemChip.classList.add('is-pulsing');
    };

    for (const list of root.querySelectorAll('[role="tablist"]')) {
        const tabs = [...list.querySelectorAll('[role="tab"]')];
        const select = (tab, focus) => {
            for (const t of tabs) {
                const on = t === tab;
                t.setAttribute('aria-selected', String(on));
                t.tabIndex = on ? 0 : -1;
                const panel = document.getElementById(t.getAttribute('aria-controls'));
                if (panel) panel.hidden = !on;
            }
            if (focus) tab.focus();
            pulse();
        };

        tabs.forEach((tab, i) => {
            tab.addEventListener('click', () => select(tab, false));
            tab.addEventListener('keydown', e => {
                const move = { ArrowRight: 1, ArrowLeft: -1 }[e.key];
                if (e.key === 'Home') {
                    e.preventDefault();
                    select(tabs[0], true);
                } else if (e.key === 'End') {
                    e.preventDefault();
                    select(tabs[tabs.length - 1], true);
                } else if (move) {
                    e.preventDefault();
                    select(tabs[(i + move + tabs.length) % tabs.length], true);
                }
            });
        });
    }
})();
