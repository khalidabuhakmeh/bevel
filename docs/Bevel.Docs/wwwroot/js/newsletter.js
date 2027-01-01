// Progressive enhancement for Loops.so newsletter signup forms.
(function () {
    var RATE_KEY = "bevel:newsletter-ts";
    var RATE_WINDOW_MS = 60000;
    var SUCCESS_TEXT = "Check your inbox to confirm your subscription.";
    var ALLOWED_FIELDS = ["email", "userGroup", "source", "mailingLists"];

    function getLastSubmit() {
        try {
            var raw = localStorage.getItem(RATE_KEY);
            var ts = raw ? parseInt(raw, 10) : 0;
            return Number.isFinite(ts) ? ts : 0;
        } catch (e) {
            return 0;
        }
    }

    function setLastSubmit(ts) {
        try {
            localStorage.setItem(RATE_KEY, String(ts));
        } catch (e) {
        }
    }

    function pushEvent(name, extra) {
        if (!Array.isArray(window.dataLayer)) return;
        var payload = {event: name};
        if (extra) {
            Object.keys(extra).forEach(function (k) { payload[k] = extra[k]; });
        }
        window.dataLayer.push(payload);
    }

    document.querySelectorAll("[data-newsletter-form]").forEach(function (form) {
        var container = form.closest(".newsletter") || form.parentElement;
        var okEl = container && container.querySelector("[data-newsletter-ok]");
        var okText = container && container.querySelector("[data-newsletter-ok-text]");
        var errEl = container && container.querySelector("[data-newsletter-err]");
        var errText = container && container.querySelector("[data-newsletter-err-text]");
        var submitBtn = form.querySelector("[data-newsletter-submit]");
        var btnLabel = form.querySelector("[data-newsletter-btn-label]");
        var hpInput = form.querySelector("[data-newsletter-hp]");
        var emailInput = form.querySelector('input[name="email"]');
        var rowEl = form.querySelector(".newsletter__row");
        var noteEl = form.querySelector(".newsletter__note");

        function hideStatuses() {
            if (okEl) okEl.hidden = true;
            if (errEl) errEl.hidden = true;
        }

        function showOk(message) {
            if (errEl) errEl.hidden = true;
            if (okText) okText.textContent = message;
            if (okEl) {
                okEl.hidden = false;
                okEl.focus();
            }
        }

        function showErr(message) {
            if (okEl) okEl.hidden = true;
            if (errText) errText.textContent = message;
            if (errEl) errEl.hidden = false;
        }

        function setBusy(busy) {
            if (submitBtn) submitBtn.disabled = busy;
            if (busy) {
                form.setAttribute("aria-busy", "true");
                if (btnLabel) btnLabel.textContent = "Subscribing...";
            } else {
                form.removeAttribute("aria-busy");
                if (btnLabel) btnLabel.textContent = "Subscribe";
            }
        }

        form.addEventListener("submit", async function (e) {
            e.preventDefault();
            hideStatuses();

            if (!form.checkValidity()) {
                form.reportValidity();
                return;
            }

            if (hpInput && hpInput.value.trim().length > 0) {
                form.reset();
                if (rowEl) rowEl.hidden = true;
                if (noteEl) noteEl.hidden = true;
                showOk(SUCCESS_TEXT);
                return;
            }

            var last = getLastSubmit();
            if (last > 0 && Date.now() - last < RATE_WINDOW_MS) {
                showErr("Please wait a minute before submitting again.");
                return;
            }

            var action = form.getAttribute("action");
            var placement = form.getAttribute("data-newsletter-placement") || "site";
            var params = new URLSearchParams();

            ALLOWED_FIELDS.forEach(function (name) {
                var field = form.elements[name];
                if (!field) return;
                var value = String(field.value || "").trim();
                if (value.length > 0) params.append(name, value);
            });

            setBusy(true);
            var succeeded = false;

            try {
                var res = await fetch(action, {
                    method: "POST",
                    headers: {
                        "Content-Type": "application/x-www-form-urlencoded",
                        "Accept": "application/json"
                    },
                    body: params.toString()
                });

                if (res.status === 429) {
                    showErr("Too many signups right now. Try again in a minute.");
                    return;
                }

                var data = await res.json().catch(function () { return null; });
                if (res.ok && (!data || data.success !== false)) {
                    succeeded = true;
                    setLastSubmit(Date.now());
                    if (emailInput) emailInput.value = "";
                    if (rowEl) rowEl.hidden = true;
                    if (noteEl) noteEl.hidden = true;
                    showOk(SUCCESS_TEXT);
                    pushEvent("newsletter_signup", {
                        signup_location: placement,
                        page_path: window.location.pathname
                    });
                } else {
                    var msg = (data && typeof data.message === "string" && data.message.trim())
                        ? data.message.trim()
                        : "Could not subscribe right now. Please try again.";
                    showErr(msg);
                }
            } catch (err) {
                showErr("Could not reach the signup service. Please try again.");
            } finally {
                if (!succeeded) setBusy(false);
            }
        });
    });
})();
