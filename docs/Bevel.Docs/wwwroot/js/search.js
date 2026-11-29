// Search modal (Pagefind). Opens on the `bevel:search` event from site.js (header button, Cmd/Ctrl+K).
// Base path comes from <html data-base> if present, otherwise from this script's own URL (<base>/js/search.js).
(function () {
    var script = document.currentScript;
    var base = document.documentElement.dataset.base ||
        (script && script.src ? new URL("..", script.src).pathname : "/");
    if (!base.endsWith("/")) base += "/";

    var modal = null, input, list, status, pagefind = null, pagefindFailed = false, results = [], active = -1,
        token = 0, lastFocus = null, timer = 0;

    function el(tag, cls, text) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text != null) e.textContent = text;
        return e;
    }

    function build() {
        modal = el("div", "search-modal");
        modal.hidden = true;
        var panel = el("div", "search-modal__panel");
        panel.setAttribute("role", "dialog");
        panel.setAttribute("aria-modal", "true");
        panel.setAttribute("aria-label", "Search the docs");
        var field = el("div", "search-modal__field");
        var icon = el("span", "icon", "search");
        icon.setAttribute("aria-hidden", "true");
        input = el("input", "search-modal__input");
        input.type = "search";
        input.placeholder = "Search the docs";
        input.autocomplete = "off";
        input.spellcheck = false;
        input.setAttribute("role", "combobox");
        input.setAttribute("aria-expanded", "true");
        input.setAttribute("aria-controls", "search-results");
        input.setAttribute("aria-autocomplete", "list");
        input.setAttribute("aria-label", "Search the docs");
        var close = el("button", "search-modal__close");
        close.type = "button";
        close.setAttribute("aria-label", "Close search");
        var x = el("span", "icon", "close");
        x.setAttribute("aria-hidden", "true");
        close.appendChild(x);
        field.append(icon, input, close);
        var box = el("div", "search-modal__box");
        list = el("ul", "search-modal__list");
        list.id = "search-results";
        list.setAttribute("role", "listbox");
        list.setAttribute("aria-label", "Search results");
        status = el("p", "search-modal__empty");
        status.setAttribute("role", "status");
        status.setAttribute("aria-live", "polite");
        var foot = el("div", "search-modal__foot");
        foot.append(el("span", null, "↑ ↓ move"), el("span", null, "↵ open"), el("span", null, "esc close"));
        box.append(status, list, foot);
        panel.append(field, box);
        modal.appendChild(panel);
        document.body.appendChild(modal);

        close.addEventListener("click", closeModal);
        modal.addEventListener("mousedown", function (e) {
            if (e.target === modal) closeModal();
        });
        input.addEventListener("input", function () {
            clearTimeout(timer);
            timer = setTimeout(run, 120);
        });
        modal.addEventListener("keydown", onKey);
    }

    function onKey(e) {
        if (e.key === "Escape") {
            e.preventDefault();
            closeModal();
        } else if (e.key === "ArrowDown") {
            e.preventDefault();
            move(1);
        } else if (e.key === "ArrowUp") {
            e.preventDefault();
            move(-1);
        } else if (e.key === "Enter" && active >= 0 && results[active]) {
            e.preventDefault();
            window.location.href = results[active].url;
        } else if (e.key === "Tab") {
            // Focus trap: input and close button only.
            var f = modal.querySelectorAll("input, button");
            var first = f[0], last = f[f.length - 1];
            if (e.shiftKey && document.activeElement === first) {
                e.preventDefault();
                last.focus();
            } else if (!e.shiftKey && document.activeElement === last) {
                e.preventDefault();
                first.focus();
            }
        }
    }

    function setActive(i) {
        active = i;
        list.querySelectorAll("[role=option]").forEach(function (o, idx) {
            o.setAttribute("aria-selected", idx === i ? "true" : "false");
            if (idx === i) {
                o.scrollIntoView({block: "nearest"});
                input.setAttribute("aria-activedescendant", o.id);
            }
        });
        if (i < 0) input.removeAttribute("aria-activedescendant");
    }

    function move(d) {
        if (!results.length) return;
        setActive((active + d + results.length) % results.length);
    }

    function openModal() {
        if (!modal) build();
        lastFocus = document.activeElement;
        modal.hidden = false;
        document.body.style.overflow = "hidden";
        input.focus();
        input.select();
        if (!pagefind && !pagefindFailed) load();
        else if (pagefindFailed) showUnavailable();
        else if (!input.value) status.textContent = "Type to search the docs.";
    }

    function closeModal() {
        if (!modal) return;
        modal.hidden = true;
        document.body.style.overflow = "";
        if (lastFocus && lastFocus.focus) lastFocus.focus();
    }

    function showUnavailable() {
        list.replaceChildren();
        results = [];
        input.disabled = true;
        status.textContent = "Search is available on the published site.";
    }

    async function load() {
        status.textContent = "Loading search…";
        try {
            pagefind = await import(base + "pagefind/pagefind.js");
            await pagefind.options({baseUrl: base});
            status.textContent = input.value ? "" : "Type to search the docs.";
            if (input.value) run();
        } catch (err) {
            pagefindFailed = true;
            showUnavailable();
        }
    }

    async function run() {
        if (!pagefind) return;
        var q = input.value.trim();
        var my = ++token;
        if (!q) {
            list.replaceChildren();
            results = [];
            setActive(-1);
            status.textContent = "Type to search the docs.";
            return;
        }
        var search = await pagefind.search(q);
        var top = await Promise.all(search.results.slice(0, 8).map(function (r) {
            return r.data();
        }));
        if (my !== token) return;
        results = top.map(function (d) {
            return {url: d.url, title: d.meta.title || d.url, excerpt: d.excerpt, section: d.meta.section || ""};
        });
        list.replaceChildren();
        status.textContent = results.length ? "" : "No results for “" + q + "”.";
        results.forEach(function (r, i) {
            var li = el("li");
            li.setAttribute("role", "presentation");
            var a = el("a", "search-modal__item");
            a.id = "search-opt-" + i;
            a.href = r.url;
            a.setAttribute("role", "option");
            a.setAttribute("aria-selected", "false");
            if (r.section) a.appendChild(el("span", "search-modal__crumb", r.section));
            a.appendChild(highlight("search-modal__title", r.title, q));
            var ex = el("span", "search-modal__excerpt");
            ex.innerHTML = safeExcerpt(r.excerpt);
            a.appendChild(ex);
            a.addEventListener("mousemove", function () {
                if (active !== i) setActive(i);
            });
            li.appendChild(a);
            list.appendChild(li);
        });
        setActive(results.length ? 0 : -1);
    }

    // Pagefind excerpts are HTML-escaped text with <mark>; keep only <mark> tags.
    function safeExcerpt(html) {
        var d = document.createElement("div");
        d.innerHTML = html;
        d.querySelectorAll("*").forEach(function (n) {
            if (n.tagName !== "MARK") n.replaceWith(document.createTextNode(n.textContent));
        });
        return d.innerHTML;
    }

    function highlight(cls, text, q) {
        var span = el("span", cls);
        var words = q.toLowerCase().split(/\s+/).filter(Boolean);
        var lower = text.toLowerCase(), i = 0;
        while (i < text.length) {
            var best = -1, len = 0;
            words.forEach(function (w) {
                var p = lower.indexOf(w, i);
                if (p >= 0 && (best < 0 || p < best)) {
                    best = p;
                    len = w.length;
                }
            });
            if (best < 0) {
                span.appendChild(document.createTextNode(text.slice(i)));
                break;
            }
            if (best > i) span.appendChild(document.createTextNode(text.slice(i, best)));
            var m = document.createElement("mark");
            m.textContent = text.slice(best, best + len);
            span.appendChild(m);
            i = best + len;
        }
        return span;
    }

    document.addEventListener("bevel:search", openModal);
})();
