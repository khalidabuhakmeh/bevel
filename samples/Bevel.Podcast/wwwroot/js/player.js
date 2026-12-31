/*
 * Bevel.Podcast: progressive-enhancement audio player, chapter jumps, and RSS copy helper.
 * Hooks: [data-player], [data-player-ui], [data-action], [data-seek], [data-jump-seconds], [data-copy-rss].
 * If JavaScript is disabled, the native <audio controls> element remains visible and functional.
 */
(() => {
  "use strict";

  const SKIP_BACK_SECONDS = 15;
  const SKIP_FORWARD_SECONDS = 30;
  const PLAYBACK_RATES = [1, 1.25, 1.5, 2];
  const COPY_RESET_MS = 2000;

  const formatClock = (seconds) => {
    if (!Number.isFinite(seconds) || seconds < 0) return "00:00";
    const wholeSeconds = Math.floor(seconds);
    const minutes = Math.floor(wholeSeconds / 60);
    const remainder = wholeSeconds % 60;
    return `${String(minutes).padStart(2, "0")}:${String(remainder).padStart(2, "0")}`;
  };

  // --- Audio player controls ---
  let primaryAudio = null;
  let primaryStatus = null;
  let defaultStatus = "";

  document.querySelectorAll("[data-player]").forEach((playerRoot) => {
    const audio = playerRoot.querySelector("audio");
    const controls = playerRoot.querySelector("[data-player-ui]");
    if (!audio || !controls) return;

    audio.controls = false;
    controls.hidden = false;

    const playButton = playerRoot.querySelector("[data-action='toggle']");
    const playLabel = playerRoot.querySelector("[data-play-label]");
    const backButton = playerRoot.querySelector("[data-action='back']");
    const forwardButton = playerRoot.querySelector("[data-action='forward']");
    const rateButton = playerRoot.querySelector("[data-action='rate']");
    const seekInput = playerRoot.querySelector("[data-seek]");
    const currentTimeEl = playerRoot.querySelector("[data-time-current]");
    const totalTimeEl = playerRoot.querySelector("[data-time-total]");
    const statusEl = playerRoot.querySelector("[data-player-status]");
    let rateIndex = 0;

    if (!primaryAudio) {
      primaryAudio = audio;
      primaryStatus = statusEl;
      defaultStatus = statusEl ? statusEl.textContent : "";
    }

    const syncPlayState = () => {
      const isPlaying = !audio.paused;
      playerRoot.classList.toggle("is-playing", isPlaying);
      if (playButton) playButton.setAttribute("aria-pressed", String(isPlaying));
      if (playLabel) playLabel.textContent = isPlaying ? "Pause" : "Play";
    };

    playButton?.addEventListener("click", () => {
      if (audio.paused) audio.play().catch(() => {});
      else audio.pause();
    });

    backButton?.addEventListener("click", () => {
      audio.currentTime = Math.max(0, audio.currentTime - SKIP_BACK_SECONDS);
    });

    forwardButton?.addEventListener("click", () => {
      const upperBound = audio.duration || audio.currentTime + SKIP_FORWARD_SECONDS;
      audio.currentTime = Math.min(upperBound, audio.currentTime + SKIP_FORWARD_SECONDS);
    });

    rateButton?.addEventListener("click", () => {
      rateIndex = (rateIndex + 1) % PLAYBACK_RATES.length;
      const nextRate = PLAYBACK_RATES[rateIndex];
      audio.playbackRate = nextRate;
      const rateLabel = `${nextRate}×`;
      rateButton.textContent = rateLabel;
      rateButton.setAttribute("aria-label", `Playback speed: ${rateLabel}`);
      if (statusEl) statusEl.textContent = `Playback speed set to ${rateLabel}.`;
    });

    seekInput?.addEventListener("input", () => {
      if (Number.isFinite(audio.duration) && audio.duration > 0) {
        audio.currentTime = (Number(seekInput.value) / 100) * audio.duration;
      }
    });

    audio.addEventListener("loadedmetadata", () => {
      if (totalTimeEl && Number.isFinite(audio.duration)) {
        totalTimeEl.textContent = formatClock(audio.duration);
      }
    });

    audio.addEventListener("timeupdate", () => {
      if (currentTimeEl) currentTimeEl.textContent = formatClock(audio.currentTime);
      if (seekInput && Number.isFinite(audio.duration) && audio.duration > 0) {
        seekInput.value = String((audio.currentTime / audio.duration) * 100);
      }
    });

    audio.addEventListener("play", syncPlayState);
    audio.addEventListener("pause", syncPlayState);
    audio.addEventListener("ended", syncPlayState);
  });

  // --- Chapter jump buttons ---
  // Bound once outside the player loop so chapters always target the episode's primary player.
  const chapterButtons = Array.from(document.querySelectorAll("[data-jump-seconds]"));
  chapterButtons.forEach((chapterButton) => {
    chapterButton.addEventListener("click", () => {
      if (!primaryAudio) return;

      chapterButtons.forEach((button) => {
        button.classList.remove("is-active");
        button.removeAttribute("aria-current");
      });
      chapterButton.classList.add("is-active");
      chapterButton.setAttribute("aria-current", "true");

      const targetSeconds = Number(chapterButton.getAttribute("data-jump-seconds") || "0");
      const timeLabel = chapterButton.querySelector(".chapter-time");
      const timestamp = timeLabel ? timeLabel.textContent : formatClock(targetSeconds);
      const duration = Number.isFinite(primaryAudio.duration) && primaryAudio.duration > 0 ? primaryAudio.duration : 0;

      if (duration > 0 && targetSeconds >= duration) {
        primaryAudio.currentTime = 0;
        if (primaryStatus) {
          primaryStatus.textContent = `Chapter ${timestamp} selected. Previewing the 4-second offline demo track from the start.`;
        }
      } else {
        primaryAudio.currentTime = targetSeconds;
        if (primaryStatus) primaryStatus.textContent = defaultStatus || `Jumped to chapter ${timestamp}.`;
      }
      primaryAudio.play().catch(() => {});
    });
  });

  // --- Copy RSS URL button ---
  document.querySelectorAll("[data-copy-rss]").forEach((copyButton) => {
    copyButton.addEventListener("click", () => {
      const feedUrl = copyButton.getAttribute("data-copy-rss");
      const labelEl = copyButton.querySelector("[data-copy-label]");
      const statusEl = copyButton.parentElement?.querySelector("[data-copy-status]") ?? null;
      if (!feedUrl) return;

      const defaultLabel = labelEl ? labelEl.textContent : "Copy RSS URL";
      const announce = (message, buttonText) => {
        if (labelEl) {
          labelEl.textContent = buttonText;
          setTimeout(() => { labelEl.textContent = defaultLabel; }, COPY_RESET_MS);
        }
        if (statusEl) statusEl.textContent = message;
      };

      if (navigator.clipboard?.writeText) {
        navigator.clipboard.writeText(feedUrl)
          .then(() => announce("RSS feed URL copied to clipboard.", "RSS URL copied"))
          .catch(() => announce(`Copy failed. Open the RSS 2.0 link directly: ${feedUrl}`, "Use RSS link"));
      } else {
        announce(`Clipboard unavailable. Open the RSS 2.0 link directly: ${feedUrl}`, "Use RSS link");
      }
    });
  });
})();
