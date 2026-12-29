(function () {
  var shareBtn = document.querySelector("[data-share-btn]");
  if (shareBtn) {
    shareBtn.addEventListener("click", function () {
      var url = shareBtn.getAttribute("data-share-url") || window.location.href;
      var label = shareBtn.querySelector("[data-share-label]");
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(url).then(function () {
          if (label) {
            label.textContent = "Copied";
            setTimeout(function () { label.textContent = "Copy link"; }, 1800);
          }
        }).catch(function () {});
      }
    });
  }

  var banner = document.querySelector("[data-pledge-banner]");
  var cards = document.querySelectorAll("[data-tier-card]");
  cards.forEach(function (card) {
    var btn = card.querySelector("[data-select-tier]");
    if (!btn) return;
    btn.addEventListener("click", function () {
      cards.forEach(function (c) { c.classList.remove("is-selected"); });
      card.classList.add("is-selected");
      var title = card.getAttribute("data-tier-title") || "";
      var amount = card.getAttribute("data-tier-amount") || "";
      if (banner) {
        banner.hidden = false;
        var tEl = banner.querySelector("[data-pledge-title]");
        var aEl = banner.querySelector("[data-pledge-amount]");
        var cta = banner.querySelector("[data-pledge-cta]");
        if (tEl) tEl.textContent = "Selected: " + title;
        if (aEl) aEl.textContent = amount;
        if (cta) {
          var mail = cta.getAttribute("href").split("?")[0];
          cta.setAttribute("href", mail + "?subject=" + encodeURIComponent("Pledge reservation: " + title + " (" + amount + ")"));
        }
      }
    });
  });

  var filterBtns = document.querySelectorAll("[data-backer-filter]");
  var items = document.querySelectorAll("[data-backer-amount]");
  filterBtns.forEach(function (btn) {
    btn.addEventListener("click", function () {
      var val = btn.getAttribute("data-backer-filter");
      var min = val === "all" ? 0 : parseInt(val, 10) || 0;
      filterBtns.forEach(function (b) { b.classList.toggle("is-active", b === btn); });
      items.forEach(function (item) {
        var amt = parseInt(item.getAttribute("data-backer-amount") || "0", 10);
        item.hidden = amt < min;
      });
    });
  });
})();
