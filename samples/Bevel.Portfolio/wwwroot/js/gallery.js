(function () {
    // Copy studio email button
    document.querySelectorAll("[data-copy-email]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var val = btn.getAttribute("data-copy-email");
            var status = btn.closest(".inquire-card")?.querySelector("[data-copy-status]");
            var label = btn.querySelector("[data-copy-label]");
            var prev = label ? label.textContent : "Copy email";
            if (!val) return;
            function done(msg, text) {
                if (label) {
                    label.textContent = text;
                    setTimeout(function () { label.textContent = prev; }, 2000);
                }
                if (status) status.textContent = msg;
            }
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(val).then(function () {
                    done("Email address copied to clipboard.", "Copied");
                }).catch(function () {
                    done("Copy manually: " + val, "Select email");
                });
            } else {
                done("Copy manually: " + val, "Select email");
            }
        });
    });

    // Multi-facet filter chips on /works
    var grid = document.querySelector("[data-works-grid]");
    var statusEl = document.querySelector("[data-filter-status]");
    var emptyEl = document.querySelector("[data-filter-empty]");
    var mediumFilter = "all";
    var availFilter = "all";

    function applyFilters() {
        if (!grid) return;
        var cards = Array.from(grid.querySelectorAll(".work-card"));
        var visible = 0;
        cards.forEach(function (card) {
            var matchM = mediumFilter === "all" || card.getAttribute("data-medium") === mediumFilter;
            var matchA = availFilter === "all" || card.getAttribute("data-available") === availFilter;
            var show = matchM && matchA;
            card.hidden = !show;
            if (show) visible++;
        });
        if (statusEl) statusEl.textContent = visible + (visible === 1 ? " work shown" : " works shown");
        if (emptyEl) emptyEl.hidden = visible !== 0;
    }

    document.querySelectorAll("[data-filter-medium]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            mediumFilter = btn.getAttribute("data-filter-medium") || "all";
            document.querySelectorAll("[data-filter-medium]").forEach(function (b) {
                b.setAttribute("aria-pressed", b === btn ? "true" : "false");
            });
            applyFilters();
        });
    });

    document.querySelectorAll("[data-filter-avail]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            availFilter = btn.getAttribute("data-filter-avail") || "all";
            document.querySelectorAll("[data-filter-avail]").forEach(function (b) {
                b.setAttribute("aria-pressed", b === btn ? "true" : "false");
            });
            applyFilters();
        });
    });

    document.querySelectorAll("[data-filter-reset]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            mediumFilter = "all";
            availFilter = "all";
            document.querySelectorAll("[data-filter-medium]").forEach(function (b) {
                b.setAttribute("aria-pressed", b.getAttribute("data-filter-medium") === "all" ? "true" : "false");
            });
            document.querySelectorAll("[data-filter-avail]").forEach(function (b) {
                b.setAttribute("aria-pressed", b.getAttribute("data-filter-avail") === "all" ? "true" : "false");
            });
            applyFilters();
        });
    });

    // Native <dialog> lightbox viewer
    var dialog = document.getElementById("gallery-lightbox");
    if (!dialog || typeof dialog.showModal !== "function") return;
    var imgEl = dialog.querySelector("[data-lb-img]");
    var titleEl = dialog.querySelector("[data-lb-title]");
    var metaEl = dialog.querySelector("[data-lb-meta]");
    var linkEl = dialog.querySelector("[data-lb-link]");
    var lastTrigger = null;
    var currentIndex = 0;

    function visibleCards() {
        return Array.from(document.querySelectorAll(".work-card")).filter(function (c) { return !c.hidden; });
    }

    function renderAt(idx) {
        var list = visibleCards();
        if (!list.length) return;
        currentIndex = (idx + list.length) % list.length;
        var card = list[currentIndex];
        imgEl.src = card.getAttribute("data-lightbox-src") || "";
        imgEl.alt = card.getAttribute("data-lightbox-title") || "";
        titleEl.textContent = card.getAttribute("data-lightbox-title") || "";
        metaEl.textContent = card.getAttribute("data-lightbox-meta") || "";
        linkEl.href = card.getAttribute("data-lightbox-url") || "#";
    }

    document.addEventListener("click", function (ev) {
        var btn = ev.target.closest("[data-lightbox-open]");
        if (!btn) return;
        var card = btn.closest(".work-card");
        if (!card) return;
        var list = visibleCards();
        var idx = list.indexOf(card);
        if (idx < 0) return;
        lastTrigger = btn;
        renderAt(idx);
        dialog.showModal();
    });

    dialog.querySelector("[data-lb-close]")?.addEventListener("click", function () { dialog.close(); });
    dialog.querySelector("[data-lb-prev]")?.addEventListener("click", function () { renderAt(currentIndex - 1); });
    dialog.querySelector("[data-lb-next]")?.addEventListener("click", function () { renderAt(currentIndex + 1); });
    dialog.addEventListener("click", function (ev) {
        if (ev.target === dialog) dialog.close();
    });
    dialog.addEventListener("keydown", function (ev) {
        if (ev.key === "ArrowLeft") { ev.preventDefault(); renderAt(currentIndex - 1); }
        if (ev.key === "ArrowRight") { ev.preventDefault(); renderAt(currentIndex + 1); }
    });
    dialog.addEventListener("close", function () {
        if (lastTrigger) lastTrigger.focus();
    });
})();
