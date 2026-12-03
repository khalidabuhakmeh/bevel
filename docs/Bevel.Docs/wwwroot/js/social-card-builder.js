// Social card builder, UI. Plain ES module: no framework, no build step, no network calls, no analytics.
//
// Progressive enhancement: SocialCardBuilder.razor renders the default files as normal code blocks (the fallback). This script
// reads the JSON bundle that Data/SocialCardBuilder builds from the package files, builds the controls, shows the app and hides
// the fallback. All logic that can be tested lives in social-card-builder-core.js (pure).
//
// Controls change only --card-* custom properties and SocialCardLayout members, never markup.
// An uploaded background becomes an object URL in this tab only: never uploaded, never in the share link.
import {
    CLASS_RE, COLOR_RE, DATE_RE, MAX_TEXT, MUTED_MIN, SAMPLE_PRESETS, TEMPLATE_NAME_RE, TITLE_MIN,
    backgroundColors, buildPreviewDoc, fontCopyNote, colorContrast, csString, decodeHash, defaultSettings, emit, encodeHash,
    createZip, crc32, exportFileName, planExport, escapeHtml, getFont, getStyle, normalize, dataDefaults, parseColor, resolvedDecls, templateClassName, worstPixelContrast, yamlString,
} from "./social-card-builder-core.js";

// ---------------------------------------------------------------- DOM helpers

function el(tag, attrs = {}, ...children) {
    const node = document.createElement(tag);
    for (const [k, v] of Object.entries(attrs)) {
        if (v === false || v === null || v === undefined) continue;
        if (k === "class") node.className = v;
        else if (k === "text") node.textContent = v;
        else node.setAttribute(k, v === true ? "" : v);
    }
    for (const c of children.flat()) if (c !== null && c !== undefined) node.append(c.nodeType ? c : document.createTextNode(c));
    return node;
}

let uid = 0;
const nextId = (p) => `${p}-${++uid}`;

/** A labeled control with an optional hint wired up through aria-describedby. */
function field(label, control, hint, row = false) {
    const id = control.id || (control.id = nextId("scb"));
    const wrap = el("div", {class: row ? "scb__field scb__field--row" : "scb__field"}, el("label", {for: id, text: label}), control);
    if (hint) {
        const hintId = nextId("scb-hint");
        wrap.append(el("small", {id: hintId, class: "scb__hint", text: hint}));
        control.setAttribute("aria-describedby", hintId);
    }
    return wrap;
}

function checkbox(label, checked, onChange) {
    const input = el("input", {type: "checkbox"});
    input.checked = checked;
    input.addEventListener("change", () => onChange(input.checked));
    const wrap = el("label", {class: "scb__check"}, input, " " + label);
    wrap.input = input;
    return wrap;
}

function select(options, value, onChange) {
    const node = el("select");
    for (const [v, text] of options) node.append(el("option", {value: v, text}));
    node.value = value;
    node.addEventListener("change", () => onChange(node.value));
    return node;
}

function textInput(value, onInput, attrs = {}) {
    const node = el("input", {type: "text", autocomplete: "off", spellcheck: "false", ...attrs});
    node.value = value;
    node.addEventListener("input", () => onInput(node.value));
    return node;
}

function toHex6(value) {
    const c = parseColor(value);
    return c ? "#" + c.slice(0, 3).map((n) => Math.round(n).toString(16).padStart(2, "0")).join("") : "#000000";
}

function download(fileName, content, type = "text/plain;charset=utf-8") {
    const url = URL.createObjectURL(new Blob([content], {type}));
    const a = el("a", {href: url, download: fileName});
    document.body.append(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

async function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) {
        try {
            await navigator.clipboard.writeText(text);
            return true;
        } catch { /* fall back to execCommand */ }
    }
    const ta = el("textarea", {"aria-hidden": "true", tabindex: "-1", style: "position:fixed;opacity:0"});
    ta.value = text;
    document.body.append(ta);
    ta.select();
    let ok = false;
    try {
        ok = document.execCommand("copy");
    } catch { /* ignore */ }
    ta.remove();
    return ok;
}

