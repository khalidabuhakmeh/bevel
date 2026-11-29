// Enhances `[data-tabs]` blocks rendered by TabsExtension: click, ARIA arrow keys, and
// choices that sync across the page (same label) and persist (localStorage "bevel-tab").
(() => {
    const KEY = 'bevel-tab';
    const roots = [...document.querySelectorAll('[data-tabs]')];
    const label = t => t.textContent.trim();
    const blocks = roots.map(root => ({root, tabs: [...root.querySelectorAll(':scope > .tabs__list > [role="tab"]')]}));

    const select = (block, tab, focus) => {
        for (const t of block.tabs) {
            const on = t === tab;
            t.setAttribute('aria-selected', String(on));
            t.tabIndex = on ? 0 : -1;
            const panel = document.getElementById(t.getAttribute('aria-controls'));
            if (panel) panel.hidden = !on;
        }
        if (focus) tab.focus();
    };

    // Select every block that has a tab with this label.
    const syncLabel = (text, except) => {
        for (const b of blocks) {
            if (b === except) continue;
            const match = b.tabs.find(t => label(t) === text);
            if (match) select(b, match, false);
        }
    };

    const choose = (block, tab, focus) => {
        select(block, tab, focus);
        const text = label(tab);
        syncLabel(text, block);
        try {
            localStorage.setItem(KEY, text);
        } catch (e) {
        }
    };

    for (const block of blocks) {
        const {tabs} = block;
        tabs.forEach((tab, i) => {
            tab.addEventListener('click', () => choose(block, tab, false));
            tab.addEventListener('keydown', e => {
                const move = {ArrowRight: 1, ArrowLeft: -1}[e.key];
                if (e.key === 'Home') {
                    e.preventDefault();
                    choose(block, tabs[0], true);
                } else if (e.key === 'End') {
                    e.preventDefault();
                    choose(block, tabs[tabs.length - 1], true);
                } else if (move) {
                    e.preventDefault();
                    choose(block, tabs[(i + move + tabs.length) % tabs.length], true);
                }
            });
        });
    }

    // Restore the saved choice (only blocks that have that label change).
    try {
        const saved = localStorage.getItem(KEY);
        if (saved) syncLabel(saved, null);
    } catch (e) {
    }
})();
