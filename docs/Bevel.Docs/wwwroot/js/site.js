// Site chrome: theme toggle, mobile drawer, "On this page" scroll-spy, back to top, search hook.
// Everything here is progressive enhancement; the page reads fine without it.
(function () {
    var root = document.documentElement;

    // ---- Theme (the pre-paint script in <head> already applied a saved choice) ----
    function isDark() {
        var t = root.dataset.theme;
        return t ? t === "dark" : window.matchMedia("(prefers-color-scheme: dark)").matches;
    }

    function syncToggles() {
        var dark = isDark();
        document.querySelectorAll("[data-theme-toggle]").forEach(function (b) {
            b.hidden = false;
            b.setAttribute("aria-pressed", dark ? "true" : "false");
            b.setAttribute("aria-label", "Dark mode");
        });
        // Keep the "when-light/when-dark" helpers in the drawer correct even when following the OS.
        document.querySelectorAll(".when-light").forEach(function (e) {
            e.style.display = dark ? "none" : "";
        });
        document.querySelectorAll(".when-dark").forEach(function (e) {
            e.style.display = dark ? "" : "none";
        });
    }

    document.querySelectorAll("[data-theme-toggle]").forEach(function (b) {
        b.addEventListener("click", function () {
            var next = isDark() ? "light" : "dark";
            root.dataset.theme = next;
            try {
                localStorage.setItem("theme", next);
            } catch (e) {
            }
            syncToggles();
            document.dispatchEvent(new CustomEvent("bevel:theme", {detail: next}));
        });
    });
    window.matchMedia("(prefers-color-scheme: dark)").addEventListener("change", syncToggles);
    syncToggles();

    // ---- Drawer ----
    var drawer = document.querySelector("[data-drawer]");
    var scrim = document.querySelector("[data-scrim]");
    var openers = document.querySelectorAll("[data-nav-open]");

    function setDrawer(open) {
        if (!drawer) return;
        drawer.classList.toggle("is-open", open);
        if (scrim) scrim.classList.toggle("is-open", open);
        document.body.classList.toggle("nav-open", open);
        openers.forEach(function (o) {
            o.setAttribute("aria-expanded", open ? "true" : "false");
        });
        if (open) {
            var c = drawer.querySelector("[data-nav-close]");
            if (c) c.focus();
        } else if (document.activeElement && drawer.contains(document.activeElement)) {
            openers[0] && openers[0].focus();
        }
    }

    openers.forEach(function (o) {
        o.addEventListener("click", function () {
            setDrawer(true);
        });
    });
    document.querySelectorAll("[data-nav-close]").forEach(function (c) {
        c.addEventListener("click", function () {
            setDrawer(false);
        });
    });
    if (scrim) scrim.addEventListener("click", function () {
        setDrawer(false);
    });
    document.addEventListener("keydown", function (e) {
        if (e.key === "Escape" && drawer && drawer.classList.contains("is-open")) setDrawer(false);
    });
    window.matchMedia("(min-width: 1024px)").addEventListener("change", function (m) {
        if (m.matches) setDrawer(false);
    });
    // The drawer is off-screen when closed on small screens; keep it out of the tab order.
    var small = window.matchMedia("(max-width: 1023px)");

    function inertDrawer() {
        if (drawer) {
            if (small.matches && !drawer.classList.contains("is-open")) drawer.setAttribute("inert", ""); else drawer.removeAttribute("inert");
        }
    }

    small.addEventListener("change", inertDrawer);
    new MutationObserver(inertDrawer).observe(drawer || document.body, {attributes: true, attributeFilter: ["class"]});
    inertDrawer();

    // ---- Scroll-spy for "On this page" ----
    var toc = document.querySelector("[data-toc]");
    if (toc && "IntersectionObserver" in window) {
        var links = Array.prototype.slice.call(document.querySelectorAll(".otp a[href^='#']"));
        var byId = {};
        links.forEach(function (a) {
            var id = decodeURIComponent(a.getAttribute("href").slice(1));
            (byId[id] = byId[id] || []).push(a);
        });
        var heads = Object.keys(byId).map(function (id) {
            return document.getElementById(id);
        }).filter(Boolean);
        var current = null;

        function activate(id) {
            if (id === current) return;
            current = id;
            links.forEach(function (a) {
                a.classList.remove("is-active");
                a.removeAttribute("aria-current");
            });
            (byId[id] || []).forEach(function (a) {
                a.classList.add("is-active");
                a.setAttribute("aria-current", "location");
            });
        }

        function spy() {
            var y = 120, id = heads.length ? heads[0].id : null;
            heads.forEach(function (h) {
                if (h.getBoundingClientRect().top <= y) id = h.id;
            });
            if (heads.length && window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 4) id = heads[heads.length - 1].id;
            if (id) activate(id);
        }

        var ticking = false;
        window.addEventListener("scroll", function () {
            if (!ticking) {
                ticking = true;
                requestAnimationFrame(function () {
                    ticking = false;
                    spy();
                });
            }
        }, {passive: true});
        window.addEventListener("hashchange", spy);
        spy();
    }

    // ---- Back to top ----
    document.querySelectorAll("[data-back-to-top]").forEach(function (a) {
        a.addEventListener("click", function (e) {
            e.preventDefault();
            window.scrollTo({
                top: 0,
                behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth"
            });
            var m = document.getElementById("content");
            if (m) m.focus({preventScroll: true});
        });
    });

    // ---- Search hook (wired in a later task): any [data-search] opens it, Cmd/Ctrl+K too ----
    function openSearch() {
        document.dispatchEvent(new CustomEvent("bevel:search"));
    }

    document.querySelectorAll("[data-search]").forEach(function (b) {
        b.addEventListener("click", openSearch);
    });
    document.addEventListener("keydown", function (e) {
        if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "k") {
            e.preventDefault();
            openSearch();
        }
    });
})();
