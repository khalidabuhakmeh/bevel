(function () {
    document.querySelectorAll("[data-copy-value]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var val = btn.getAttribute("data-copy-value");
            var label = btn.querySelector("[data-copy-label]");
            var status = btn.closest("[data-copy-scope]")?.querySelector("[data-copy-status]");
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
                    done("Copied " + val + " to clipboard.", "Copied");
                }).catch(function () {
                    done("Copy manually: " + val, "Select text");
                });
            } else {
                done("Copy manually: " + val, "Select text");
            }
        });
    });
})();
