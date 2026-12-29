(function () {
  var STORAGE_KEY = "pdx-exchange-watchlist-v1";

  function loadWatch() {
    try {
      var raw = localStorage.getItem(STORAGE_KEY);
      var parsed = raw ? JSON.parse(raw) : [];
      return Array.isArray(parsed) ? parsed : [];
    } catch (e) {
      return [];
    }
  }

  function saveWatch(items) {
    try { localStorage.setItem(STORAGE_KEY, JSON.stringify(items)); } catch (e) {}
  }

  var watchPanel = document.getElementById("watchlist-panel");
  var watchToggle = document.querySelector("[data-watch-toggle]");
  var watchClose = document.querySelector("[data-watch-close]");
  var watchClear = document.querySelector("[data-watch-clear]");
  var watchCount = document.querySelector("[data-watch-count]");
  var watchList = document.querySelector("[data-watch-list]");
  var watchEmpty = document.querySelector("[data-watch-empty]");

  function renderWatch() {
    var items = loadWatch();
    if (watchCount) watchCount.textContent = String(items.length);
    var savedSlugs = {};
    items.forEach(function (x) { savedSlugs[x.slug] = true; });

    document.querySelectorAll("[data-save-btn]").forEach(function (btn) {
      var slug = btn.getAttribute("data-save-btn");
      var saved = !!savedSlugs[slug];
      btn.setAttribute("aria-pressed", saved ? "true" : "false");
      btn.classList.toggle("is-saved", saved);
    });

    if (!watchList || !watchEmpty) return;
    watchList.innerHTML = "";
    watchEmpty.hidden = items.length > 0;
    items.forEach(function (item) {
      var li = document.createElement("li");
      li.className = "watchlist__item";
      var link = document.createElement("a");
      link.href = item.url;
      link.textContent = item.title + " (" + item.price + ")";
      var rm = document.createElement("button");
      rm.type = "button";
      rm.className = "link-btn";
      rm.textContent = "Remove";
      rm.addEventListener("click", function () {
        saveWatch(loadWatch().filter(function (x) { return x.slug !== item.slug; }));
        renderWatch();
      });
      li.appendChild(link);
      li.appendChild(rm);
      watchList.appendChild(li);
    });
  }

  document.querySelectorAll("[data-save-btn]").forEach(function (btn) {
    btn.addEventListener("click", function () {
      var card = btn.closest("[data-listing-card]");
      if (!card) return;
      var slug = card.getAttribute("data-slug");
      var items = loadWatch();
      var exists = items.some(function (x) { return x.slug === slug; });
      if (exists) {
        items = items.filter(function (x) { return x.slug !== slug; });
      } else {
        var priceVal = parseInt(card.getAttribute("data-price") || "0", 10);
        items.push({
          slug: slug,
          title: card.getAttribute("data-title") || slug,
          price: priceVal === 0 ? "FREE" : "$" + priceVal,
          url: card.getAttribute("data-url") || "#"
        });
      }
      saveWatch(items);
      renderWatch();
    });
  });

  if (watchToggle && watchPanel) {
    watchToggle.addEventListener("click", function () {
      var open = !watchPanel.hidden;
      watchPanel.hidden = open;
      watchToggle.setAttribute("aria-expanded", open ? "false" : "true");
    });
  }
  if (watchClose && watchPanel && watchToggle) {
    watchClose.addEventListener("click", function () {
      watchPanel.hidden = true;
      watchToggle.setAttribute("aria-expanded", "false");
    });
  }
  if (watchClear) {
    watchClear.addEventListener("click", function () {
      saveWatch([]);
      renderWatch();
    });
  }
  renderWatch();

  // Copy listing ID on detail page
  var copyId = document.querySelector("[data-copy-id]");
  if (copyId) {
    copyId.addEventListener("click", function () {
      var id = copyId.getAttribute("data-copy-id") || "";
      var span = copyId.querySelector("span");
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(id).then(function () {
          if (span) {
            var prev = span.textContent;
            span.textContent = "Copied ID";
            setTimeout(function () { span.textContent = prev; }, 1600);
          }
        }).catch(function () {});
      }
    });
  }

  // Filter & sort grid on home page
  var bar = document.querySelector("[data-filter-bar]");
  var grid = document.querySelector("[data-listing-grid]");
  if (!bar || !grid) return;

  var catSel = bar.querySelector("[data-filter-category]");
  var hoodSel = bar.querySelector("[data-filter-neighborhood]");
  var sortSel = bar.querySelector("[data-filter-sort]");
  var freeChk = bar.querySelector("[data-filter-free]");
  var countEl = bar.querySelector("[data-filter-count]");
  var emptyEl = document.querySelector("[data-empty-state]");
  var resetBtn = document.querySelector("[data-filter-reset]");

  function apply() {
    var cat = catSel ? catSel.value : "";
    var hood = hoodSel ? hoodSel.value : "";
    var sort = sortSel ? sortSel.value : "newest";
    var freeOnly = !!(freeChk && freeChk.checked);
    var cards = Array.prototype.slice.call(grid.querySelectorAll("[data-listing-card]"));

    cards.sort(function (a, b) {
      if (sort === "price-asc") return Number(a.getAttribute("data-price")) - Number(b.getAttribute("data-price"));
      if (sort === "price-desc") return Number(b.getAttribute("data-price")) - Number(a.getAttribute("data-price"));
      return String(b.getAttribute("data-date")).localeCompare(String(a.getAttribute("data-date")));
    });

    var shown = 0;
    cards.forEach(function (card) {
      var okCat = !cat || card.getAttribute("data-category") === cat;
      var okHood = !hood || card.getAttribute("data-neighborhood") === hood;
      var okFree = !freeOnly || card.getAttribute("data-free") === "true";
      var show = okCat && okHood && okFree;
      card.hidden = !show;
      if (show) shown++;
      grid.appendChild(card);
    });

    if (countEl) countEl.textContent = shown + " shown";
    if (emptyEl) emptyEl.hidden = shown > 0;
  }

  [catSel, hoodSel, sortSel, freeChk].forEach(function (el) {
    if (el) el.addEventListener("change", apply);
  });
  if (resetBtn) {
    resetBtn.addEventListener("click", function () {
      if (catSel) catSel.value = "";
      if (hoodSel) hoodSel.value = "";
      if (sortSel) sortSel.value = "newest";
      if (freeChk) freeChk.checked = false;
      apply();
    });
  }
})();
