// Template picker: builds a `dotnet new` command from the form and copies it. Progressive enhancement:
// without JS the server-rendered default command and the <noscript> text remain.
(function () {
    function quote(v) {
        return /^[A-Za-z0-9_.\/-]+$/.test(v) ? v : '"' + v.replace(/(["\\$`])/g, '\\$1') + '"';
    }

    function init(root) {
        if (root.dataset.tpReady) return;
        root.dataset.tpReady = "1";
        var q = function (k) {
            return root.querySelector('[data-tp="' + k + '"]');
        };
        var template = q("template"), name = q("name"), title = q("siteTitle"), basePath = q("basePath");
        var noSample = q("noSample"), out = q("command"), copy = q("copy");

        function update() {
            var t = template.value;
            var parts = ["dotnet new", t, "-n", quote((name.value || "").trim() || "MySite")];
            if (title.value.trim()) parts.push("--site-title", quote(title.value.trim()));
            if (basePath.value.trim()) parts.push("--base-path", quote(basePath.value.trim()));
            root.querySelectorAll("[data-tp-only]").forEach(function (el) {
                el.hidden = el.dataset.tpOnly !== t;
            });
            if (t === "bevel-blog" && noSample.checked) parts.push("--no-sample-content");
            out.textContent = parts.join(" ");
        }

        root.addEventListener("input", update);
        root.addEventListener("change", update);
        update();

        if (copy && navigator.clipboard) {
            copy.hidden = false;
            copy.addEventListener("click", function () {
                navigator.clipboard.writeText(out.textContent).then(function () {
                    copy.textContent = "Copied";
                    setTimeout(function () {
                        copy.textContent = "Copy";
                    }, 1500);
                });
            });
        }
    }

    function boot() {
        document.querySelectorAll("[data-template-picker]").forEach(init);
    }

    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", boot); else boot();
})();
