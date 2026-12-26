// Site chrome: theme toggle, mobile drawer, "On this page" scroll-spy, search hook.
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
            if ((small.matches || document.querySelector(".docs-shell--tool")) && !drawer.classList.contains("is-open")) drawer.setAttribute("inert", ""); else drawer.removeAttribute("inert");
        }
    }

    small.addEventListener("change", inertDrawer);
    new MutationObserver(inertDrawer).observe(drawer || document.body, {attributes: true, attributeFilter: ["class"]});
    inertDrawer();

    // ---- Scroll-spy for "On this page" ----
    var toc = document.querySelector("[data-toc]");
    if (toc && "IntersectionObserver" in window) {
        var links = Array.prototype.slice.call(document.querySelectorAll(".otp li a[href^='#']"));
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

    // ---- Table horizontal scroll affordance (only active when a table actually overflows) ----
    var frames = document.querySelectorAll(".table-frame");
    if (frames.length) {
        var reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
        var controllers = [];

        function enhanceFrame(frame) {
            var viewport = frame.querySelector(".table-frame__viewport");
            var scroller = frame.querySelector(".table-scroll");
            if (!viewport || !scroller) return;

            var bar = null, track = null, thumb = null, prevBtn = null, nextBtn = null;

            function ensureBar() {
                if (bar) return;
                bar = document.createElement("div");
                bar.className = "table-frame__bar";

                var label = document.createElement("span");
                label.className = "table-frame__label";
                label.textContent = "Scroll table";

                track = document.createElement("div");
                track.className = "table-frame__track";
                track.setAttribute("aria-hidden", "true");
                thumb = document.createElement("span");
                thumb.className = "table-frame__thumb";
                track.appendChild(thumb);
                track.addEventListener("click", function (e) {
                    var rect = track.getBoundingClientRect();
                    if (rect.width <= 0) return;
                    var ratio = Math.min(1, Math.max(0, (e.clientX - rect.left) / rect.width));
                    var max = Math.max(0, scroller.scrollWidth - scroller.clientWidth);
                    scroller.scrollTo({
                        left: Math.round(ratio * max),
                        behavior: reducedMotion.matches ? "auto" : "smooth"
                    });
                });

                var controls = document.createElement("span");
                controls.className = "table-frame__controls";

                prevBtn = document.createElement("button");
                prevBtn.type = "button";
                prevBtn.className = "table-frame__btn";
                prevBtn.setAttribute("aria-label", "Scroll table left");
                prevBtn.textContent = "\u2190";

                nextBtn = document.createElement("button");
                nextBtn.type = "button";
                nextBtn.className = "table-frame__btn";
                nextBtn.setAttribute("aria-label", "Scroll table right");
                nextBtn.textContent = "\u2192";

                function step(dir) {
                    var delta = Math.max(120, Math.round(scroller.clientWidth * 0.6));
                    scroller.scrollBy({
                        left: dir * delta,
                        behavior: reducedMotion.matches ? "auto" : "smooth"
                    });
                }

                prevBtn.addEventListener("click", function () { step(-1); });
                nextBtn.addEventListener("click", function () { step(1); });

                controls.appendChild(prevBtn);
                controls.appendChild(nextBtn);
                bar.appendChild(label);
                bar.appendChild(track);
                bar.appendChild(controls);
                frame.insertBefore(bar, viewport);
            }

            function sync() {
                var sw = scroller.scrollWidth;
                var cw = scroller.clientWidth;
                var overflow = sw - cw > 4;
                if (!overflow) {
                    frame.removeAttribute("data-overflow");
                    frame.removeAttribute("data-scroll-left");
                    frame.removeAttribute("data-scroll-right");
                    scroller.removeAttribute("tabindex");
                    if (bar) bar.hidden = true;
                    return;
                }

                ensureBar();
                bar.hidden = false;
                frame.setAttribute("data-overflow", "true");
                scroller.tabIndex = 0;

                var max = sw - cw;
                var left = scroller.scrollLeft;
                var canLeft = left > 2;
                var canRight = left < max - 2;

                frame.setAttribute("data-scroll-left", canLeft ? "true" : "false");
                frame.setAttribute("data-scroll-right", canRight ? "true" : "false");
                prevBtn.disabled = !canLeft;
                nextBtn.disabled = !canRight;

                var visiblePct = Math.min(100, Math.max(15, (cw / sw) * 100));
                var progress = max > 0 ? Math.min(1, Math.max(0, left / max)) : 0;
                thumb.style.width = visiblePct.toFixed(1) + "%";
                thumb.style.left = (progress * (100 - visiblePct)).toFixed(1) + "%";
            }

            var pending = false;
            scroller.addEventListener("scroll", function () {
                if (!pending) {
                    pending = true;
                    requestAnimationFrame(function () {
                        pending = false;
                        sync();
                    });
                }
            }, {passive: true});

            controllers.push(sync);
            if ("ResizeObserver" in window) {
                var ro = new ResizeObserver(sync);
                ro.observe(scroller);
                var tbl = scroller.querySelector("table");
                if (tbl) ro.observe(tbl);
            }
            sync();
        }

        frames.forEach(enhanceFrame);
        window.addEventListener("resize", function () {
            controllers.forEach(function (fn) { fn(); });
        }, {passive: true});
        if (document.fonts && document.fonts.ready) {
            document.fonts.ready.then(function () {
                controllers.forEach(function (fn) { fn(); });
            });
        }
    }

    // ---- Analytics events (pushed only when GTM dataLayer is active in production) ----
    function pushEvent(name, extra) {
        if (!Array.isArray(window.dataLayer)) return;
        var payload = {event: name};
        if (extra) {
            Object.keys(extra).forEach(function (k) { payload[k] = extra[k]; });
        }
        window.dataLayer.push(payload);
    }

    document.addEventListener("click", function (e) {
        var target = e.target;
        if (!target || typeof target.closest !== "function") return;

        var copyBtn = target.closest(".code-block__copy");
        if (copyBtn) {
            var path = window.location.pathname;
            if (path === "/" || path === "/get-started/quickstart/" || path === "/get-started/quickstart") {
                pushEvent("quickstart_copy", {page_path: path});
            }
            return;
        }

        if (target.closest("[data-download-all]")) {
            pushEvent("builder_zip_download", {page_path: window.location.pathname});
            return;
        }

        var servicesLink = target.closest("[data-services-contact], a[href^='https://khalidabuhakmeh.com/work-with-me']");
        if (servicesLink) {
            pushEvent("services_contact_click", {
                page_path: window.location.pathname,
                cta_location: servicesLink.getAttribute("data-services-contact") || "link",
                link_url: servicesLink.getAttribute("href") || ""
            });
            return;
        }

        var ghLink = target.closest("a[href^='https://github.com/khalidabuhakmeh/bevel']");
        if (ghLink) {
            pushEvent("github_click", {link_url: ghLink.getAttribute("href") || ""});
        }
    });
})();
