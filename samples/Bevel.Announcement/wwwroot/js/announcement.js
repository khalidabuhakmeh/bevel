/*
 * Bevel.Announcement: progressive-enhancement copy buttons for hotel block codes and RSVP email.
 * Hooks: [data-copy-value], [data-copy-label], [data-copy-scope], [data-copy-status].
 * Without JavaScript, codes and email addresses remain visible as plain selectable text.
 */
(() => {
  "use strict";

  const COPY_RESET_MS = 2000;

  document.querySelectorAll("[data-copy-value]").forEach((copyButton) => {
    copyButton.addEventListener("click", () => {
      const value = copyButton.getAttribute("data-copy-value");
      const labelEl = copyButton.querySelector("[data-copy-label]");
      const statusEl = copyButton.closest("[data-copy-scope]")?.querySelector("[data-copy-status]") ?? null;
      if (!value) return;

      const defaultLabel = labelEl ? labelEl.textContent : "Copy";
      const report = (message, buttonText) => {
        if (labelEl) {
          labelEl.textContent = buttonText;
          setTimeout(() => { labelEl.textContent = defaultLabel; }, COPY_RESET_MS);
        }
        if (statusEl) statusEl.textContent = message;
      };

      if (navigator.clipboard?.writeText) {
        navigator.clipboard.writeText(value)
          .then(() => report(`Copied ${value} to clipboard.`, "Copied"))
          .catch(() => report(`Copy manually: ${value}`, "Select text"));
      } else {
        report(`Copy manually: ${value}`, "Select text");
      }
    });
  });
})();
