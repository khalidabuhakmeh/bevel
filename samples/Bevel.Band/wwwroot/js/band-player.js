/*
 * Bevel.Band: progressive-enhancement audio preview deck and press-bio copy helper.
 * Hooks: [data-preview-deck], [data-deck-controls], [data-deck-toggle], [data-deck-progress], [data-deck-time], [data-copy-text].
 * If JavaScript is disabled, the native <audio controls> element remains visible and functional.
 */
(() => {
  "use strict";

  const COPY_RESET_MS = 2000;

  const formatTime = (seconds) => {
    if (!Number.isFinite(seconds)) return "0:00";
    const minutes = Math.floor(seconds / 60);
    const remainder = Math.floor(seconds % 60);
    return `${minutes}:${String(remainder).padStart(2, "0")}`;
  };

  // --- Audio preview deck ---
  document.querySelectorAll("[data-preview-deck]").forEach((deck) => {
    const audio = deck.querySelector("audio");
    const toggleButton = deck.querySelector("[data-deck-toggle]");
    const progressBar = deck.querySelector("[data-deck-progress]");
    const timeEl = deck.querySelector("[data-deck-time]");
    if (!audio || !toggleButton) return;

    audio.controls = false;
    const controls = deck.querySelector("[data-deck-controls]");
    if (controls) controls.hidden = false;

    toggleButton.addEventListener("click", () => {
      if (audio.paused) audio.play();
      else audio.pause();
    });

    audio.addEventListener("play", () => {
      deck.classList.add("is-playing");
      toggleButton.setAttribute("aria-pressed", "true");
      toggleButton.setAttribute("aria-label", "Pause preview");
    });

    audio.addEventListener("pause", () => {
      deck.classList.remove("is-playing");
      toggleButton.setAttribute("aria-pressed", "false");
      toggleButton.setAttribute("aria-label", "Play preview");
    });

    audio.addEventListener("timeupdate", () => {
      if (progressBar && audio.duration) {
        progressBar.value = String((audio.currentTime / audio.duration) * 100);
      }
      if (timeEl) {
        timeEl.textContent = `${formatTime(audio.currentTime)} / ${formatTime(audio.duration)}`;
      }
    });

    progressBar?.addEventListener("input", () => {
      if (audio.duration) {
        audio.currentTime = (Number(progressBar.value) / 100) * audio.duration;
      }
    });
  });

  // --- Copy short bio / text buttons ---
  document.querySelectorAll("[data-copy-text]").forEach((copyButton) => {
    copyButton.addEventListener("click", () => {
      const value = copyButton.getAttribute("data-copy-text");
      const statusEl = copyButton.parentElement?.querySelector("[data-copy-status]") ?? null;
      const labelEl = copyButton.querySelector("[data-copy-label]");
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
          .then(() => report("Copied to clipboard.", "Copied"))
          .catch(() => report("Unable to copy automatically.", "Select text"));
      }
    });
  });
})();
