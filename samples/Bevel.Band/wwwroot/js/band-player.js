(function () {
    // Progressive-enhancement audio preview deck
    document.querySelectorAll("[data-preview-deck]").forEach(function (deck) {
        var audio = deck.querySelector("audio");
        var btn = deck.querySelector("[data-deck-toggle]");
        var bar = deck.querySelector("[data-deck-progress]");
        var timeEl = deck.querySelector("[data-deck-time]");
        if (!audio || !btn) return;
        audio.controls = false;
        var controls = deck.querySelector("[data-deck-controls]");
        if (controls) controls.hidden = false;

        function fmt(sec) {
            if (!isFinite(sec)) return "0:00";
            var m = Math.floor(sec / 60);
            var s = Math.floor(sec % 60);
            return m + ":" + (s < 10 ? "0" : "") + s;
        }
        btn.addEventListener("click", function () {
            if (audio.paused) audio.play();
            else audio.pause();
        });
        audio.addEventListener("play", function () {
            deck.classList.add("is-playing");
            btn.setAttribute("aria-pressed", "true");
            btn.setAttribute("aria-label", "Pause preview");
        });
        audio.addEventListener("pause", function () {
            deck.classList.remove("is-playing");
            btn.setAttribute("aria-pressed", "false");
            btn.setAttribute("aria-label", "Play preview");
        });
        audio.addEventListener("timeupdate", function () {
            if (bar && audio.duration) bar.value = String((audio.currentTime / audio.duration) * 100);
            if (timeEl) timeEl.textContent = fmt(audio.currentTime) + " / " + fmt(audio.duration);
        });
        if (bar) {
            bar.addEventListener("input", function () {
                if (audio.duration) audio.currentTime = (Number(bar.value) / 100) * audio.duration;
            });
        }
    });

    // Copy bio/text buttons
    document.querySelectorAll("[data-copy-text]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var val = btn.getAttribute("data-copy-text");
            var status = btn.parentElement?.querySelector("[data-copy-status]");
            var label = btn.querySelector("[data-copy-label]");
            var prev = label ? label.textContent : "Copy";
            if (!val) return;
            function done(msg, text) {
                if (label) {
                    label.textContent = text;
                    setTimeout(function () { label.textContent = prev; }, 2000);
                }
                if (status) status.textContent = msg;
            }
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(val).then(function () {
                    done("Copied to clipboard.", "Copied");
                }).catch(function () {
                    done("Unable to copy automatically.", "Select text");
                });
            }
        });
    });
})();
