/*
 * Bevel.Portfolio: progressive-enhancement studio email copy, multi-facet artwork filtering, and <dialog> lightbox.
 * Hooks: [data-copy-email], [data-works-grid], [data-filter-medium], [data-filter-avail], [data-lightbox-open], #gallery-lightbox.
 * Without JavaScript, every artwork links directly to its dedicated detail page.
 */
(() => {
  "use strict";

  const COPY_RESET_MS = 2000;

  // --- Copy studio email button ---
  document.querySelectorAll("[data-copy-email]").forEach((copyButton) => {
    copyButton.addEventListener("click", () => {
      const email = copyButton.getAttribute("data-copy-email");
      const statusEl = copyButton.closest(".inquire-card")?.querySelector("[data-copy-status]") ?? null;
      const labelEl = copyButton.querySelector("[data-copy-label]");
      if (!email) return;

      const defaultLabel = labelEl ? labelEl.textContent : "Copy email";
      const report = (message, buttonText) => {
        if (labelEl) {
          labelEl.textContent = buttonText;
          setTimeout(() => { labelEl.textContent = defaultLabel; }, COPY_RESET_MS);
        }
        if (statusEl) statusEl.textContent = message;
      };

      if (navigator.clipboard?.writeText) {
        navigator.clipboard.writeText(email)
          .then(() => report("Email address copied to clipboard.", "Copied"))
          .catch(() => report(`Copy manually: ${email}`, "Select email"));
      } else {
        report(`Copy manually: ${email}`, "Select email");
      }
    });
  });

  // --- Multi-facet filter chips on /works ---
  const grid = document.querySelector("[data-works-grid]");
  const statusEl = document.querySelector("[data-filter-status]");
  const emptyEl = document.querySelector("[data-filter-empty]");
  let mediumFilter = "all";
  let availabilityFilter = "all";

  const syncPressedGroup = (selector, isPressed) => {
    document.querySelectorAll(selector).forEach((button) => {
      button.setAttribute("aria-pressed", String(isPressed(button)));
    });
  };

  const applyFilters = () => {
    if (!grid) return;
    const cards = Array.from(grid.querySelectorAll(".work-card"));
    let visibleCount = 0;

    cards.forEach((card) => {
      const matchesMedium = mediumFilter === "all" || card.getAttribute("data-medium") === mediumFilter;
      const matchesAvailability = availabilityFilter === "all" || card.getAttribute("data-available") === availabilityFilter;
      const shouldShow = matchesMedium && matchesAvailability;
      card.hidden = !shouldShow;
      if (shouldShow) visibleCount++;
    });

    if (statusEl) {
      statusEl.textContent = `${visibleCount} ${visibleCount === 1 ? "work shown" : "works shown"}`;
    }
    if (emptyEl) emptyEl.hidden = visibleCount !== 0;
  };

  document.querySelectorAll("[data-filter-medium]").forEach((button) => {
    button.addEventListener("click", () => {
      mediumFilter = button.getAttribute("data-filter-medium") || "all";
      syncPressedGroup("[data-filter-medium]", (candidate) => candidate === button);
      applyFilters();
    });
  });

  document.querySelectorAll("[data-filter-avail]").forEach((button) => {
    button.addEventListener("click", () => {
      availabilityFilter = button.getAttribute("data-filter-avail") || "all";
      syncPressedGroup("[data-filter-avail]", (candidate) => candidate === button);
      applyFilters();
    });
  });

  document.querySelectorAll("[data-filter-reset]").forEach((button) => {
    button.addEventListener("click", () => {
      mediumFilter = "all";
      availabilityFilter = "all";
      syncPressedGroup("[data-filter-medium]", (candidate) => candidate.getAttribute("data-filter-medium") === "all");
      syncPressedGroup("[data-filter-avail]", (candidate) => candidate.getAttribute("data-filter-avail") === "all");
      applyFilters();
    });
  });

  // --- Native <dialog> lightbox viewer ---
  const dialog = document.getElementById("gallery-lightbox");
  if (!dialog || typeof dialog.showModal !== "function") return;

  const imageEl = dialog.querySelector("[data-lb-img]");
  const titleEl = dialog.querySelector("[data-lb-title]");
  const metaEl = dialog.querySelector("[data-lb-meta]");
  const linkEl = dialog.querySelector("[data-lb-link]");
  let lastTrigger = null;
  let currentIndex = 0;

  const getVisibleCards = () =>
    Array.from(document.querySelectorAll(".work-card")).filter((card) => !card.hidden);

  const showSlide = (index) => {
    const cards = getVisibleCards();
    if (cards.length === 0) return;

    currentIndex = (index + cards.length) % cards.length;
    const card = cards[currentIndex];
    imageEl.src = card.getAttribute("data-lightbox-src") || "";
    imageEl.alt = card.getAttribute("data-lightbox-title") || "";
    titleEl.textContent = card.getAttribute("data-lightbox-title") || "";
    metaEl.textContent = card.getAttribute("data-lightbox-meta") || "";
    linkEl.href = card.getAttribute("data-lightbox-url") || "#";
  };

  document.addEventListener("click", (event) => {
    const trigger = event.target.closest("[data-lightbox-open]");
    if (!trigger) return;
    const card = trigger.closest(".work-card");
    if (!card) return;
    const index = getVisibleCards().indexOf(card);
    if (index < 0) return;

    lastTrigger = trigger;
    showSlide(index);
    dialog.showModal();
  });

  dialog.querySelector("[data-lb-close]")?.addEventListener("click", () => dialog.close());
  dialog.querySelector("[data-lb-prev]")?.addEventListener("click", () => showSlide(currentIndex - 1));
  dialog.querySelector("[data-lb-next]")?.addEventListener("click", () => showSlide(currentIndex + 1));
  dialog.addEventListener("click", (event) => {
    if (event.target === dialog) dialog.close();
  });
  dialog.addEventListener("keydown", (event) => {
    if (event.key === "ArrowLeft") {
      event.preventDefault();
      showSlide(currentIndex - 1);
    } else if (event.key === "ArrowRight") {
      event.preventDefault();
      showSlide(currentIndex + 1);
    }
  });
  dialog.addEventListener("close", () => {
    lastTrigger?.focus();
  });
})();
