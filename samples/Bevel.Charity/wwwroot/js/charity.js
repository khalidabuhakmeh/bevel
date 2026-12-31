/*
 * Bevel.Charity: progressive-enhancement EIN copy button and interactive donation impact estimator.
 * Hooks: [data-copy-ein], [data-impact-calc], [data-amount], [data-custom-amount], [data-readout-*], [data-give-link].
 * Without JavaScript, the preset $50 impact summary and pledge email link remain usable.
 */
(() => {
  "use strict";

  const COPY_RESET_MS = 1800;
  const MIN_GIFT_DOLLARS = 5;
  const DEFAULT_GIFT_DOLLARS = 50;
  const DOLLARS_PER_SEEDLING = 5;
  const DOLLARS_PER_BANK_FOOT = 2;

  // --- Copy federal EIN button ---
  const copyEinButton = document.querySelector("[data-copy-ein]");
  copyEinButton?.addEventListener("click", () => {
    const ein = copyEinButton.getAttribute("data-copy-ein") || "";
    const labelSpan = copyEinButton.querySelector("span");
    if (!navigator.clipboard?.writeText) return;

    navigator.clipboard.writeText(ein).then(() => {
      if (labelSpan) {
        labelSpan.textContent = "Copied";
        setTimeout(() => { labelSpan.textContent = "Copy"; }, COPY_RESET_MS);
      }
    }).catch(() => {});
  });

  // --- Donation impact estimator ---
  const calculator = document.querySelector("[data-impact-calc]");
  if (!calculator) return;

  const presetButtons = calculator.querySelectorAll("[data-amount]");
  const customInput = calculator.querySelector("[data-custom-amount]");
  const amountOutput = calculator.querySelector("[data-readout-amount]");
  const descriptionOutput = calculator.querySelector("[data-readout-line]");
  const statsOutput = calculator.querySelector("[data-readout-stats]");
  const giveLink = calculator.querySelector("[data-give-link]");

  const renderImpact = (rawAmount, presetDescription) => {
    const parsedAmount = parseInt(rawAmount, 10) || DEFAULT_GIFT_DOLLARS;
    const dollars = Math.max(MIN_GIFT_DOLLARS, parsedAmount);
    const seedlings = Math.max(1, Math.round(dollars / DOLLARS_PER_SEEDLING));
    const bankFeet = Math.max(2, Math.round(dollars / DOLLARS_PER_BANK_FOOT));

    if (amountOutput) amountOutput.textContent = `$${dollars.toLocaleString("en-US")}`;
    if (descriptionOutput) {
      descriptionOutput.textContent = presetDescription
        || `Plants roughly ${seedlings} native seedlings or supports ${bankFeet} linear feet of shaded creek bank.`;
    }
    if (statsOutput) statsOutput.textContent = `≈ ${seedlings} seedlings · ${bankFeet} ft bank`;
    if (giveLink) {
      const mailtoBase = giveLink.getAttribute("href").split("?")[0];
      giveLink.setAttribute("href", `${mailtoBase}?subject=${encodeURIComponent(`Donation pledge ($${dollars})`)}`);
    }

    presetButtons.forEach((button) => {
      const isSelected = parseInt(button.getAttribute("data-amount"), 10) === dollars;
      button.classList.toggle("is-active", isSelected);
      button.setAttribute("aria-pressed", String(isSelected));
    });
  };

  presetButtons.forEach((button) => {
    button.addEventListener("click", () => {
      const amount = button.getAttribute("data-amount");
      if (customInput) customInput.value = amount;
      renderImpact(amount, button.getAttribute("data-line"));
    });
  });

  customInput?.addEventListener("input", () => {
    renderImpact(customInput.value, null);
  });
})();
