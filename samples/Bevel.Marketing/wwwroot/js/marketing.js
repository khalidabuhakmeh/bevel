(function () {
  var copyBtn = document.querySelector("[data-copy-btn]");
  if (copyBtn) {
    copyBtn.addEventListener("click", function () {
      var text = copyBtn.getAttribute("data-copy-text") || "";
      var label = copyBtn.querySelector("[data-copy-label]");
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(text).then(function () {
          if (label) {
            label.textContent = "Copied";
            setTimeout(function () { label.textContent = "Copy"; }, 1800);
          }
        }).catch(function () {});
      }
    });
  }

  var controls = document.querySelector("[data-billing-controls]");
  if (!controls) return;
  var buttons = controls.querySelectorAll("[data-interval]");
  var seatInput = controls.querySelector("[data-seats-input]");
  var interval = "monthly";

  function update() {
    var seats = Math.max(1, Math.min(100, parseInt(seatInput ? seatInput.value : "5", 10) || 5));
    if (seatInput) seatInput.value = String(seats);
    document.querySelectorAll("[data-plan]").forEach(function (card) {
      var price = parseInt(card.getAttribute(interval === "annual" ? "data-annual" : "data-monthly") || "0", 10);
      var priceEl = card.querySelector("[data-plan-price]");
      if (priceEl) priceEl.textContent = "$" + price;
      var estEl = card.querySelector("[data-seat-estimate]");
      if (estEl && card.getAttribute("data-per-seat") === "true") {
        estEl.textContent = "$" + (price * seats).toLocaleString("en-US") + "/mo for " + seats + (seats === 1 ? " seat" : " seats");
      }
    });
    buttons.forEach(function (btn) {
      var active = btn.getAttribute("data-interval") === interval;
      btn.classList.toggle("is-active", active);
      btn.setAttribute("aria-pressed", active ? "true" : "false");
    });
  }

  buttons.forEach(function (btn) {
    btn.addEventListener("click", function () {
      interval = btn.getAttribute("data-interval") || "monthly";
      update();
    });
  });

  if (seatInput) {
    seatInput.addEventListener("input", update);
  }
  update();
})();