// ---------------------------------------------------------------- image sampling (contrast under the text zones)

const imageCache = new Map();

function loadImage(url) {
    if (!imageCache.has(url)) {
        imageCache.set(url, new Promise((resolve, reject) => {
            const img = new Image();
            img.onload = () => resolve(img);
            img.onerror = () => reject(new Error("image failed to load"));
            img.src = url;
        }));
    }
    return imageCache.get(url);
}

/** Draw the image like `background-size: cover` at card size and return the pixels of one zone. */
async function sampleZone(url, zone, bundle) {
    const img = await loadImage(url);
    const canvas = el("canvas", {width: bundle.width, height: bundle.height});
    const ctx = canvas.getContext("2d", {willReadFrequently: true});
    const scale = Math.max(canvas.width / img.naturalWidth, canvas.height / img.naturalHeight);
    const w = img.naturalWidth * scale, h = img.naturalHeight * scale;
    ctx.drawImage(img, (canvas.width - w) / 2, (canvas.height - h) / 2, w, h);
    return ctx.getImageData(zone.x1, zone.y1, zone.x2 - zone.x1, zone.y2 - zone.y1);
}

// ---------------------------------------------------------------- the builder

const LOGO_LABELS = {None: "None", TopLeft: "Top left", TopRight: "Top right", BottomRight: "Bottom right"};
const LAYOUT_LABELS = {
    logoPosition: "Logo position", showFooter: "Show footer", showTags: "Show tags", showDate: "Show date",
    titleMaxLines: "Title lines", descriptionMaxLines: "Description lines",
};

