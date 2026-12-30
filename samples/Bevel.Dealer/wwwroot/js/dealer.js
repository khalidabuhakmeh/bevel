/*
 * Bevel.Dealer: progressive-enhancement showroom filtering, comparison tray, financing estimator, and inquiry copy.
 * Hooks: [data-inventory-grid], [data-filter-bar], [data-compare-toggle], [data-compare-tray], [data-calc], [data-copy-stock].
 * Without JavaScript, all vehicles remain browsable via static era, make, body style, and price-band pages.
 */
(() => {
  "use strict";

  const MAX_COMPARE_VEHICLES = 2;
  const DEFAULT_DOWN_PERCENT = 20;
  const DEFAULT_TERM_MONTHS = 60;
  const DEFAULT_APR_PERCENT = "6.9";
  const COPY_RESET_MS = 2000;

  // --- Inventory filter, sort, and 2-car comparison tray ---
  const grid = document.querySelector("[data-inventory-grid]");
  const filterBar = document.querySelector("[data-filter-bar]");

  if (grid && filterBar) {
    filterBar.hidden = false;
    const cards = Array.from(grid.querySelectorAll("[data-vehicle-card]"));
    const makeSelect = filterBar.querySelector("[data-filter='make']");
    const eraSelect = filterBar.querySelector("[data-filter='era']");
    const availabilitySelect = filterBar.querySelector("[data-filter='avail']");
    const sortSelect = filterBar.querySelector("[data-filter='sort']");
    const countEl = filterBar.querySelector("[data-filter-count]");
    const emptyEl = document.querySelector("[data-filter-empty]");
    const resetButtons = Array.from(document.querySelectorAll("[data-filter-reset]"));

    const tray = document.querySelector("[data-compare-tray]");
    const compareHeading = document.querySelector("[data-compare-heading]");
    const compareBody = document.querySelector("[data-compare-body]");
    const clearCompareButton = document.querySelector("[data-compare-clear]");
    const compareCheckboxes = Array.from(document.querySelectorAll("[data-compare-toggle]"));

    const compareRows = [
      ["Status", (dataset) => dataset.status || ""],
      ["Price", (dataset) => dataset.priceLabel],
      ["Mileage", (dataset) => dataset.mileageLabel],
      ["Engine", (dataset) => dataset.engine],
      ["Gearbox", (dataset) => dataset.trans],
      ["Score", (dataset) => `${dataset.score}/100`],
    ];

    const clearAllCompare = () => {
      compareCheckboxes.forEach((checkbox) => {
        checkbox.checked = false;
        checkbox.disabled = false;
      });
      updateCompare();
    };

    const buildCompareTable = (selectedCheckboxes) => {
      const table = document.createElement("table");
      table.className = "compare-table";

      const thead = document.createElement("thead");
      const headRow = document.createElement("tr");
      const specHeader = document.createElement("th");
      specHeader.textContent = "Spec";
      headRow.appendChild(specHeader);

      selectedCheckboxes.forEach((checkbox) => {
        const th = document.createElement("th");
        const headerWrap = document.createElement("div");
        headerWrap.className = "compare-col-head";

        const nameSpan = document.createElement("span");
        nameSpan.textContent = checkbox.dataset.title || "";

        const removeButton = document.createElement("button");
        removeButton.type = "button";
        removeButton.className = "compare-remove";
        removeButton.textContent = "Remove";
        removeButton.setAttribute("aria-label", `Remove ${checkbox.dataset.title || "vehicle"} from comparison`);
        removeButton.addEventListener("click", () => {
          checkbox.checked = false;
          updateCompare();
        });

        headerWrap.appendChild(nameSpan);
        headerWrap.appendChild(removeButton);
        th.appendChild(headerWrap);
        headRow.appendChild(th);
      });

      thead.appendChild(headRow);
      table.appendChild(thead);

      const tbody = document.createElement("tbody");
      compareRows.forEach(([label, readValue]) => {
        const row = document.createElement("tr");
        const rowHeader = document.createElement("th");
        rowHeader.scope = "row";
        rowHeader.textContent = label;
        row.appendChild(rowHeader);

        selectedCheckboxes.forEach((checkbox) => {
          const cell = document.createElement("td");
          cell.textContent = readValue(checkbox.dataset);
          row.appendChild(cell);
        });
        tbody.appendChild(row);
      });

      table.appendChild(tbody);
      return table;
    };

    const updateCompare = () => {
      if (!tray || !compareBody) return;

      // Ensure filtered-out vehicles never occupy a compare slot.
      compareCheckboxes.forEach((checkbox) => {
        const card = checkbox.closest("[data-vehicle-card]");
        if (card?.hidden && checkbox.checked) checkbox.checked = false;
      });

      const selected = compareCheckboxes.filter((checkbox) => checkbox.checked);
      const isFull = selected.length >= MAX_COMPARE_VEHICLES;
      compareCheckboxes.forEach((checkbox) => {
        checkbox.disabled = isFull && !checkbox.checked;
      });

      if (selected.length === 0) {
        tray.hidden = true;
        compareBody.textContent = "";
        return;
      }

      tray.hidden = false;
      if (compareHeading) {
        compareHeading.textContent = selected.length === 1
          ? "1 selected — pick 1 more vehicle to compare"
          : "2 selected — uncheck one or clear to swap";
      }

      compareBody.textContent = "";
      compareBody.appendChild(buildCompareTable(selected));
    };

    const applyFilters = () => {
      const make = makeSelect ? makeSelect.value : "";
      const era = eraSelect ? eraSelect.value : "";
      const availability = availabilitySelect ? availabilitySelect.value : "";
      const sortMode = sortSelect ? sortSelect.value : "featured";

      const visibleCards = cards.filter((card) => {
        const matches = (!make || card.dataset.make === make)
          && (!era || card.dataset.era === era)
          && (!availability || card.dataset.avail === availability);
        card.hidden = !matches;
        return matches;
      });

      visibleCards.sort((first, second) => {
        if (sortMode === "price-asc") return Number(first.dataset.price) - Number(second.dataset.price);
        if (sortMode === "price-desc") return Number(second.dataset.price) - Number(first.dataset.price);
        if (sortMode === "year-asc") return Number(first.dataset.year) - Number(second.dataset.year);
        if (sortMode === "mileage-asc") return Number(first.dataset.mileage) - Number(second.dataset.mileage);
        return Number(first.dataset.order) - Number(second.dataset.order);
      });
      visibleCards.forEach((card) => grid.appendChild(card));

      if (countEl) {
        countEl.textContent = `${visibleCards.length} ${visibleCards.length === 1 ? "vehicle shown" : "vehicles shown"}`;
      }
      if (emptyEl) emptyEl.hidden = visibleCards.length > 0;
      updateCompare();
    };

    [makeSelect, eraSelect, availabilitySelect, sortSelect].forEach((select) => {
      select?.addEventListener("change", applyFilters);
    });

    resetButtons.forEach((button) => {
      button.addEventListener("click", () => {
        if (makeSelect) makeSelect.value = "";
        if (eraSelect) eraSelect.value = "";
        if (availabilitySelect) availabilitySelect.value = "";
        if (sortSelect) sortSelect.value = "featured";
        applyFilters();
      });
    });

    compareCheckboxes.forEach((checkbox) => checkbox.addEventListener("change", updateCompare));
    clearCompareButton?.addEventListener("click", clearAllCompare);
    document.addEventListener("keydown", (event) => {
      if (event.key === "Escape" && tray && !tray.hidden) clearAllCompare();
    });

    applyFilters();
  }

  // --- Financing payment estimator ---
  // Matches the standard amortization formula in Services/DealerFormatting.cs.
  document.querySelectorAll("[data-calc]").forEach((calcRoot) => {
    const price = Number(calcRoot.dataset.price || "0");
    const aprPercent = Number(calcRoot.dataset.apr || DEFAULT_APR_PERCENT);
    const downInput = calcRoot.querySelector("[data-calc-down]");
    const termSelect = calcRoot.querySelector("[data-calc-term]");
    const monthlyOutput = calcRoot.querySelector("[data-calc-monthly]");
    const financedOutput = calcRoot.querySelector("[data-calc-financed]");
    const downOutput = calcRoot.querySelector("[data-calc-down-val]");

    const recalculate = () => {
      const downPercent = Number(downInput ? downInput.value : DEFAULT_DOWN_PERCENT);
      const termMonths = Number(termSelect ? termSelect.value : DEFAULT_TERM_MONTHS);
      const downDollars = Math.round(price * (downPercent / 100));
      const principal = Math.max(0, price - downDollars);
      const monthlyRate = aprPercent / 100 / 12;
      const monthlyPayment = principal > 0
        ? Math.round((principal * monthlyRate) / (1 - Math.pow(1 + monthlyRate, -termMonths)))
        : 0;

      if (downOutput) downOutput.textContent = `${downPercent}% ($${downDollars.toLocaleString("en-US")})`;
      if (financedOutput) financedOutput.textContent = `$${principal.toLocaleString("en-US")}`;
      if (monthlyOutput) monthlyOutput.textContent = `$${monthlyPayment.toLocaleString("en-US")}/mo`;
    };

    downInput?.addEventListener("input", recalculate);
    termSelect?.addEventListener("change", recalculate);
    recalculate();
  });

  // --- Copy stock inquiry reference ---
  document.querySelectorAll("[data-copy-stock]").forEach((copyButton) => {
    copyButton.addEventListener("click", () => {
      const reference = copyButton.getAttribute("data-copy-stock");
      const labelEl = copyButton.querySelector("[data-copy-label]");
      const statusEl = copyButton.parentElement?.querySelector("[data-copy-status]") ?? null;
      if (!reference) return;

      const defaultLabel = labelEl ? labelEl.textContent : "Copy inquiry ref";
      const report = (message, buttonText) => {
        if (labelEl) {
          labelEl.textContent = buttonText;
          setTimeout(() => { labelEl.textContent = defaultLabel; }, COPY_RESET_MS);
        }
        if (statusEl) statusEl.textContent = message;
      };

      if (navigator.clipboard?.writeText) {
        navigator.clipboard.writeText(reference)
          .then(() => report("Inquiry reference copied to clipboard.", "Copied ref"))
          .catch(() => report(`Copy failed. Reference: ${reference}`, "See ref below"));
      } else {
        report(`Clipboard unavailable. Reference: ${reference}`, "See ref below");
      }
    });
  });
})();
