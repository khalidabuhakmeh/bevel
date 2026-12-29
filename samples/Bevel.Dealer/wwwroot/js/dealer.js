// Progressive-enhancement interactions for Bevel.Dealer:
// 1. Multi-facet filter + sort + empty state on /inventory
// 2. 2-car side-by-side comparison tray on /inventory
// 3. Monthly payment estimator on /vehicles/{Slug}
// 4. Copy stock inquiry reference button
(function () {
    // --- Inventory filter & sort ---
    var grid = document.querySelector("[data-inventory-grid]");
    var filterBar = document.querySelector("[data-filter-bar]");
    if (grid && filterBar) {
        filterBar.hidden = false;
        var cards = Array.from(grid.querySelectorAll("[data-vehicle-card]"));
        var makeSel = filterBar.querySelector("[data-filter='make']");
        var eraSel = filterBar.querySelector("[data-filter='era']");
        var availSel = filterBar.querySelector("[data-filter='avail']");
        var sortSel = filterBar.querySelector("[data-filter='sort']");
        var countEl = filterBar.querySelector("[data-filter-count]");
        var emptyEl = document.querySelector("[data-filter-empty]");
        var resetBtns = Array.from(document.querySelectorAll("[data-filter-reset]"));

        // --- 2-car compare tray ---
        var tray = document.querySelector("[data-compare-tray]");
        var compareHeading = document.querySelector("[data-compare-heading]");
        var compareBody = document.querySelector("[data-compare-body]");
        var clearCompare = document.querySelector("[data-compare-clear]");
        var checkboxes = Array.from(document.querySelectorAll("[data-compare-toggle]"));

        function clearAllCompare() {
            checkboxes.forEach(function (c) { c.checked = false; c.disabled = false; });
            updateCompare();
        }

        function updateCompare() {
            if (!tray || !compareBody) return;
            // Ensure hidden/filtered-out vehicles never occupy a compare slot.
            checkboxes.forEach(function (chk) {
                var card = chk.closest("[data-vehicle-card]");
                if (card && card.hidden && chk.checked) chk.checked = false;
            });

            var picked = checkboxes.filter(function (c) { return c.checked; });
            if (picked.length >= 2) {
                checkboxes.forEach(function (c) { if (!c.checked) c.disabled = true; });
            } else {
                checkboxes.forEach(function (c) { c.disabled = false; });
            }

            if (picked.length === 0) {
                tray.hidden = true;
                compareBody.textContent = "";
                return;
            }

            tray.hidden = false;
            if (compareHeading) {
                compareHeading.textContent = picked.length === 1
                    ? "1 selected — pick 1 more vehicle to compare"
                    : "2 selected — uncheck one or clear to swap";
            }

            var table = document.createElement("table");
            table.className = "compare-table";

            var thead = document.createElement("thead");
            var headRow = document.createElement("tr");
            var blankTh = document.createElement("th");
            blankTh.textContent = "Spec";
            headRow.appendChild(blankTh);
            picked.forEach(function (chk) {
                var th = document.createElement("th");
                var wrap = document.createElement("div");
                wrap.className = "compare-col-head";
                var nameSpan = document.createElement("span");
                nameSpan.textContent = chk.dataset.title || "";
                var rmBtn = document.createElement("button");
                rmBtn.type = "button";
                rmBtn.className = "compare-remove";
                rmBtn.textContent = "Remove";
                rmBtn.setAttribute("aria-label", "Remove " + (chk.dataset.title || "vehicle") + " from comparison");
                rmBtn.addEventListener("click", function () {
                    chk.checked = false;
                    updateCompare();
                });
                wrap.appendChild(nameSpan);
                wrap.appendChild(rmBtn);
                th.appendChild(wrap);
                headRow.appendChild(th);
            });
            thead.appendChild(headRow);
            table.appendChild(thead);

            var tbody = document.createElement("tbody");
            var rows = [
                ["Status", function (d) { return d.status || ""; }],
                ["Price", function (d) { return d.priceLabel; }],
                ["Mileage", function (d) { return d.mileageLabel; }],
                ["Engine", function (d) { return d.engine; }],
                ["Gearbox", function (d) { return d.trans; }],
                ["Score", function (d) { return d.score + "/100"; }]
            ];
            rows.forEach(function (r) {
                var tr = document.createElement("tr");
                var th = document.createElement("th");
                th.scope = "row";
                th.textContent = r[0];
                tr.appendChild(th);
                picked.forEach(function (chk) {
                    var td = document.createElement("td");
                    td.textContent = r[1](chk.dataset);
                    tr.appendChild(td);
                });
                tbody.appendChild(tr);
            });
            table.appendChild(tbody);
            compareBody.textContent = "";
            compareBody.appendChild(table);
        }

        function apply() {
            var make = makeSel ? makeSel.value : "";
            var era = eraSel ? eraSel.value : "";
            var avail = availSel ? availSel.value : "";
            var sort = sortSel ? sortSel.value : "featured";

            var visible = [];
            cards.forEach(function (card) {
                var ok = (!make || card.dataset.make === make)
                    && (!era || card.dataset.era === era)
                    && (!avail || card.dataset.avail === avail);
                card.hidden = !ok;
                if (ok) visible.push(card);
            });

            visible.sort(function (a, b) {
                if (sort === "price-asc") return Number(a.dataset.price) - Number(b.dataset.price);
                if (sort === "price-desc") return Number(b.dataset.price) - Number(a.dataset.price);
                if (sort === "year-asc") return Number(a.dataset.year) - Number(b.dataset.year);
                if (sort === "mileage-asc") return Number(a.dataset.mileage) - Number(b.dataset.mileage);
                return Number(a.dataset.order) - Number(b.dataset.order);
            });
            visible.forEach(function (c) { grid.appendChild(c); });

            if (countEl) countEl.textContent = visible.length + (visible.length === 1 ? " vehicle shown" : " vehicles shown");
            if (emptyEl) emptyEl.hidden = visible.length > 0;
            updateCompare();
        }

        [makeSel, eraSel, availSel, sortSel].forEach(function (el) {
            if (el) el.addEventListener("change", apply);
        });
        resetBtns.forEach(function (btn) {
            btn.addEventListener("click", function () {
                if (makeSel) makeSel.value = "";
                if (eraSel) eraSel.value = "";
                if (availSel) availSel.value = "";
                if (sortSel) sortSel.value = "featured";
                apply();
            });
        });

        checkboxes.forEach(function (chk) { chk.addEventListener("change", updateCompare); });
        if (clearCompare) clearCompare.addEventListener("click", clearAllCompare);
        document.addEventListener("keydown", function (ev) {
            if (ev.key === "Escape" && tray && !tray.hidden) clearAllCompare();
        });

        apply();
    }

    // --- Financing estimator ---
    document.querySelectorAll("[data-calc]").forEach(function (root) {
        var price = Number(root.dataset.price || "0");
        var apr = Number(root.dataset.apr || "6.9");
        var downInput = root.querySelector("[data-calc-down]");
        var termInput = root.querySelector("[data-calc-term]");
        var outMonthly = root.querySelector("[data-calc-monthly]");
        var outFinanced = root.querySelector("[data-calc-financed]");
        var outDownVal = root.querySelector("[data-calc-down-val]");

        function recalc() {
            var downPct = Number(downInput ? downInput.value : 20);
            var term = Number(termInput ? termInput.value : 60);
            var downDollars = Math.round(price * (downPct / 100));
            var principal = Math.max(0, price - downDollars);
            var r = apr / 100 / 12;
            var monthly = principal > 0 ? Math.round(principal * r / (1 - Math.pow(1 + r, -term))) : 0;
            if (outDownVal) outDownVal.textContent = downPct + "% ($" + downDollars.toLocaleString("en-US") + ")";
            if (outFinanced) outFinanced.textContent = "$" + principal.toLocaleString("en-US");
            if (outMonthly) outMonthly.textContent = "$" + monthly.toLocaleString("en-US") + "/mo";
        }
        if (downInput) downInput.addEventListener("input", recalc);
        if (termInput) termInput.addEventListener("change", recalc);
        recalc();
    });

    // --- Copy stock inquiry with accessible status & fallback ---
    document.querySelectorAll("[data-copy-stock]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var text = btn.getAttribute("data-copy-stock");
            var label = btn.querySelector("[data-copy-label]");
            var status = btn.parentElement ? btn.parentElement.querySelector("[data-copy-status]") : null;
            if (!text) return;
            var prev = label ? label.textContent : "Copy inquiry ref";
            function report(msg, btnText) {
                if (label) {
                    label.textContent = btnText;
                    setTimeout(function () { label.textContent = prev; }, 2000);
                }
                if (status) status.textContent = msg;
            }
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(text).then(function () {
                    report("Inquiry reference copied to clipboard.", "Copied ref");
                }).catch(function () {
                    report("Copy failed. Reference: " + text, "See ref below");
                });
            } else {
                report("Clipboard unavailable. Reference: " + text, "See ref below");
            }
        });
    });
})();
