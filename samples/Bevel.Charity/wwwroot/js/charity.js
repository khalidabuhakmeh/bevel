(function () {
  var copyEin = document.querySelector("[data-copy-ein]");
  if (copyEin) {
    copyEin.addEventListener("click", function () {
      var val = copyEin.getAttribute("data-copy-ein") || "";
      var span = copyEin.querySelector("span");
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(val).then(function () {
          if (span) {
            span.textContent = "Copied";
            setTimeout(function () { span.textContent = "Copy"; }, 1800);
          }
        }).catch(function () {});
      }
    });
  }

  var calc = document.querySelector("[data-impact-calc]");
  if (!calc) return;
  var buttons = calc.querySelectorAll("[data-amount]");
  var input = calc.querySelector("[data-custom-amount]");
  var outAmt = calc.querySelector("[data-readout-amount]");
  var outLine = calc.querySelector("[data-readout-line]");
  var outStats = calc.querySelector("[data-readout-stats]");
  var giveLink = calc.querySelector("[data-give-link]");

  function render(amount, customLine) {
    var clean = Math.max(5, parseInt(amount, 10) || 50);
    var seedlings = Math.max(1, Math.round(clean / 5));
    var feet = Math.max(2, Math.round(clean / 2));
    if (outAmt) outAmt.textContent = "$" + clean.toLocaleString("en-US");
    if (outLine) {
      outLine.textContent = customLine || ("Plants roughly " + seedlings + " native seedlings or supports " + feet + " linear feet of shaded creek bank.");
    }
    if (outStats) outStats.textContent = "≈ " + seedlings + " seedlings · " + feet + " ft bank";
    if (giveLink) {
      var base = giveLink.getAttribute("href").split("?")[0];
      giveLink.setAttribute("href", base + "?subject=" + encodeURIComponent("Donation pledge ($" + clean + ")"));
    }
    buttons.forEach(function (btn) {
      var match = parseInt(btn.getAttribute("data-amount"), 10) === clean;
      btn.classList.toggle("is-active", match);
      btn.setAttribute("aria-pressed", match ? "true" : "false");
    });
  }

  buttons.forEach(function (btn) {
    btn.addEventListener("click", function () {
      var amt = btn.getAttribute("data-amount");
      if (input) input.value = amt;
      render(amt, btn.getAttribute("data-line"));
    });
  });
  if (input) {
    input.addEventListener("input", function () {
      render(input.value, null);
    });
  }
})();
