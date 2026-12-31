/*
 * Bevel.Fundraiser: progressive-enhancement share link copy, reward-tier pledge banner, and backer filter.
 * Hooks: [data-share-btn], [data-tier-card], [data-select-tier], [data-pledge-banner], [data-backer-filter], [data-backer-amount].
 * Without JavaScript, reward tiers, campaign progress, and the full backer ledger remain visible.
 */
(() => {
  "use strict";

  const COPY_RESET_MS = 1800;

  // --- Copy campaign link button ---
  const shareButton = document.querySelector("[data-share-btn]");
  shareButton?.addEventListener("click", () => {
    const shareUrl = shareButton.getAttribute("data-share-url") || window.location.href;
    const labelEl = shareButton.querySelector("[data-share-label]");
    if (!navigator.clipboard?.writeText) return;

    navigator.clipboard.writeText(shareUrl).then(() => {
      if (labelEl) {
        labelEl.textContent = "Copied";
        setTimeout(() => { labelEl.textContent = "Copy link"; }, COPY_RESET_MS);
      }
    }).catch(() => {});
  });

  // --- Reward tier selection and pledge email banner ---
  const pledgeBanner = document.querySelector("[data-pledge-banner]");
  const tierCards = document.querySelectorAll("[data-tier-card]");

  tierCards.forEach((tierCard) => {
    const selectButton = tierCard.querySelector("[data-select-tier]");
    if (!selectButton) return;

    selectButton.addEventListener("click", () => {
      tierCards.forEach((card) => card.classList.remove("is-selected"));
      tierCard.classList.add("is-selected");

      const tierTitle = tierCard.getAttribute("data-tier-title") || "";
      const tierAmount = tierCard.getAttribute("data-tier-amount") || "";
      if (!pledgeBanner) return;

      pledgeBanner.hidden = false;
      const titleEl = pledgeBanner.querySelector("[data-pledge-title]");
      const amountEl = pledgeBanner.querySelector("[data-pledge-amount]");
      const ctaLink = pledgeBanner.querySelector("[data-pledge-cta]");
      if (titleEl) titleEl.textContent = `Selected: ${tierTitle}`;
      if (amountEl) amountEl.textContent = tierAmount;
      if (ctaLink) {
        const mailtoBase = ctaLink.getAttribute("href").split("?")[0];
        const subject = `Pledge reservation: ${tierTitle} (${tierAmount})`;
        ctaLink.setAttribute("href", `${mailtoBase}?subject=${encodeURIComponent(subject)}`);
      }
    });
  });

  // --- Backer pledge amount filter ---
  const filterButtons = document.querySelectorAll("[data-backer-filter]");
  const backerItems = document.querySelectorAll("[data-backer-amount]");

  filterButtons.forEach((filterButton) => {
    filterButton.addEventListener("click", () => {
      const filterValue = filterButton.getAttribute("data-backer-filter");
      const minimumDollars = filterValue === "all" ? 0 : parseInt(filterValue, 10) || 0;

      filterButtons.forEach((button) => {
        button.classList.toggle("is-active", button === filterButton);
      });
      backerItems.forEach((item) => {
        const pledgeDollars = parseInt(item.getAttribute("data-backer-amount") || "0", 10);
        item.hidden = pledgeDollars < minimumDollars;
      });
    });
  });
})();
