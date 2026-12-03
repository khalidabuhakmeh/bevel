// Social card builder, pure core. Plain ES module: no DOM, no network, no dependencies. Used by social-card-builder.js (the UI)
// and callable from tests through window.socialCardBuilder (set up by the UI module).
//
// Contents: escaping and color math, the settings model with hash encode/decode, the preview document, the emitted files
// (emit), the complete-export bundle plan and zip writer (planExport, createZip), and contrast math.
//
// Controls change only --card-* custom properties and SocialCardLayout members, never markup.
//
// Hash: "#v=1&s=<base64url(JSON)>". The JSON holds only what differs from the defaults (see encodeHash). Keys:
//   style, vars{--card-*}, font, customFont{family,file},
//   layout{logoPosition,showFooter,showTags,showDate,titleMaxLines,descriptionMaxLines},
//   data{title,description,siteName,date,tags[],dir}, template, templateClass, mapping ("single"|"collection").
// v=1 stays decodable forever: unknown keys are ignored, invalid values fall back to defaults.
// An uploaded background is never in the hash.
//
// SYNC RISK: renderCardHtml() re-implements src/Bevel.SocialCards/Components/DefaultSocialCard.razor in JS (a Razor template
// cannot run in a browser). If that template's markup changes, change renderCardHtml too. Task 29 adds a test that compares them.

// ---------------------------------------------------------------- helpers