function mount(root) {
    if (root.dataset.scbReady) return;
    const dataEl = document.getElementById("social-card-builder-data");
    const app = root.querySelector("[data-scb-app]");
    if (!dataEl || !app) return;
    let bundle;
    try {
        bundle = JSON.parse(dataEl.textContent);
    } catch {
        return; // keep the no-JS fallback visible
    }
    root.dataset.scbReady = "1";

    const base = (root.dataset.base || "/").replace(/\/$/, ""); // site path base, e.g. "/bevel"
    let settings = decodeHash(location.hash, bundle);
    let uploadUrl = "";
    let uploadFile = null;
    let current = emit(settings, bundle);
    let contrastToken = 0;
    const refs = {vars: {}, layout: {}, data: {}, out: {}};

    // ---- preview
    const status = el("p", {class: "scb__status", role: "status", "aria-live": "polite"});
    // allow-same-origin without allow-scripts: no script can run in the preview, and the page's fonts and images load without CORS.
    const frame = el("iframe", {class: "scb__frame", title: "Social card preview", sandbox: "allow-same-origin", width: bundle.width, height: bundle.height, tabindex: "-1"});
    const overlay = el("img", {class: "scb__overlay", src: base + bundle.safeAreaOverlayUrl, alt: "Safe-area guide", width: bundle.width, height: bundle.height, hidden: true});
    const stage = el("div", {class: "scb__stage"}, el("div", {class: "scb__scaler"}, frame, overlay));
    const safeToggle = checkbox("Show safe areas", false, (on) => {
        overlay.hidden = !on;
    });
    const contrastTitle = el("p", {class: "scb__contrast", "data-contrast": "title"});
    const contrastMuted = el("p", {class: "scb__contrast", "data-contrast": "muted"});
    const presetRow = el("div", {class: "scb__presets", role: "group", "aria-label": "Sample text presets"});
    const zipBtn = el("button", {type: "button", class: "scb__btn scb__btn--wide", "data-download-all": "", "aria-label": "Download all files as a zip", text: "Download all (.zip)"});
    const resetBtn = el("button", {type: "button", class: "scb__btn scb__btn--quiet", text: "Reset all"});
    const shareBtn = el("button", {type: "button", class: "scb__btn scb__btn--quiet", "data-share": "", text: "Copy share link"});
    const strip = el("div", {class: "scb__strip"},
        el("div", {class: "scb__readout"}, contrastTitle, contrastMuted),
        safeToggle, presetRow, status);
    const preview = el("section", {class: "scb__preview", "aria-label": "Preview"},
        el("div", {class: "scb__stagewrap"}, stage), strip);

    /** Scale the 1200x630 frame to the stage with transform (never above 1, so it stays crisp). */
    function fitFrame() {
        const w = stage.clientWidth || bundle.width;
        stage.style.setProperty("--scb-scale", String(Math.min(1, w / bundle.width)));
    }

    if (window.ResizeObserver) new ResizeObserver(fitFrame).observe(stage);

    // ---- controls: collapsible sections in a side panel
    // Action bar at the top of the panel: sticky while the sections scroll on desktop.
    const actions = el("div", {class: "scb__actions", role: "group", "aria-label": "Settings actions"}, zipBtn, shareBtn, resetBtn);
    const controls = el("section", {class: "scb__controls", "aria-label": "Card settings"}, actions);
    const sections = {};
    const addSection = (id, title, open) => {
        const body = el("div", {class: "scb__section-body"});
        const node = el("details", {class: "scb__section", "data-scb-section": id, open}, el("summary", {text: title}), body);
        controls.append(node);
        sections[id] = body;
        return body;
    };
    const styleValue = (name) => getStyle(bundle, settings.style).variables[name];
    const currentValue = (name) => settings.vars[name] ?? styleValue(name);

    function setVar(name, value) {
        if (value === styleValue(name)) delete settings.vars[name];
        else settings.vars[name] = value;
        update();
    }

    // Style and background
    refs.style = select(bundle.styles.map((s) => [s.name, s.name]), settings.style, (v) => {
        settings.style = v;
        settings.vars = {}; // a new style starts from its own values
        syncControls();
        update();
    });
    const fileInput = el("input", {type: "file", accept: "image/png,image/jpeg,image/webp"});
    refs.bgNote = el("small", {class: "scb__hint", hidden: true, text: "The image stays in your browser and is not in the share link. Copy it to wwwroot/cards/ in your project."});
    refs.bgClear = el("button", {type: "button", class: "scb__btn scb__btn--quiet", text: "Remove background", hidden: true});

    function setUpload(file) {
        if (uploadUrl) URL.revokeObjectURL(uploadUrl);
        uploadUrl = file ? URL.createObjectURL(file) : "";
        uploadFile = file || null;
        settings.bgName = file ? file.name.replace(/[^A-Za-z0-9 _.-]/g, "_") : "";
        refs.bgNote.hidden = refs.bgClear.hidden = !file;
        update();
    }

    fileInput.addEventListener("change", () => setUpload(fileInput.files && fileInput.files[0]));
    refs.bgClear.addEventListener("click", () => {
        fileInput.value = "";
        setUpload(null);
        fileInput.focus();
    });
    addSection("style", "Style and background", true).append(
        field("Style", refs.style),
        field("Custom background image", fileInput, "Optional. Replaces the style's image. Use 1200 by 630 pixels."),
        refs.bgClear, refs.bgNote);

    // Font
    refs.font = select([["", "Style default"], ...bundle.fonts.map((f) => [f.id, f.label]), ["custom", "Custom family and file"]], settings.font, (v) => {
        settings.font = v;
        refs.customFontBox.hidden = v !== "custom";
        update();
    });
    refs.customFamily = textInput(settings.customFont.family, (v) => {
        settings.customFont.family = v.trim();
        update();
    }, {placeholder: "Noto Sans Thai"});
    refs.customFile = textInput(settings.customFont.file, (v) => {
        settings.customFont.file = v.trim();
        update();
    }, {placeholder: "NotoSansThai.woff2"});
    refs.customFontBox = el("div", {class: "scb__sub", hidden: settings.font !== "custom"},
        field("Font family name", refs.customFamily, "Letters, digits, spaces."),
        field("File name in wwwroot/fonts/", refs.customFile, "The preview cannot load it; the code is still generated."));
    addSection("font", "Font").append(field("Font", refs.font), refs.customFontBox);

    // Variables, grouped by the bundle
    function varControl(v) {
        if (v.kind === "color") {
            const text = textInput(currentValue(v.name), (val) => {
                const t = val.trim();
                if (COLOR_RE.test(t)) {
                    text.removeAttribute("aria-invalid");
                    picker.value = toHex6(t);
                    setVar(v.name, t);
                } else text.setAttribute("aria-invalid", "true");
            });
            const picker = el("input", {type: "color", class: "scb__picker", "aria-label": v.label + " (color picker)"});
            picker.value = toHex6(currentValue(v.name));
            picker.addEventListener("input", () => {
                text.value = picker.value;
                text.removeAttribute("aria-invalid");
                setVar(v.name, picker.value);
            });
            refs.vars[v.name] = {kind: "color", text, picker};
            text.id = nextId("scb");
            return el("div", {class: "scb__field scb__field--row scb__field--color"}, el("label", {for: text.id, text: v.label}), el("div", {class: "scb__pair"}, picker, text));
        }
        if (v.kind === "weight") {
            const sel = select(["300", "400", "500", "600", "700", "800", "900"].map((w) => [w, w]), String(parseInt(currentValue(v.name), 10)), (val) => setVar(v.name, val));
            refs.vars[v.name] = {kind: "weight", sel};
            return field(v.label, sel, undefined, true);
        }
        const padding = v.name === "--card-padding-inline", bar = v.name.endsWith("bar");
        const min = padding ? 72 : bar ? 0 : 12, max = padding ? 200 : bar ? 40 : v.name.includes("title") ? 120 : 60;
        const num = el("input", {type: "number", min, max, step: 1, inputmode: "numeric"});
        num.value = parseFloat(currentValue(v.name));
        num.addEventListener("input", () => {
            const n = parseFloat(num.value);
            if (!Number.isFinite(n) || n < min || n > max) return num.setAttribute("aria-invalid", "true");
            num.removeAttribute("aria-invalid");
            setVar(v.name, n + "px");
        });
        refs.vars[v.name] = {kind: "length", num};
        return field(v.label, num, undefined, true);
    }

    const editable = bundle.variables.filter((v) => v.kind !== "font-family");
    const groupSection = {Colors: ["colors", "Colors"], Type: ["type", "Type"], Spacing: ["spacing", "Spacing and layout"]};
    const groups = [...new Set(editable.map((v) => v.group))];
    // Order: Colors, Type, then Spacing and layout (which also holds the SocialCardLayout members below).
    for (const wanted of ["colors", "type", "spacing"]) {
        for (const group of groups) {
            const [id, title] = groupSection[group] || [group.toLowerCase(), group];
            if (id !== wanted) continue;
            addSection(id, title).append(...editable.filter((v) => v.group === group).map(varControl));
        }
    }
    if (!sections.spacing) addSection("spacing", "Spacing and layout");

    // Layout (SocialCardLayout members)
    for (const p of bundle.layoutParams) {
        const onChange = (v) => {
            settings.layout[p.name] = v;
            update();
        };
        const label = LAYOUT_LABELS[p.name] || p.name;
        if (p.type === "enum") {
            refs.layout[p.name] = select(p.options.map((o) => [o, LOGO_LABELS[o] || o]), settings.layout[p.name], onChange);
            sections.spacing.append(field(label, refs.layout[p.name], undefined, true));
        } else if (p.type === "bool") {
            const cb = checkbox(label, settings.layout[p.name], onChange);
            refs.layout[p.name] = cb.input;
            sections.spacing.append(cb);
        } else {
            const lo = p.min ?? 1, hi = p.max ?? 4;
            const numbers = Array.from({length: hi - lo + 1}, (_, i) => String(lo + i));
            refs.layout[p.name] = select(numbers.map((n) => [n, n]), String(settings.layout[p.name]), (v) => onChange(parseInt(v, 10)));
            sections.spacing.append(field(label, refs.layout[p.name], undefined, true));
        }
    }

    // Text (sample text)
    const bind = (key, node, max = MAX_TEXT) => {
        refs.data[key] = node;
        node.value = settings.data[key];
        node.addEventListener("input", () => {
            settings.data[key] = node.value.slice(0, max);
            update();
        });
        return node;
    };
    bind("title", el("textarea", {rows: 3}));
    bind("description", el("textarea", {rows: 3}));
    bind("siteName", el("input", {type: "text", autocomplete: "off"}));
    refs.data.date = el("input", {type: "date"});
    refs.data.date.addEventListener("input", () => {
        settings.data.date = DATE_RE.test(refs.data.date.value) ? refs.data.date.value : "";
        update();
    });
    refs.data.tags = textInput(settings.data.tags.join(", "), (v) => {
        settings.data.tags = v.split(",").map((t) => t.trim()).filter(Boolean).slice(0, 12).map((t) => t.slice(0, 40));
        update();
    });
    refs.data.dir = select([["auto", "Auto"], ["ltr", "Left to right"], ["rtl", "Right to left"]], settings.data.dir, (v) => {
        settings.data.dir = v;
        update();
    });
    addSection("text", "Text").append(field("Title", refs.data.title), field("Description", refs.data.description), field("Site name", refs.data.siteName),
        field("Date", refs.data.date), field("Tags (comma separated)", refs.data.tags), field("Text direction (Dir)", refs.data.dir, undefined, true));
    for (const [id, p] of Object.entries(SAMPLE_PRESETS)) {
        const b = el("button", {type: "button", class: "scb__btn scb__btn--quiet", "data-preset": id, text: p.label});
        b.addEventListener("click", () => {
            settings.data = {...dataDefaults(bundle), ...p.data};
            if (p.font) settings.font = p.font;
            syncControls();
            update();
            status.textContent = p.font ? `Loaded the ${p.label} sample and switched the font to ${getFont(bundle, p.font).label} so it shows.` : `Loaded the ${p.label} sample.`;
        });
        presetRow.append(b);
    }

    // Template and mapping
    const validatedInput = (key, pattern, placeholder) => {
        const node = textInput(settings[key], (v) => {
            const t = v.trim();
            const bad = t !== "" && !pattern.test(t);
            if (bad) node.setAttribute("aria-invalid", "true"); else node.removeAttribute("aria-invalid"); // toggleAttribute would give aria-invalid="" (false)
            if (!bad) {
                settings[key] = t;
                update();
            }
        }, {placeholder});
        return node;
    };
    refs.template = validatedInput("template", TEMPLATE_NAME_RE, "launch");
    refs.templateClass = validatedInput("templateClass", CLASS_RE, "LaunchCard");
    refs.mapping = select([["single", "Single page (MapSocialCard)"], ["collection", "Collection (MapSocialCards)"]], settings.mapping, (v) => {
        settings.mapping = v;
        update();
    });
    addSection("template", "Template and mapping").append(
        field("Mapping", refs.mapping),
        field("Template name (optional)", refs.template, "Lowercase letters, digits and dashes. Adds AddTemplate, .UseTemplate and a template: line in front matter."),
        field("Template class (optional)", refs.templateClass, "Defaults to the name in PascalCase plus Card."));

    resetBtn.addEventListener("click", () => {
        settings = defaultSettings(bundle);
        fileInput.value = "";
        setUpload(null);
        syncControls();
        update();
        status.textContent = "Reset to the defaults.";
    });
    shareBtn.addEventListener("click", async () => {
        const ok = await copyText(location.href);
        shareBtn.textContent = ok ? "Link copied" : "Copy failed";
        status.textContent = ok ? "Share link copied." : "Could not copy the share link.";
        setTimeout(() => {
            shareBtn.textContent = "Copy share link";
        }, 1500);
    });

    // Complete export: every file of the project layout in one zip, built here in the browser (same-origin fetches only).
    async function fetchBytes(url) {
        const res = await fetch(base + url, {credentials: "omit"});
        if (!res.ok) throw new Error(`${url}: HTTP ${res.status}`);
        return new Uint8Array(await res.arrayBuffer());
    }

    async function buildZip() {
        const plan = planExport(settings, bundle, {shareUrl: location.origin + location.pathname + location.search + "#" + encodeHash(settings, bundle)});
        const entries = await Promise.all(plan.entries.map(async (e) => ({
            path: e.path,
            data: e.text !== undefined ? e.text : e.upload ? new Uint8Array(await uploadFile.arrayBuffer()) : await fetchBytes(e.url),
        })));
        return {fileName: plan.fileName, bytes: createZip(entries)};
    }

    let zipBusy = false;
    zipBtn.addEventListener("click", async () => {
        if (zipBusy) return;
        zipBusy = true;
        zipBtn.setAttribute("aria-disabled", "true");
        zipBtn.textContent = "Preparing zip\u2026";
        status.textContent = `Preparing ${exportFileName(settings)}\u2026`;
        try {
            const {fileName, bytes} = await buildZip();
            download(fileName, bytes, "application/zip");
            status.textContent = `Downloaded ${fileName}`;
        } catch (err) {
            status.textContent = `Could not create the zip: ${err && err.message ? err.message : "unknown error"}. Use Copy or Download on each file instead.`;
        } finally {
            zipBusy = false;
            zipBtn.removeAttribute("aria-disabled");
            zipBtn.textContent = "Download all (.zip)";
        }
    });

    // ---- outputs: one tabbed code viewer (copy + download per file)
    const mappingNote = () => (settings.mapping === "collection" ? "One card per item. Adjust Post and IPosts to your own types." : "One card at a fixed route.");
    const outputSpecs = [
        ["razor", "Razor", "Razor template", () => `Components/${templateClassName(settings)}.razor`, "The built-in card as your own file. Inherits SocialCardComponent."],
        ["css", "CSS", "Stylesheet", () => "wwwroot/cards/social-card.css", "Plain CSS, not .razor.css. Register it with o.Stylesheets."],
        ["fontFace", "Fonts", "@font-face block", () => "wwwroot/cards/fonts.css", "What o.Fonts writes for you, or the rules already inside the stylesheet."],
        ["program", "Program.cs", "Program.cs", () => "Program.cs", "Registration."],
        ["mapping", "Mapping", "Card mapping", () => "Program.cs", mappingNote],
        ["meta", "Head", "Page head", () => "a page or layout", "Points og:image and twitter:image at the card."],
        ["yaml", "Front matter", "Front matter (optional)", () => "post front matter", "Only if you follow the per-page overrides recipe: a Card property filled from front matter."],
    ];
    const tabList = el("div", {class: "scb__tabs", role: "tablist", "aria-label": "Generated files"});
    const viewer = el("div", {class: "scb__viewer bevel"}, tabList);
    const tabs = [];
    const selectTab = (i, focus) => {
        tabs.forEach((t, j) => {
            const on = i === j;
            t.tab.setAttribute("aria-selected", String(on));
            t.tab.tabIndex = on ? 0 : -1;
            t.panel.hidden = !on;
        });
        if (focus) tabs[i].tab.focus({preventScroll: true});
    };
    tabList.addEventListener("keydown", (e) => {
        const i = tabs.findIndex((t) => t.tab === document.activeElement);
        if (i < 0) return;
        const next = {ArrowRight: (i + 1) % tabs.length, ArrowLeft: (i + tabs.length - 1) % tabs.length, Home: 0, End: tabs.length - 1}[e.key];
        if (next === undefined) return;
        e.preventDefault();
        selectTab(next, true);
    });
    outputSpecs.forEach(([key, tabLabel, title, path, note], i) => {
        const code = el("code");
        const tabId = nextId("scb-tab"), panelId = nextId("scb-panel");
        const tab = el("button", {type: "button", class: "scb__tab", role: "tab", id: tabId, "aria-controls": panelId, "data-tab": key, text: tabLabel});
        tab.addEventListener("click", () => selectTab(i, false));
        tabList.append(tab);
        const pre = el("pre", {class: "scb__code", tabindex: "0", "aria-label": `${title} code`}, code);
        const copy = el("button", {type: "button", class: "scb__btn scb__btn--ghost", "data-copy": key, text: "Copy", "aria-label": `Copy ${title}`});
        const save = el("button", {type: "button", class: "scb__btn scb__btn--ghost", "data-download": key, text: "Download", "aria-label": `Download ${title}`});
        const file = el("span", {class: "scb__file"});
        const meta = el("p", {class: "scb__out-note"});
        copy.addEventListener("click", async () => {
            const ok = await copyText(code.textContent);
            copy.textContent = ok ? "Copied" : "Copy failed";
            status.textContent = ok ? `${title} copied.` : `Could not copy ${title}.`;
            setTimeout(() => {
                copy.textContent = "Copy";
            }, 1500);
        });
        save.addEventListener("click", () => download(current[key].fileName, code.textContent));
        refs.out[key] = {code, meta, file, path, note};
        const panel = el("div", {class: "scb__out", role: "tabpanel", id: panelId, "aria-labelledby": tabId, "data-out": key, hidden: i !== 0},
            el("div", {class: "scb__out-head"}, file, el("div", {class: "scb__out-actions"}, copy, save)), meta, pre);
        tabs.push({tab, panel});
        viewer.append(panel);
    });
    selectTab(0, false);
    const outputs = el("section", {class: "scb__outputs", "aria-labelledby": "scb-your-code"}, el("h2", {text: "Your code", id: "scb-your-code"}), viewer);

    app.replaceChildren(el("div", {class: "scb__layout"}, preview, controls), outputs);

    // ---- state sync
    function syncControls() {
        refs.style.value = settings.style;
        refs.font.value = settings.font;
        refs.customFamily.value = settings.customFont.family;
        refs.customFile.value = settings.customFont.file;
        refs.customFontBox.hidden = settings.font !== "custom";
        for (const [name, r] of Object.entries(refs.vars)) {
            const value = currentValue(name);
            if (r.kind === "color") {
                r.text.value = value;
                r.picker.value = toHex6(value);
                r.text.removeAttribute("aria-invalid");
            } else if (r.kind === "weight") r.sel.value = String(parseInt(value, 10));
            else r.num.value = parseFloat(value);
        }
        for (const p of bundle.layoutParams) {
            if (p.type === "bool") refs.layout[p.name].checked = settings.layout[p.name];
            else refs.layout[p.name].value = String(settings.layout[p.name]);
        }
        for (const key of ["title", "description", "siteName", "date", "dir"]) refs.data[key].value = settings.data[key];
        refs.data.tags.value = settings.data.tags.join(", ");
        refs.template.value = settings.template;
        refs.templateClass.value = settings.templateClass;
        refs.mapping.value = settings.mapping;
    }

    function update() {
        frame.srcdoc = buildPreviewDoc(settings, bundle, {base, backgroundUrl: uploadUrl});
        current = emit(settings, bundle);
        for (const [key, r] of Object.entries(refs.out)) {
            r.code.textContent = current[key].text;
            r.file.textContent = r.path();
            let note = typeof r.note === "function" ? r.note() : r.note;
            if (key === "fontFace" || key === "css") {
                const copy = fontCopyNote(settings, bundle);
                if (copy) note += " " + copy;
            }
            r.meta.textContent = note;
        }
        history.replaceState(null, "", "#" + encodeHash(settings, bundle));
        updateContrast();
    }

    /** Title >= 4.5:1 and muted >= 3:1. Flat/gradient backgrounds from the colors; images sampled under the text zones. */
    async function updateContrast() {
        const token = ++contrastToken;
        const decls = new Map(resolvedDecls(settings, bundle));
        const text = parseColor(decls.get("--card-text") || "#000");
        const muted = parseColor(decls.get("--card-muted") || "#000");
        const style = getStyle(bundle, settings.style);
        const zone = (name) => bundle.zones.find((z) => z.name === name);
        const imageUrl = uploadUrl || (style.imageBacked && /url\(/.test(decls.get("--card-bg-image") || "") ? base + style.backgroundUrl : "");
        let titleRatio, mutedRatio, how = "";
        if (imageUrl) {
            try {
                const [t, d] = await Promise.all([sampleZone(imageUrl, zone("title"), bundle), sampleZone(imageUrl, zone("description"), bundle)]);
                titleRatio = worstPixelContrast(text, t);
                mutedRatio = worstPixelContrast(muted, d);
                how = "Worst 1% of pixels under the zone.";
            } catch { /* fall back to the colors */ }
        }
        if (titleRatio === undefined) {
            const bgs = backgroundColors(settings, bundle);
            titleRatio = colorContrast(text, bgs);
            mutedRatio = colorContrast(muted, bgs);
            how = "Against the background color" + (bgs.length > 1 ? "s" : "") + ".";
        }
        if (token !== contrastToken) return; // a newer change superseded this sample
        // Short visible text (aria-hidden) plus the full sentence in a visually hidden span, so the accessible name,
        // textContent and the tooltip all carry "Title contrast: 17.9:1, passes (needs 4.5:1)". Pass/fail is text (check/cross), not color alone.
        const show = (node, label, shortLabel, ratio, min, aa) => {
            const pass = ratio >= min;
            const full = `${label}: ${ratio.toFixed(1)}:1, ${pass ? "passes" : "fails"} (needs ${min}:1)`;
            node.replaceChildren(
                el("span", {class: "scb__c-short", "aria-hidden": "true", text: `${shortLabel} ${ratio.toFixed(1)}:1 ${pass ? "\u2713" + (aa ? " AA" : "") : "\u2717 fails"}`}),
                el("span", {class: "visually-hidden", text: full}));
            node.dataset.pass = String(pass);
            node.dataset.ratio = ratio.toFixed(2);
            node.title = `${full}. ${how}`;
        };
        show(contrastTitle, "Title contrast", "Title", titleRatio, TITLE_MIN, true);
        show(contrastMuted, "Muted text contrast", "Muted", mutedRatio, MUTED_MIN, false);
    }

    window.addEventListener("hashchange", () => {
        const next = decodeHash(location.hash, bundle);
        next.bgName = settings.bgName;
        if (encodeHash(next, bundle) !== encodeHash(settings, bundle)) {
            settings = next;
            syncControls();
            update();
        }
    });

    app.hidden = false;
    const fallback = root.querySelector("[data-scb-fallback]");
    if (fallback) fallback.hidden = true;
    fitFrame();
    syncControls();
    update();

    Object.assign(window.socialCardBuilder, {
        bundle,
        getSettings: () => structuredClone(settings),
        /** Open every settings section (tests and keyboard users who want all controls reachable at once). */
        openSections() {
            root.querySelectorAll("details.scb__section").forEach((d) => {
                d.open = true;
            });
        },
        setSettings(raw) {
            settings = normalize(raw, bundle);
            syncControls();
            update();
        },
    });
}

// ---------------------------------------------------------------- public API for tests (Tasks 28-29)

let loadedBundle = null;
try {
    const node = document.getElementById("social-card-builder-data");
    if (node) loadedBundle = JSON.parse(node.textContent);
} catch { /* the UI keeps the fallback */ }

/** window.socialCardBuilder: emit/encodeHash/decodeHash/normalize are pure; they default to the page's bundle. */
window.socialCardBuilder = {
    emit: (settings, bundle = loadedBundle) => emit(normalize(settings, bundle), bundle),
    encodeHash: (settings, bundle = loadedBundle) => encodeHash(normalize(settings, bundle), bundle),
    decodeHash: (hash, bundle = loadedBundle) => decodeHash(hash, bundle),
    normalize: (raw, bundle = loadedBundle) => normalize(raw, bundle),
    escapeHtml, csString, yamlString, crc32, createZip, exportFileName,
    planExport: (settings, opts, bundle = loadedBundle) => planExport(normalize(settings, bundle), bundle, opts),
};

function boot() {
    document.querySelectorAll("[data-scb]").forEach(mount);
}

if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", boot); else boot();
