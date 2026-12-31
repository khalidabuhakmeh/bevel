/*
 * Bevel.Classifieds: progressive-enhancement saved watchlist (localStorage), ID copy, and home-page filtering.
 * Hooks: #watchlist-panel, [data-save-btn], [data-copy-id], [data-filter-bar], [data-listing-grid], [data-listing-card].
 * Without JavaScript, listings remain browsable through static category, neighborhood, and price-band pages.
 */
(() => {
  "use strict";

  const STORAGE_KEY = "pdx-exchange-watchlist-v1";
  const COPY_RESET_MS = 1600;

  const loadWatchlist = () => {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      const parsed = raw ? JSON.parse(raw) : [];
      return Array.isArray(parsed) ? parsed : [];
    } catch {
      return [];
    }
  };

  const saveWatchlist = (items) => {
    try { localStorage.setItem(STORAGE_KEY, JSON.stringify(items)); } catch {}
  };

  // --- Saved watchlist drawer ---
  const watchPanel = document.getElementById("watchlist-panel");
  const watchToggle = document.querySelector("[data-watch-toggle]");
  const watchClose = document.querySelector("[data-watch-close]");
  const watchClear = document.querySelector("[data-watch-clear]");
  const watchCount = document.querySelector("[data-watch-count]");
  const watchList = document.querySelector("[data-watch-list]");
  const watchEmpty = document.querySelector("[data-watch-empty]");

  const renderWatchlist = () => {
    const items = loadWatchlist();
    if (watchCount) watchCount.textContent = String(items.length);

    const savedSlugs = new Set(items.map((item) => item.slug));
    document.querySelectorAll("[data-save-btn]").forEach((saveButton) => {
      const isSaved = savedSlugs.has(saveButton.getAttribute("data-save-btn"));
      saveButton.setAttribute("aria-pressed", String(isSaved));
      saveButton.classList.toggle("is-saved", isSaved);
    });

    if (!watchList || !watchEmpty) return;
    watchList.textContent = "";
    watchEmpty.hidden = items.length > 0;

    items.forEach((item) => {
      const row = document.createElement("li");
      row.className = "watchlist__item";

      const link = document.createElement("a");
      link.href = item.url;
      link.textContent = `${item.title} (${item.price})`;

      const removeButton = document.createElement("button");
      removeButton.type = "button";
      removeButton.className = "link-btn";
      removeButton.textContent = "Remove";
      removeButton.addEventListener("click", () => {
        saveWatchlist(loadWatchlist().filter((entry) => entry.slug !== item.slug));
        renderWatchlist();
      });

      row.appendChild(link);
      row.appendChild(removeButton);
      watchList.appendChild(row);
    });
  };

  document.querySelectorAll("[data-save-btn]").forEach((saveButton) => {
    saveButton.addEventListener("click", () => {
      const card = saveButton.closest("[data-listing-card]");
      if (!card) return;

      const slug = card.getAttribute("data-slug");
      let items = loadWatchlist();
      if (items.some((entry) => entry.slug === slug)) {
        items = items.filter((entry) => entry.slug !== slug);
      } else {
        const priceDollars = parseInt(card.getAttribute("data-price") || "0", 10);
        items.push({
          slug,
          title: card.getAttribute("data-title") || slug,
          price: priceDollars === 0 ? "FREE" : `$${priceDollars}`,
          url: card.getAttribute("data-url") || "#",
        });
      }
      saveWatchlist(items);
      renderWatchlist();
    });
  });

  if (watchToggle && watchPanel) {
    watchToggle.addEventListener("click", () => {
      const isOpen = !watchPanel.hidden;
      watchPanel.hidden = isOpen;
      watchToggle.setAttribute("aria-expanded", String(!isOpen));
    });
  }

  if (watchClose && watchPanel && watchToggle) {
    watchClose.addEventListener("click", () => {
      watchPanel.hidden = true;
      watchToggle.setAttribute("aria-expanded", "false");
    });
  }

  watchClear?.addEventListener("click", () => {
    saveWatchlist([]);
    renderWatchlist();
  });

  renderWatchlist();

  // --- Copy listing ID on detail page ---
  const copyIdButton = document.querySelector("[data-copy-id]");
  copyIdButton?.addEventListener("click", () => {
    const listingId = copyIdButton.getAttribute("data-copy-id") || "";
    const labelSpan = copyIdButton.querySelector("span");
    if (!navigator.clipboard?.writeText) return;

    navigator.clipboard.writeText(listingId).then(() => {
      if (labelSpan) {
        const previousLabel = labelSpan.textContent;
        labelSpan.textContent = "Copied ID";
        setTimeout(() => { labelSpan.textContent = previousLabel; }, COPY_RESET_MS);
      }
    }).catch(() => {});
  });

  // --- Home-page filter and sort bar ---
  const filterBar = document.querySelector("[data-filter-bar]");
  const grid = document.querySelector("[data-listing-grid]");
  if (!filterBar || !grid) return;

  const categorySelect = filterBar.querySelector("[data-filter-category]");
  const neighborhoodSelect = filterBar.querySelector("[data-filter-neighborhood]");
  const sortSelect = filterBar.querySelector("[data-filter-sort]");
  const freeCheckbox = filterBar.querySelector("[data-filter-free]");
  const countEl = filterBar.querySelector("[data-filter-count]");
  const emptyEl = document.querySelector("[data-empty-state]");
  const resetButton = document.querySelector("[data-filter-reset]");

  const applyFilters = () => {
    const category = categorySelect ? categorySelect.value : "";
    const neighborhood = neighborhoodSelect ? neighborhoodSelect.value : "";
    const sortMode = sortSelect ? sortSelect.value : "newest";
    const freeOnly = Boolean(freeCheckbox?.checked);
    const cards = Array.from(grid.querySelectorAll("[data-listing-card]"));

    cards.sort((first, second) => {
      if (sortMode === "price-asc") return Number(first.getAttribute("data-price")) - Number(second.getAttribute("data-price"));
      if (sortMode === "price-desc") return Number(second.getAttribute("data-price")) - Number(first.getAttribute("data-price"));
      return String(second.getAttribute("data-date")).localeCompare(String(first.getAttribute("data-date")));
    });

    let visibleCount = 0;
    cards.forEach((card) => {
      const matchesCategory = !category || card.getAttribute("data-category") === category;
      const matchesNeighborhood = !neighborhood || card.getAttribute("data-neighborhood") === neighborhood;
      const matchesFree = !freeOnly || card.getAttribute("data-free") === "true";
      const shouldShow = matchesCategory && matchesNeighborhood && matchesFree;
      card.hidden = !shouldShow;
      if (shouldShow) visibleCount++;
      grid.appendChild(card);
    });

    if (countEl) countEl.textContent = `${visibleCount} shown`;
    if (emptyEl) emptyEl.hidden = visibleCount > 0;
  };

  [categorySelect, neighborhoodSelect, sortSelect, freeCheckbox].forEach((control) => {
    control?.addEventListener("change", applyFilters);
  });

  resetButton?.addEventListener("click", () => {
    if (categorySelect) categorySelect.value = "";
    if (neighborhoodSelect) neighborhoodSelect.value = "";
    if (sortSelect) sortSelect.value = "newest";
    if (freeCheckbox) freeCheckbox.checked = false;
    applyFilters();
  });
})();
