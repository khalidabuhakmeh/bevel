/*
 * Bevel.Marketing: progressive-enhancement install-command copy button and billing/seat pricing estimator.
 * Hooks: [data-copy-btn], [data-copy-text], [data-billing-controls], [data-interval], [data-seats-input], [data-plan].
 * Without JavaScript, the install command and monthly tier prices remain readable as static text.
 */
(() => {
  "use strict";

  const COPY_RESET_MS = 1800;
  const MIN_SEATS = 1;
  const MAX_SEATS = 100;
  const DEFAULT_SEATS = 5;

  // --- Install command copy button ---
  const copyButton = document.querySelector("[data-copy-btn]");
  copyButton?.addEventListener("click", () => {
    const command = copyButton.getAttribute("data-copy-text") || "";
    const labelEl = copyButton.querySelector("[data-copy-label]");
    if (!navigator.clipboard?.writeText) return;

    navigator.clipboard.writeText(command).then(() => {
      if (labelEl) {
        labelEl.textContent = "Copied";
        setTimeout(() => { labelEl.textContent = "Copy"; }, COPY_RESET_MS);
      }
    }).catch(() => {});
  });

  // --- Billing interval toggle and seat estimator ---
  const controls = document.querySelector("[data-billing-controls]");
  if (!controls) return;

  const intervalButtons = controls.querySelectorAll("[data-interval]");
  const seatInput = controls.querySelector("[data-seats-input]");
  let interval = "monthly";

  const updatePricing = () => {
    const rawSeats = parseInt(seatInput ? seatInput.value : String(DEFAULT_SEATS), 10) || DEFAULT_SEATS;
    const seats = Math.max(MIN_SEATS, Math.min(MAX_SEATS, rawSeats));
    if (seatInput) seatInput.value = String(seats);

    document.querySelectorAll("[data-plan]").forEach((planCard) => {
      const priceAttr = interval === "annual" ? "data-annual" : "data-monthly";
      const unitPrice = parseInt(planCard.getAttribute(priceAttr) || "0", 10);
      const priceEl = planCard.querySelector("[data-plan-price]");
      if (priceEl) priceEl.textContent = `$${unitPrice}`;

      const estimateEl = planCard.querySelector("[data-seat-estimate]");
      if (estimateEl && planCard.getAttribute("data-per-seat") === "true") {
        const seatLabel = seats === 1 ? "seat" : "seats";
        estimateEl.textContent = `$${(unitPrice * seats).toLocaleString("en-US")}/mo for ${seats} ${seatLabel}`;
      }
    });

    intervalButtons.forEach((button) => {
      const isActive = button.getAttribute("data-interval") === interval;
      button.classList.toggle("is-active", isActive);
      button.setAttribute("aria-pressed", String(isActive));
    });
  };

  intervalButtons.forEach((button) => {
    button.addEventListener("click", () => {
      interval = button.getAttribute("data-interval") || "monthly";
      updatePricing();
    });
  });

  seatInput?.addEventListener("input", updatePricing);
  updatePricing();
})();