/** Escape text for an HTML text node or a double-quoted attribute. */
export function escapeHtml(s) {
    const map = {"&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"};
    return String(s).replace(/[&<>"']/g, (c) => map[c]);
}

function escapeQuoted(s, extraControls) {
    let out = "";
    for (const ch of String(s)) {
        const c = ch.codePointAt(0);
        if (ch === "\\") out += "\\\\";
        else if (ch === '"') out += '\\"';
        else if (ch === "\n") out += "\\n";
        else if (ch === "\r") out += "\\r";
        else if (ch === "\t") out += "\\t";
        else if (c < 0x20 || c === 0x7f || c === 0x2028 || c === 0x2029 || (extraControls && c === 0x85)) out += "\\u" + c.toString(16).padStart(4, "0");
        else out += ch;
    }
    return out;
}

/** Escape text for the inside of a C# regular string literal. */
export const csString = (s) => escapeQuoted(s, false);

/** A double-quoted YAML scalar. */
export const yamlString = (s) => '"' + escapeQuoted(s, true) + '"';

function toBase64Url(text) {
    let bin = "";
    for (const b of new TextEncoder().encode(text)) bin += String.fromCharCode(b);
    return btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function fromBase64Url(text) {
    const b64 = text.replace(/-/g, "+").replace(/_/g, "/");
    const bin = atob(b64 + "=".repeat((4 - (b64.length % 4)) % 4));
    return new TextDecoder("utf-8", {fatal: true}).decode(Uint8Array.from(bin, (c) => c.charCodeAt(0)));
}

const pascal = (s) => s.split(/[^A-Za-z0-9]+/).filter(Boolean).map((p) => p[0].toUpperCase() + p.slice(1)).join("");
const isPlainObject = (v) => v !== null && typeof v === "object" && !Array.isArray(v);
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

/** "#rgb", "#rrggbb", "rgb(…)", "transparent" → [r,g,b,a], or null. */
export function parseColor(value) {
    const v = String(value).trim().toLowerCase();
    let m = /^#([0-9a-f]{3,8})$/.exec(v);
    if (m) {
        let h = m[1];
        if (h.length === 3 || h.length === 4) h = [...h].map((c) => c + c).join("");
        if (h.length !== 6 && h.length !== 8) return null;
        return [parseInt(h.slice(0, 2), 16), parseInt(h.slice(2, 4), 16), parseInt(h.slice(4, 6), 16), h.length === 8 ? parseInt(h.slice(6, 8), 16) / 255 : 1];
    }
    m = /^rgba?\(\s*([\d.]+)%?\s*[, ]\s*([\d.]+)%?\s*[, ]\s*([\d.]+)%?\s*(?:[,/]\s*([\d.]+%?)\s*)?\)$/.exec(v);
    if (m) {
        const a = m[4] === undefined ? 1 : m[4].endsWith("%") ? parseFloat(m[4]) / 100 : parseFloat(m[4]);
        return [Math.min(255, +m[1]), Math.min(255, +m[2]), Math.min(255, +m[3]), a];
    }
    return v === "transparent" ? [0, 0, 0, 0] : null;
}

/** WCAG relative luminance of [r,g,b]. */
export function luminance([r, g, b]) {
    const f = (c) => {
        c /= 255;
        return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
    };
    return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
}

/** WCAG contrast ratio of two [r,g,b] colors. */
export function contrastRatio(a, b) {
    const la = luminance(a), lb = luminance(b);
    return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05);
}

// ---------------------------------------------------------------- settings model

export const COLOR_RE = /^(#[0-9a-fA-F]{3,8}|transparent|rgba?\(\s*[\d.]+%?\s*[, ]\s*[\d.]+%?\s*[, ]\s*[\d.]+%?\s*(?:[,/]\s*[\d.]+%?\s*)?\))$/;
const LENGTH_RE = /^\d{1,3}(\.\d+)?px$/;
const WEIGHT_RE = /^[1-9]00$/;
const FAMILY_RE = /^[\p{L}\p{N} _.-]{1,60}$/u;
const FILE_RE = /^[A-Za-z0-9 _.-]{1,80}$/;
export const TEMPLATE_NAME_RE = /^[a-z][a-z0-9-]{0,40}$/;
export const CLASS_RE = /^[A-Za-z_][A-Za-z0-9_]{0,60}$/;
export const DATE_RE = /^\d{4}-\d{2}-\d{2}$/;
export const MAX_TEXT = 400;

function validVar(kind, value) {
    if (typeof value !== "string") return false;
    if (kind === "color") return COLOR_RE.test(value);
    if (kind === "length") return LENGTH_RE.test(value);
    if (kind === "weight") return WEIGHT_RE.test(value);
    return false;
}

/** Typed layout defaults (bool / int / enum name) from bundle.layoutParams. */
export function layoutDefaults(bundle) {
    const out = {};
    for (const p of bundle.layoutParams) out[p.name] = p.type === "bool" ? p.default === "true" : p.type === "int" ? parseInt(p.default, 10) : p.default;
    return out;
}

export function dataDefaults(bundle) {
    const d = {};
    for (const f of bundle.dataFields) d[f.name] = f.name === "tags" ? f.default.split(",").map((t) => t.trim()).filter(Boolean) : f.default;
    return d;
}

export function defaultSettings(bundle) {
    return {
        style: bundle.defaultStyle,
        vars: {},
        font: "",
        customFont: {family: "", file: ""},
        layout: layoutDefaults(bundle),
        data: dataDefaults(bundle),
        template: "",
        templateClass: "",
        mapping: "single",
        bgName: "", // file name of an uploaded background; never in the hash
    };
}

/** Validate untrusted input (the hash, a test) onto the defaults. Unknown keys are ignored; bad values keep the default. */
export function normalize(raw, bundle) {
    const s = defaultSettings(bundle);
    if (!isPlainObject(raw)) return s;
    if (typeof raw.style === "string" && bundle.styles.some((x) => x.name === raw.style)) s.style = raw.style;
    if (isPlainObject(raw.vars)) {
        for (const v of bundle.variables) {
            if (v.kind === "font-family" || !(v.name in raw.vars)) continue;
            if (validVar(v.kind, raw.vars[v.name])) s.vars[v.name] = raw.vars[v.name];
        }
    }
    if (typeof raw.font === "string" && (raw.font === "custom" || bundle.fonts.some((f) => f.id === raw.font))) s.font = raw.font;
    if (isPlainObject(raw.customFont)) {
        const {family, file} = raw.customFont;
        if (typeof family === "string" && (family === "" || FAMILY_RE.test(family))) s.customFont.family = family;
        if (typeof file === "string" && (file === "" || FILE_RE.test(file))) s.customFont.file = file;
    }
    if (isPlainObject(raw.layout)) {
        for (const p of bundle.layoutParams) {
            const v = raw.layout[p.name];
            if (p.type === "bool" && typeof v === "boolean") s.layout[p.name] = v;
            else if (p.type === "int" && Number.isInteger(v) && v >= (p.min ?? 1) && v <= (p.max ?? 4)) s.layout[p.name] = v;
            else if (p.type === "enum" && typeof v === "string" && p.options.includes(v)) s.layout[p.name] = v;
        }
    }
    if (isPlainObject(raw.data)) {
        for (const key of ["title", "description", "siteName"]) {
            if (typeof raw.data[key] === "string") s.data[key] = raw.data[key].slice(0, MAX_TEXT);
        }
        if (typeof raw.data.date === "string" && (raw.data.date === "" || DATE_RE.test(raw.data.date))) s.data.date = raw.data.date;
        if (Array.isArray(raw.data.tags)) s.data.tags = raw.data.tags.filter((t) => typeof t === "string" && t.trim()).slice(0, 12).map((t) => t.slice(0, 40));
        if (["ltr", "rtl", "auto"].includes(raw.data.dir)) s.data.dir = raw.data.dir;
    }
    if (typeof raw.template === "string" && (raw.template === "" || TEMPLATE_NAME_RE.test(raw.template))) s.template = raw.template;
    if (typeof raw.templateClass === "string" && (raw.templateClass === "" || CLASS_RE.test(raw.templateClass))) s.templateClass = raw.templateClass;
    if (raw.mapping === "single" || raw.mapping === "collection") s.mapping = raw.mapping;
    if (typeof raw.bgName === "string" && FILE_RE.test(raw.bgName)) s.bgName = raw.bgName; // only set by code, never from the hash
    return s;
}

/** Hash text (without "#") holding only what differs from the defaults. */
export function encodeHash(settings, bundle) {
    const d = defaultSettings(bundle);
    const out = {};
    if (settings.style !== d.style) out.style = settings.style;
    if (Object.keys(settings.vars).length) out.vars = settings.vars;
    if (settings.font) out.font = settings.font;
    if (settings.font === "custom" && (settings.customFont.family || settings.customFont.file)) out.customFont = settings.customFont;
    const layout = {};
    for (const k of Object.keys(d.layout)) if (settings.layout[k] !== d.layout[k]) layout[k] = settings.layout[k];
    if (Object.keys(layout).length) out.layout = layout;
    const data = {};
    for (const k of Object.keys(d.data)) if (!same(settings.data[k], d.data[k])) data[k] = settings.data[k];
    if (Object.keys(data).length) out.data = data;
    if (settings.template) out.template = settings.template;
    if (settings.templateClass) out.templateClass = settings.templateClass;
    if (settings.mapping !== d.mapping) out.mapping = settings.mapping;
    return "v=1&s=" + toBase64Url(JSON.stringify(out));
}

/** Settings from "#v=1&s=…" (leading # optional). Anything invalid gives the defaults; never throws. */
export function decodeHash(hash, bundle) {
    try {
        const params = new URLSearchParams(String(hash || "").replace(/^#/, ""));
        if (params.get("v") !== "1" || !params.get("s")) return defaultSettings(bundle);
        const raw = JSON.parse(fromBase64Url(params.get("s")));
        if (isPlainObject(raw)) delete raw.bgName;
        return normalize(raw, bundle);
    } catch {
        return defaultSettings(bundle);
    }
}

// ---------------------------------------------------------------- sample text presets

export const SAMPLE_PRESETS = {
    "long-title": {
        label: "Long title",
        data: {
            title: "How we rebuilt our entire documentation pipeline around static output, Razor components and a very patient build server",
            description: "A long title is clamped to the number of lines you choose, then ends in an ellipsis.",
        },
    },
    arabic: {
        label: "Arabic (right to left)",
        font: "noto-sans-arabic",
        data: {
            title: "نشر المواقع الثابتة باستخدام ASP.NET Core",
            description: "يحوّل Bevel مكوّنات Razor وملفات Markdown إلى مواقع سريعة جاهزة للنشر.",
            dir: "rtl",
            tags: ["دليل", "بطاقات"],
        },
    },
    japanese: {
        label: "Japanese",
        font: "noto-sans-jp",
        data: {
            title: "ASP.NET Core で静的サイトを公開する",
            description: "Bevel は Razor コンポーネントと Markdown から、高速な静的サイトを作ります。",
            dir: "ltr",
            tags: ["ガイド", "ソーシャルカード"],
        },
    },
    emoji: {
        label: "Emoji",
        font: "twemoji",
        data: {
            title: "Launch day 🚀 ship it 👍",
            description: "Color emoji need an emoji font such as Twemoji Mozilla. ❤️ 🎉 💻",
            dir: "ltr",
            tags: ["🚀 launch", "🎉 news"],
        },
    },
};

// ---------------------------------------------------------------- CSS and preview document

/** Declarations of the first :root block, in order: [[name, value], …]. */
export function parseRoot(css) {
    const clean = css.replace(/\/\*[\s\S]*?\*\//g, "");
    const m = /:root\s*\{([\s\S]*?)\n\}/.exec(clean);
    const out = [];
    if (!m) return out;
    const re = /(--[a-z0-9-]+)\s*:\s*((?:[^;()]|\([^)]*\))+);/g;
    let d;
    while ((d = re.exec(m[1]))) out.push([d[1], d[2].trim()]);
    return out;
}

export const getStyle = (bundle, name) => bundle.styles.find((s) => s.name === name) || bundle.styles[0];
export const getFont = (bundle, id) => bundle.fonts.find((f) => f.id === id);

/** Facts about the chosen font (family, stack, files, how its @font-face is produced), or null for "style default". */
export function fontInfo(settings, bundle) {
    if (settings.font === "custom") {
        const family = settings.customFont.family.trim();
        if (!family) return null;
        const files = settings.customFont.file ? [{url: "", cardAssetPath: "fonts/" + settings.customFont.file, weight: "400"}] : [];
        return {id: "custom", family, stack: `Inter, "${family}", Arimo, sans-serif`, files, bundled: false, needsFontFace: true, fontFaceCss: ""};
    }
    const f = getFont(bundle, settings.font);
    if (!f) return null;
    return {id: f.id, family: f.family, stack: f.fontFamilyValue, files: f.files, bundled: f.bundled, needsFontFace: f.needsFontFace, fontFaceCss: f.fontFaceCss};
}

/** @font-face rules for the chosen font: generated like o.Fonts does, or the preset's own. Empty for the bundled Inter. */
export function fontFaceBlocks(settings, bundle) {
    const f = fontInfo(settings, bundle);
    if (!f || f.bundled) return "";
    if (f.needsFontFace) {
        return f.files.map((file) => {
            const weight = file.weight ? `\n  font-weight: ${file.weight};` : "";
            return `@font-face {\n  font-family: "${f.family}";\n  src: url("${bundle.cardAssetPrefix}${file.cardAssetPath}") format("woff2");${weight}\n}`;
        }).join("\n");
    }
    return (f.fontFaceCss.match(/@font-face\s*\{[^}]*\}/g) || []).join("\n");
}

/** Where the user must put the font file(s) of the chosen font: matches the emitted url() (served from wwwroot). Empty when none. */
export function fontFilePaths(settings, bundle) {
    const f = fontInfo(settings, bundle);
    if (!f || f.bundled) return [];
    return f.files.filter((file) => file.cardAssetPath).map((file) => "wwwroot/" + file.cardAssetPath);
}

/** One sentence telling users to copy the font file(s); empty when no file is needed. */
export function fontCopyNote(settings, bundle) {
    const paths = fontFilePaths(settings, bundle);
    if (!paths.length) return "";
    return `Copy the font ${paths.length > 1 ? "files" : "file"} to ${paths.join(" and ")} in your project. The @font-face url() points there.`;
}

/** The style's :root declarations plus the user's changes and the font stack, in final order. */
export function resolvedDecls(settings, bundle) {
    const map = new Map(parseRoot(getStyle(bundle, settings.style).css));
    for (const [k, v] of Object.entries(settings.vars)) map.set(k, v);
    const f = fontInfo(settings, bundle);
    if (f) map.set("--card-font-family", f.stack);
    return [...map];
}

/** The :root block appended to social-card.css. It repeats the preset's values so it still wins when loaded after the preset. */
export function overridesBlock(settings, bundle) {
    const lines = resolvedDecls(settings, bundle).map(([k, v]) => `  ${k}: ${v};`);
    return `/* Builder settings: style "${getStyle(bundle, settings.style).name}" plus your changes. */\n:root {\n${lines.join("\n")}\n}\n`;
}

/** The stylesheet to save as wwwroot/cards/social-card.css: the package base CSS plus the builder block. */
export function emitCss(settings, bundle) {
    const f = fontInfo(settings, bundle);
    let css = bundle.baseCss.replace(/\s+$/, "\n") + "\n" + overridesBlock(settings, bundle);
    // A preset font that brings its own @font-face (o.Fonts does not write it) lives in this stylesheet.
    if (f && !f.bundled && !f.needsFontFace) css += "\n" + fontFaceBlocks(settings, bundle) + "\n";
    return css;
}

/** The `dir` the card gets: "auto" looks at the text. */
export function resolveDir(settings) {
    if (settings.data.dir === "ltr" || settings.data.dir === "rtl") return settings.data.dir;
    return /[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFF]/.test(settings.data.title + settings.data.description) ? "rtl" : "ltr";
}

const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

/** "MMM d, yyyy", like SocialCardComponent.FormatDate (invariant culture). */
export function formatDate(iso) {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso || "");
    if (!m || +m[2] < 1 || +m[2] > 12) return "";
    return `${MONTHS[+m[2] - 1]} ${+m[3]}, ${m[1]}`;
}

const LOGO_CLASS = {TopLeft: "social-card--logo-top-left", TopRight: "social-card--logo-top-right", BottomRight: "social-card--logo-bottom-right"};

/** The card markup: a port of DefaultSocialCard.razor (SYNC RISK, see the file header). All user text is escaped. */
export function renderCardHtml(settings) {
    const l = settings.layout, d = settings.data, dir = resolveDir(settings);
    const logo = LOGO_CLASS[l.logoPosition] || "social-card--logo-none";
    const dateText = l.showDate ? formatDate(d.date) : "";
    const tags = l.showTags ? d.tags : [];
    let h = `<div class="social-card ${logo}" dir="${dir}" style="--card-title-lines:${l.titleMaxLines};--card-desc-lines:${l.descriptionMaxLines}">`;
    h += `<div class="social-card__accent"></div>`;
    if (l.logoPosition !== "None") h += `<div class="social-card__logo"></div>`;
    h += `<h1 class="social-card__title" dir="${dir}">${escapeHtml(d.title)}</h1>`;
    if (d.description.trim()) h += `<p class="social-card__description" dir="${dir}">${escapeHtml(d.description)}</p>`;
    if (l.showFooter) {
        h += `<div class="social-card__footer">`;
        if (d.siteName.trim()) h += `<span class="social-card__site">${escapeHtml(d.siteName)}</span>`;
        if (dateText) h += `<span class="social-card__date">${escapeHtml(dateText)}</span>`;
        if (tags.length) h += `<div class="social-card__tags">${tags.map((t) => `<span class="social-card__tag">${escapeHtml(t)}</span>`).join("")}</div>`;
        h += `</div>`;
    }
    return h + `</div>`;
}

/**
 * The preview document, built from the same pieces that are emitted (package base CSS, the style, the builder block, the font
 * rules) with package-internal URLs pointed at this docs site. `opts.base` is the site path base ("" or "/bevel");
 * `opts.backgroundUrl` is an object URL for an uploaded background.
 */
export function buildPreviewDoc(settings, bundle, opts = {}) {
    const base = opts.base || "";
    const style = getStyle(bundle, settings.style);
    let css = `:root{--card-width:${bundle.width}px;--card-height:${bundle.height}px}\n${bundle.baseCss}\n${style.css}\n${overridesBlock(settings, bundle)}`;
    const faces = fontFaceBlocks(settings, bundle);
    if (faces) css += "\n" + faces + "\n";
    // The bundled Inter lives inside the package; the preview uses the docs site's copy.
    const inter = bundle.fonts.find((x) => x.bundled);
    if (inter) css += `\n@font-face{font-family:"Inter";src:url("${base}${inter.files[0].url}") format("woff2");font-weight:100 900}\n`;
    if (style.backgroundCardPath && style.backgroundUrl) css = css.split(style.backgroundCardPath).join(base + style.backgroundUrl);
    for (const font of bundle.fonts) {
        for (const file of font.files) {
            if (file.cardAssetPath) css = css.split(bundle.cardAssetPrefix + file.cardAssetPath).join(base + file.url);
        }
    }
    if (opts.backgroundUrl) css += `\n:root:root,.social-card.social-card{--card-bg-image:url("${opts.backgroundUrl}")}\n`;
    css = css.replace(/<\/style/gi, "<\\/style");
    return `<!doctype html><html lang="en"><head><meta charset="utf-8"><style>\n${css}\n</style></head><body>${renderCardHtml(settings)}</body></html>`;
}

// ---------------------------------------------------------------- emit

/** Template class (and file) name: the class field, else the template name in PascalCase plus "Card", else SocialCard. */
export function templateClassName(settings) {
    if (settings.templateClass) return settings.templateClass;
    if (settings.template) return pascal(settings.template) + "Card";
    return "SocialCard";
}

/** The package template as a user file: the namespace line becomes a using (the file lives in the app's namespace). */
export function emitTemplate(bundle) {
    return bundle.template.replace("@namespace Bevel.SocialCards", "@using Bevel.SocialCards");
}

/** Layout members that differ from the built-in defaults. */
export function layoutOverrides(settings, bundle) {
    const d = layoutDefaults(bundle);
    return bundle.layoutParams.filter((p) => settings.layout[p.name] !== d[p.name]).map((p) => ({name: p.name, value: settings.layout[p.name], param: p}));
}

const upperFirst = (n) => n[0].toUpperCase() + n.slice(1);

function layoutCs(settings, bundle, indent) {
    const items = layoutOverrides(settings, bundle).map(({name, value, param}) =>
        `${upperFirst(name)} = ${param.type === "enum" ? `SocialCardLogoPosition.${value}` : String(value)}`);
    if (!items.length) return "";
    const pad = " ".repeat(indent);
    return `${pad}Layout = new SocialCardLayout\n${pad}{\n${items.map((i) => `${pad}    ${i},`).join("\n")}\n${pad}}`;
}

export function emitProgram(settings, bundle) {
    const f = fontInfo(settings, bundle);
    const cls = templateClassName(settings);
    const lines = ["builder.Services.AddBevelSocialCards(o =>", "{"];
    lines.push(`    o.Style = SocialCardStyles.${pascal(settings.style)};`);
    if (settings.bgName) lines.push(`    o.Background = "cards/${csString(settings.bgName)}";`);
    if (f && !f.bundled && f.needsFontFace) {
        for (const file of f.files) {
            lines.push("    o.Fonts.Add(new SocialCardFont(", `        "${csString(f.family)}",`, `        "wwwroot/${csString(file.cardAssetPath)}",`,
                `        Weight: "${csString(file.weight || "400")}"));`);
        }
    }
    lines.push('    o.Stylesheets.Add("cards/social-card.css");');
    lines.push(settings.template ? `    o.AddTemplate<${cls}>("${csString(settings.template)}");` : `    o.UseTemplate<${cls}>();`);
    const layout = layoutCs(settings, bundle, 8);
    if (layout) lines.push("    o.Defaults = new SocialCardData", "    {", layout, "    };");
    lines.push("});");
    return lines.join("\n");
}

function dateCs(iso) {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso || "");
    return m ? `new DateTimeOffset(${+m[1]}, ${+m[2]}, ${+m[3]}, 0, 0, 0, TimeSpan.Zero)` : "";
}

/** MapSocialCard (single page) or MapSocialCards (collection), with .UseTemplate<…>() when a template name is set. */
export function emitMapping(settings) {
    const d = settings.data;
    const useTemplate = settings.template ? `.UseTemplate<${templateClassName(settings)}>()` : "";
    const dirText = d.dir && d.dir !== "auto" ? d.dir : "";
    const members = [];
    if (settings.mapping === "collection") {
        members.push("Title = post.Title", "Description = post.Description");
        if (d.siteName.trim()) members.push(`SiteName = "${csString(d.siteName)}"`);
        members.push("Date = post.Date", "Tags = post.Tags");
        if (dirText) members.push(`Dir = "${csString(dirText)}"`);
        return `app.MapSocialCards<Post>(\n    "/cards/{Slug}.png",\n    (IPosts p) => p.Items,\n    post => post.Card ?? new SocialCardData\n    {\n${members.map((m) => `        ${m},`).join("\n")}\n    })${useTemplate};`;
    }
    members.push(`Title = "${csString(d.title)}"`);
    if (d.description.trim()) members.push(`Description = "${csString(d.description)}"`);
    if (d.siteName.trim()) members.push(`SiteName = "${csString(d.siteName)}"`);
    if (dateCs(d.date)) members.push(`Date = ${dateCs(d.date)}`);
    if (d.tags.length) members.push(`Tags = [${d.tags.map((t) => `"${csString(t)}"`).join(", ")}]`);
    if (dirText) members.push(`Dir = "${csString(dirText)}"`);
    return `app.MapSocialCard("/cards/home.png", _ => new SocialCardData\n{\n${members.map((m) => `    ${m},`).join("\n")}\n})${useTemplate};`;
}

/** The head snippet matching the mapping. */
export function emitMeta(settings) {
    return settings.mapping === "collection" ? `<SocialCardMeta Item="post" />` : `<SocialCardMeta Route="/cards/home.png" />`;
}

/** The optional `card:` front matter (per-page overrides recipe). */
export function emitYaml(settings, bundle) {
    const d = settings.data, lines = ["card:"];
    lines.push(`  title: ${yamlString(d.title)}`);
    if (d.description.trim()) lines.push(`  description: ${yamlString(d.description)}`);
    if (settings.template) lines.push(`  template: ${settings.template}`);
    if (d.tags.length) lines.push(`  tags: [${d.tags.map(yamlString).join(", ")}]`);
    if (d.dir && d.dir !== "auto") lines.push(`  dir: ${d.dir}`);
    const layout = layoutOverrides(settings, bundle);
    if (layout.length) {
        lines.push("  layout:");
        for (const {name, value, param} of layout) {
            lines.push(`    ${name}: ${param.type === "enum" ? value[0].toLowerCase() + value.slice(1) : String(value)}`);
        }
    }
    return lines.join("\n");
}

/** Every generated file. Pure: depends only on the settings and the bundle. */
export function emit(settings, bundle) {
    const f = fontInfo(settings, bundle);
    const faces = fontFaceBlocks(settings, bundle);
    const noFont = f && f.bundled ? "/* Inter is bundled with Bevel.SocialCards: no @font-face needed. */\n" : "/* No extra font selected: no @font-face needed. */\n";
    const copy = fontCopyNote(settings, bundle);
    const fontsText = faces ? (copy ? `/* ${copy} */\n` : "") + faces + "\n" : noFont;
    return {
        razor: {fileName: templateClassName(settings) + ".razor", language: "razor", text: emitTemplate(bundle)},
        css: {fileName: "social-card.css", language: "css", text: emitCss(settings, bundle)},
        fontFace: {fileName: "fonts.css", language: "css", text: fontsText},
        program: {fileName: "Program.cs", language: "csharp", text: emitProgram(settings, bundle)},
        mapping: {fileName: "Mapping.cs", language: "csharp", text: emitMapping(settings)},
        meta: {fileName: "Head.razor", language: "razor", text: emitMeta(settings)},
        yaml: {fileName: "front-matter.yml", language: "yaml", text: emitYaml(settings, bundle)},
    };
}

// ---------------------------------------------------------------- contrast

export const TITLE_MIN = 4.5, MUTED_MIN = 3;

/** Worst contrast of text (an [r,g,b,a]) against a set of background colors (flat color or gradient stops). */
export function colorContrast(text, backgrounds) {
    let worst = Infinity;
    for (const bg of backgrounds) worst = Math.min(worst, contrastRatio(text.slice(0, 3), bg.slice(0, 3)));
    return worst;
}

/** The background colors CSS alone decides: the gradient stops of --card-bg-image when it is a gradient, else --card-bg. */
export function backgroundColors(settings, bundle) {
    const decls = new Map(resolvedDecls(settings, bundle));
    const bgImage = decls.get("--card-bg-image") || "none";
    const out = [];
    if (/gradient\(/.test(bgImage) && !/url\(/.test(bgImage)) {
        for (const m of bgImage.matchAll(/#[0-9a-fA-F]{3,8}\b|rgba?\([^)]*\)/g)) {
            const c = parseColor(m[0]);
            if (c) out.push(c);
        }
    }
    if (!out.length) {
        const c = parseColor(decls.get("--card-bg") || "#fff");
        if (c) out.push(c);
    }
    return out;
}

/** The 1st percentile (worst 1%) of per-pixel contrast of `textRgb` over an ImageData rectangle. */
export function worstPixelContrast(textRgb, imageData, step = 3) {
    const ratios = [];
    const {data, width, height} = imageData;
    const lt = luminance(textRgb);
    for (let y = 0; y < height; y += step) {
        for (let x = 0; x < width; x += step) {
            const i = (y * width + x) * 4;
            const l = luminance([data[i], data[i + 1], data[i + 2]]);
            ratios.push((Math.max(l, lt) + 0.05) / (Math.min(l, lt) + 0.05));
        }
    }
    if (!ratios.length) return null;
    ratios.sort((a, b) => a - b);
    return ratios[Math.floor(ratios.length * 0.01)];
}

// ---------------------------------------------------------------- complete export (zip)

const CRC_TABLE = (() => {
    const t = new Uint32Array(256);
    for (let n = 0; n < 256; n++) {
        let c = n;
        for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
        t[n] = c >>> 0;
    }
    return t;
})();

/** CRC-32 (IEEE) of a Uint8Array, as an unsigned 32-bit number. */
export function crc32(bytes) {
    let c = 0xffffffff;
    for (let i = 0; i < bytes.length; i++) c = CRC_TABLE[(c ^ bytes[i]) & 0xff] ^ (c >>> 8);
    return (c ^ 0xffffffff) >>> 0;
}

// Fixed DOS timestamp 1980-01-01 00:00:00, so the same entries always give the same bytes.
const DOS_TIME = 0, DOS_DATE = (0 << 9) | (1 << 5) | 1;

/**
 * A ZIP archive (method 0, "store") as a Uint8Array. `entries` is [{path, data}] where data is a string (UTF-8 encoded) or a
 * Uint8Array. Paths use "/" and must be relative; names are UTF-8 (general purpose bit 11). Entries are written in the given
 * order. Pure and deterministic. Throws on an empty, absolute, "..", backslash or duplicate path, or a part over 4 GiB.
 */
export function createZip(entries) {
    const enc = new TextEncoder();
    const seen = new Set();
    const items = entries.map((e) => {
        const path = String(e.path);
        if (!path || path.startsWith("/") || path.includes("\\") || path.split("/").some((p) => p === "" || p === "." || p === "..")) throw new Error(`Invalid zip path: ${path}`);
        if (seen.has(path)) throw new Error(`Duplicate zip path: ${path}`);
        seen.add(path);
        const data = typeof e.data === "string" ? enc.encode(e.data) : e.data;
        if (!(data instanceof Uint8Array)) throw new Error(`Zip entry has no data: ${path}`);
        return {name: enc.encode(path), data, crc: crc32(data), offset: 0};
    });
    if (items.length > 0xffff) throw new Error("Too many zip entries.");
    let size = 22;
    for (const i of items) size += 30 + i.name.length + i.data.length + 46 + i.name.length;
    if (size > 0xffffffff) throw new Error("Zip too large.");
    const out = new Uint8Array(size), view = new DataView(out.buffer);
    let pos = 0;
    for (const i of items) {
        i.offset = pos;
        view.setUint32(pos, 0x04034b50, true);
        view.setUint16(pos + 4, 20, true); // version needed
        view.setUint16(pos + 6, 0x0800, true); // UTF-8 names
        view.setUint16(pos + 8, 0, true); // store
        view.setUint16(pos + 10, DOS_TIME, true);
        view.setUint16(pos + 12, DOS_DATE, true);
        view.setUint32(pos + 14, i.crc, true);
        view.setUint32(pos + 18, i.data.length, true);
        view.setUint32(pos + 22, i.data.length, true);
        view.setUint16(pos + 26, i.name.length, true);
        view.setUint16(pos + 28, 0, true);
        out.set(i.name, pos + 30);
        out.set(i.data, pos + 30 + i.name.length);
        pos += 30 + i.name.length + i.data.length;
    }
    const dirStart = pos;
    for (const i of items) {
        view.setUint32(pos, 0x02014b50, true);
        view.setUint16(pos + 4, 20, true); // made by
        view.setUint16(pos + 6, 20, true); // version needed
        view.setUint16(pos + 8, 0x0800, true);
        view.setUint16(pos + 10, 0, true);
        view.setUint16(pos + 12, DOS_TIME, true);
        view.setUint16(pos + 14, DOS_DATE, true);
        view.setUint32(pos + 16, i.crc, true);
        view.setUint32(pos + 20, i.data.length, true);
        view.setUint32(pos + 24, i.data.length, true);
        view.setUint16(pos + 28, i.name.length, true);
        // extra, comment, disk, internal attrs (2 bytes each) and external attrs stay 0
        view.setUint32(pos + 42, i.offset, true);
        out.set(i.name, pos + 46);
        pos += 46 + i.name.length;
    }
    view.setUint32(pos, 0x06054b50, true);
    view.setUint16(pos + 8, items.length, true);
    view.setUint16(pos + 10, items.length, true);
    view.setUint32(pos + 12, pos - dirStart, true);
    view.setUint32(pos + 16, dirStart, true);
    return out;
}

export const EXPORT_FOLDER = "social-card";

/** File name of the complete export: "social-card.zip", or "<template>-social-card.zip" for a named template. */
export function exportFileName(settings) {
    return (settings.template ? settings.template + "-" : "") + "social-card.zip";
}

const fence = (lang, text) => "```" + lang + "\n" + text.replace(/\s+$/, "") + "\n```\n";

/**
 * What goes into the complete export, without touching the network. Returns {fileName, folder, entries, notes}. Each entry is
 * {path, text} (generated), {path, url} (a same-origin docs-site file; url is root-relative, no PathBase) or {path, upload: true}
 * (the uploaded background, from memory). The layout mirrors a Bevel project, so every path the emitted code references
 * (o.Background, o.Fonts, the @font-face url()) exists in the zip, except a custom font file, which the builder only knows by name.
 */
export function planExport(settings, bundle, opts = {}) {
    const out = emit(settings, bundle);
    const f = fontInfo(settings, bundle);
    const folder = EXPORT_FOLDER;
    const entries = [];
    const text = (path, body) => entries.push({path: `${folder}/${path}`, text: body});
    text(`Components/${out.razor.fileName}`, out.razor.text);
    text("wwwroot/cards/social-card.css", out.css.text);
    const notes = [];
    const licenses = [];
    if (settings.bgName) {
        entries.push({path: `${folder}/wwwroot/cards/${settings.bgName}`, upload: true});
        notes.push(`Your background image \`${settings.bgName}\` is in wwwroot/cards/. You supplied it, so check that you may use and share it.`);
    } else if (getStyle(bundle, settings.style).imageBacked) {
        notes.push(`The "${settings.style}" style's background image is built into Bevel.SocialCards, so it is not in this folder.`);
    }
    if (f && !f.bundled) {
        if (f.id === "custom") {
            const file = settings.customFont.file ? `wwwroot/fonts/${settings.customFont.file}` : "(none named)";
            notes.push(`Custom font "${f.family}": the builder only knows its name, so the font file is not in this folder. Copy it to ${file} yourself and check its license.`);
        } else {
            for (const file of f.files) if (file.cardAssetPath) entries.push({path: `${folder}/wwwroot/${file.cardAssetPath}`, url: file.url});
            const preset = getFont(bundle, f.id);
            if (preset && preset.licenseUrl && !licenses.includes(preset.licenseUrl)) {
                licenses.push(preset.licenseUrl);
                entries.push({path: `${folder}/licenses/${preset.licenseUrl.split("/").pop()}`, url: preset.licenseUrl});
                notes.push(`${preset.label}: license text in licenses/${preset.licenseUrl.split("/").pop()}. Keep it with the font file.`);
            } else if (preset) {
                notes.push(`${preset.label} is licensed under the SIL Open Font License 1.1. Keep its license with the font file.`);
            }
            if (f.id === "twemoji") notes.push("Twemoji art is licensed CC-BY 4.0: give attribution (for example \"Emoji art: Twemoji, CC-BY 4.0\") wherever you publish cards that use it.");
        }
    }
    if (f && f.bundled) notes.push("Inter is bundled with Bevel.SocialCards (SIL Open Font License 1.1), so no font file is needed.");

    const steps = [
        "1. Copy the contents of this folder into your project (`Components/` and `wwwroot/` keep their places).",
        "2. Add the package: `dotnet add package Bevel.SocialCards`.",
        `3. Paste the registration into \`Program.cs\` (add \`using Bevel.SocialCards;\` at the top).`,
        "4. Paste the mapping below it, and adjust the route and data to your site.",
        "5. Add the meta tag to your page head so `og:image` and `twitter:image` point at the card.",
    ];
    const readme = [
        "# Social card", "",
        `Generated by the Bevel.SocialCards builder. Template class: \`${templateClassName(settings)}\`.`, "",
        "## Steps", "", ...steps, "",
        "## Program.cs registration", "", fence("csharp", out.program.text),
        "## Card mapping", "", fence("csharp", out.mapping.text),
        "## Page head", "", fence("razor", out.meta.text),
        "## Optional front matter", "",
        "Only if you follow the per-page overrides recipe (a `Card` property filled from front matter):", "", fence("yaml", out.yaml.text),
        "## Re-open this design", "",
        opts.shareUrl ? opts.shareUrl : "Open the builder and use \"Copy share link\" to get a link that restores these settings.", "",
        "An uploaded background is not part of the link.", "",
        "## Licenses and notes", "",
        ...(notes.length ? notes.map((n) => `- ${n}`) : ["- This card uses only built-in fonts and images."]), "",
    ].join("\n");
    text("README.md", readme);
    return {fileName: exportFileName(settings), folder, entries, notes};
}
