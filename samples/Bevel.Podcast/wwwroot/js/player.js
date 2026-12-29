// Progressive-enhancement audio player and RSS copy helper for Bevel.Podcast.
// If JS is disabled, the native <audio controls> stays visible and functional.
(function () {
    function formatClock(sec) {
        if (!Number.isFinite(sec) || sec < 0) return "00:00";
        var s = Math.floor(sec);
        var m = Math.floor(s / 60);
        var rem = s % 60;
        return String(m).padStart(2, "0") + ":" + String(rem).padStart(2, "0");
    }

    var primaryAudio = null;
    var primaryStatus = null;
    var defaultStatus = "";

    document.querySelectorAll("[data-player]").forEach(function (root) {
        var audio = root.querySelector("audio");
        var controls = root.querySelector("[data-player-ui]");
        if (!audio || !controls) return;

        audio.controls = false;
        controls.hidden = false;

        var playBtn = root.querySelector("[data-action='toggle']");
        var playLabel = root.querySelector("[data-play-label]");
        var backBtn = root.querySelector("[data-action='back']");
        var fwdBtn = root.querySelector("[data-action='forward']");
        var rateBtn = root.querySelector("[data-action='rate']");
        var seek = root.querySelector("[data-seek]");
        var currentEl = root.querySelector("[data-time-current]");
        var totalEl = root.querySelector("[data-time-total]");
        var statusEl = root.querySelector("[data-player-status]");
        var rates = [1, 1.25, 1.5, 2];
        var rateIdx = 0;

        if (!primaryAudio) {
            primaryAudio = audio;
            primaryStatus = statusEl;
            defaultStatus = statusEl ? statusEl.textContent : "";
        }

        function syncPlay() {
            var playing = !audio.paused;
            root.classList.toggle("is-playing", playing);
            if (playBtn) playBtn.setAttribute("aria-pressed", playing ? "true" : "false");
            if (playLabel) playLabel.textContent = playing ? "Pause" : "Play";
        }

        playBtn && playBtn.addEventListener("click", function () {
            if (audio.paused) audio.play().catch(function () {});
            else audio.pause();
        });
        backBtn && backBtn.addEventListener("click", function () {
            audio.currentTime = Math.max(0, audio.currentTime - 15);
        });
        fwdBtn && fwdBtn.addEventListener("click", function () {
            audio.currentTime = Math.min(audio.duration || audio.currentTime + 30, audio.currentTime + 30);
        });
        rateBtn && rateBtn.addEventListener("click", function () {
            rateIdx = (rateIdx + 1) % rates.length;
            var nextRate = rates[rateIdx];
            audio.playbackRate = nextRate;
            var label = nextRate + "×";
            rateBtn.textContent = label;
            rateBtn.setAttribute("aria-label", "Playback speed: " + label);
            if (statusEl) statusEl.textContent = "Playback speed set to " + label + ".";
        });
        seek && seek.addEventListener("input", function () {
            if (Number.isFinite(audio.duration) && audio.duration > 0) {
                audio.currentTime = (Number(seek.value) / 100) * audio.duration;
            }
        });

        audio.addEventListener("loadedmetadata", function () {
            if (totalEl && Number.isFinite(audio.duration)) totalEl.textContent = formatClock(audio.duration);
        });
        audio.addEventListener("timeupdate", function () {
            if (currentEl) currentEl.textContent = formatClock(audio.currentTime);
            if (seek && Number.isFinite(audio.duration) && audio.duration > 0) {
                seek.value = String((audio.currentTime / audio.duration) * 100);
            }
        });
        audio.addEventListener("play", syncPlay);
        audio.addEventListener("pause", syncPlay);
        audio.addEventListener("ended", syncPlay);
    });

    // Bind chapter jump buttons once outside the player loop.
    var chapterButtons = Array.from(document.querySelectorAll("[data-jump-seconds]"));
    chapterButtons.forEach(function (btn) {
        btn.addEventListener("click", function () {
            if (!primaryAudio) return;
            chapterButtons.forEach(function (b) {
                b.classList.remove("is-active");
                b.removeAttribute("aria-current");
            });
            btn.classList.add("is-active");
            btn.setAttribute("aria-current", "true");

            var sec = Number(btn.getAttribute("data-jump-seconds") || "0");
            var timeLabel = btn.querySelector(".chapter-time");
            var ts = timeLabel ? timeLabel.textContent : formatClock(sec);
            var dur = Number.isFinite(primaryAudio.duration) && primaryAudio.duration > 0 ? primaryAudio.duration : 0;

            if (dur > 0 && sec >= dur) {
                primaryAudio.currentTime = 0;
                if (primaryStatus) {
                    primaryStatus.textContent = "Chapter " + ts + " selected. Previewing the 4-second offline demo track from the start.";
                }
            } else {
                primaryAudio.currentTime = sec;
                if (primaryStatus) primaryStatus.textContent = defaultStatus || ("Jumped to chapter " + ts + ".");
            }
            primaryAudio.play().catch(function () {});
        });
    });

    // Copy RSS feed URL with accessible confirmation and fallback.
    document.querySelectorAll("[data-copy-rss]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var url = btn.getAttribute("data-copy-rss");
            var label = btn.querySelector("[data-copy-label]");
            var status = btn.parentElement ? btn.parentElement.querySelector("[data-copy-status]") : null;
            if (!url) return;
            var prev = label ? label.textContent : "Copy RSS URL";
            function announce(text, btnText) {
                if (label) {
                    label.textContent = btnText;
                    setTimeout(function () { label.textContent = prev; }, 2000);
                }
                if (status) status.textContent = text;
            }
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(url).then(function () {
                    announce("RSS feed URL copied to clipboard.", "RSS URL copied");
                }).catch(function () {
                    announce("Copy failed. Open the RSS 2.0 link directly: " + url, "Use RSS link");
                });
            } else {
                announce("Clipboard unavailable. Open the RSS 2.0 link directly: " + url, "Use RSS link");
            }
        });
    });
})();
