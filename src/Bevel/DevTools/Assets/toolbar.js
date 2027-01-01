// Bevel dev tools toolbar (Development only). Vanilla JS, one custom element with a closed Shadow DOM.
// Security rules: the DOM is built with createElement/createElementNS + textContent/setAttribute only; no HTML
// string is ever parsed; links must be http(s) or site-relative. Panel data is untrusted text.
const SCRIPT = document.querySelector("script[data-bevel-devtools]");
const KEY = "bevel.devtools.toolbar";
const SVG = "http://www.w3.org/2000/svg";

// ---- tiny DOM helpers -------------------------------------------------------------------------------------------
function el(tag, attrs, ...kids) {
  const e = document.createElement(tag);
  if (attrs) for (const k of Object.keys(attrs)) { if (attrs[k] != null && attrs[k] !== false) e.setAttribute(k, attrs[k] === true ? "" : String(attrs[k])); }
  for (const k of kids) if (k != null) e.append(k instanceof Node ? k : document.createTextNode(String(k)));
  return e;
}
function sv(tag, attrs) {
  const e = document.createElementNS(SVG, tag);
  for (const k of Object.keys(attrs)) e.setAttribute(k, attrs[k]);
  return e;
}
// The Bevel gem (docs/Bevel.Docs/wwwroot/img/bevel-gem.svg) as data: [points, fill].
const GEM = [
  ["84 20 172 20 154 60 102 60", "#FFEAA6"], ["172 20 216 64 176 82 154 60", "#FFC21A"],
  ["216 64 216 192 176 174 176 82", "#C77A00"], ["216 192 172 236 154 196 176 174", "#C77A00"],
  ["172 236 84 236 102 196 154 196", "#C77A00"], ["84 236 40 192 80 174 102 196", "#FFC21A"],
  ["40 192 40 64 80 82 80 174", "#FFEAA6"], ["40 64 84 20 102 60 80 82", "#FFEAA6"],
  ["102 60 154 60 176 82 176 174 154 196 102 196 80 174 80 82", "#FFC21A"]
];
function gem(cls) {
  const s = sv("svg", { viewBox: "0 0 256 256", "aria-hidden": "true", class: cls });
  const g = sv("g", { "stroke": "#16161D", "stroke-width": "12", "stroke-linejoin": "bevel" });
  for (const [pts, fill] of GEM) g.append(sv("polygon", { points: pts, fill }));
  g.append(sv("polygon", { points: "84 20 172 20 216 64 216 192 172 236 84 236 40 192 40 64", fill: "none" }));
  s.append(g);
  return s;
}
const ICONS = { // 24x24 crisp geometric icons
  routes: "M4 6h16M4 12h16M4 18h10",
  diagnostics: "M4 4h16v16H4zM8 9h8M8 14h5",
  schema: "M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z",
  data: "M5 5h14v14H5zM9 9h6M9 13h6",
  warning: "M12 3l10 18H2zM12 10v5M12 18v.5",
  search: "M10 4a6 6 0 100 12 6 6 0 000-12zM15 15l6 6",
  card: "M3 5h18v14H3zM3 14l5-4 4 3 3-2 6 5",
  build: "M7 3v18M7 7a3 3 0 100 .1M17 7a3 3 0 100 .1M17 10c0 5-10 3-10 8",
  open: "M14 4h6v6M20 4L10 14M18 13v6H5V6h6",
  close: "M5 5l14 14M19 5L5 19",
  minimize: "M5 19h14",
  move: "M4 12h16M8 8l-4 4 4 4M16 8l4 4-4 4",
  gem: "M6 3h12l4 6-10 12L2 9z",
  edit: "M4 20h4l10.5-10.5-4-4L4 16v4zM13.5 6.5l4 4",
  up: "M12 19V5M6 11l6-6 6 6",
  down: "M12 5v14M6 13l6 6 6-6"
};
function icon(name) {
  const s = sv("svg", { viewBox: "0 0 24 24", "aria-hidden": "true", class: "tb-icon" });
  s.append(sv("path", { d: ICONS[name] || ICONS.data }));
  return s;
}
function iconFor(id) {
  if (/structureddata|schema|json/.test(id)) return "schema";
  if (/diagnostic/.test(id)) return "diagnostics";
  if (/pagefind|search/.test(id)) return "search";
  if (/social|card/.test(id)) return "card";
  if (/route/.test(id)) return "routes";
  if (/build/.test(id)) return "build";
  return "data";
}
function shortBuild(summary) {
  if (!summary) return "build";
  const first = summary.split("\u00b7")[0].trim();
  return first.length > 10 ? first.slice(0, 10) : (first || "build");
}
function hasPositiveCount(c) {
  return c != null && Number.isFinite(Number(c)) && Number(c) > 0;
}
function safeHref(h) {
  if (typeof h !== "string" || h.length > 2048) return null;
  if (/^https?:\/\//i.test(h)) return h;
  if (h[0] === "/" && h[1] !== "/" && h[1] !== "\\") return h;
  return null;
}
function safePath(h) {
  if (typeof h !== "string" || h.length > 2048 || h[0] !== "/" || h[1] === "/" || /[\\\s]/.test(h)) return null;
  return h;
}
const TONES = new Set(["neutral", "success", "info", "warning", "error"]);
function tone(t) { return TONES.has(t) ? t : "neutral"; }
function badge(text, t) { return el("span", { class: "bv-badge bv-badge--" + tone(t) }, text); }

// ---- generic block renderers (shared shape with the server-rendered page) --------------------------------------
function anchor(text, href) {
  const h = safeHref(href);
  if (!h) return document.createTextNode(text);
  const a = el("a", { href: h, class: "bv-link", rel: "noopener noreferrer" }, text);
  if (/^https?:/i.test(h)) a.setAttribute("target", "_blank");
  return a;
}
function cellNode(c) {
  if (c.kind === "link") return anchor(c.text, c.href);
  if (c.kind === "badge") return badge(c.text, c.tone);
  if (c.kind === "code") return el("span", { class: "bv-cell-code" }, c.text);
  return document.createTextNode(c.text);
}
function intOrNull(v) { return Number.isInteger(v) && v > 0 && v < 20000 ? v : null; }
// A broken image: swap the figure contents for a short message plus the URL as a link (DOM APIs only).
function watchBroken(img, fig, src) {
  const swap = () => {
    const keep = fig.querySelector("figcaption");
    fig.textContent = "";
    const cur = safePath(img.getAttribute("src")) || src;
    fig.append(el("p", { class: "bv-img-error" }, "Could not load the image. ", anchor(cur, cur)));
    if (keep) fig.append(keep);
  };
  img.addEventListener("error", swap, { once: true });
  if (img.complete && img.naturalWidth === 0 && img.getAttribute("src")) swap();
}
// An image thumbnail: a link around a lazy <img>; clicking opens the image full size in a new tab.
function thumb(im, small) {
  const src = safePath(im.src);
  if (!src) return null;
  const fig = el("figure", { class: small ? "bv-fig bv-fig--small" : "bv-fig" });
  const a = el("a", { class: "bv-img", href: src, target: "_blank", rel: "noopener noreferrer", "aria-label": "Open image in a new tab: " + (im.alt || "") });
  const w = intOrNull(im.width), h = intOrNull(im.height);
  const img = el("img", { src, alt: im.alt || "", loading: "lazy", decoding: "async", width: w, height: h });
  a.append(img);
  fig.append(a);
  if (im.caption) fig.append(el("figcaption", null, im.caption));
  watchBroken(img, fig, src);
  return fig;
}
function renderBlock(b, ctx) {
  const wrap = el("div", { class: "bv-block" });
  if (b.title) wrap.append(el("p", { class: "bv-label bv-block-title" }, b.title));
  switch (b.kind) {
    case "text": wrap.append(el("p", { class: "bv-text" }, b.text)); break;
    case "code": wrap.append(el("pre", { class: "bv-code" }, b.text)); break;
    case "keyValues": {
      const dl = el("dl", { class: "bv-kv" });
      for (const r of b.rows || []) dl.append(el("dt", null, r.label), el("dd", null, r.href ? anchor(r.value, r.href) : r.value));
      wrap.append(dl); break;
    }
    case "badges": {
      const ul = el("ul", { class: "bv-badges" });
      for (const x of b.badges || []) ul.append(el("li", null, badge(x.text, x.tone)));
      wrap.append(ul); break;
    }
    case "links": {
      const ul = el("ul", { class: "bv-links" });
      for (const x of b.links || []) ul.append(el("li", null, anchor(x.text, x.href)));
      wrap.append(ul); break;
    }
    case "pageHead": {
      if (PAGE_MODE) { wrap.append(el("p", { class: "bv-text" }, b.variant === "socialImage" ? "Open the page to see the card it uses in the toolbar." : "Open the page to see its head tags in the toolbar.")); break; }
      wrap.append(b.variant === "socialImage" ? pageHeadImage(ctx || {}, Array.isArray(b.localCardPaths) ? b.localCardPaths.filter(x => typeof x === "string").slice(0, 64) : []) : pageHeadMeta(ctx || {}));
      break;
    }
    case "image": { const f = thumb(b, false); if (f) wrap.append(f); break; }
    case "imageGrid": {
      const ul = el("ul", { class: "bv-imggrid" });
      for (const x of b.images || []) { const f = thumb(x, true); if (f) ul.append(el("li", null, f)); }
      wrap.append(ul); break;
    }
    case "itemList": {
      const ul = el("ul", { class: "bv-items" });
      for (const it of b.items || []) {
        const li = el("li", { class: "bv-item" });
        if (it.badge || it.code || it.link) {
          const head = el("div", { class: "bv-item-head" });
          if (it.badge) head.append(badge(it.badge.text, it.badge.tone));
          if (it.code) head.append(el("span", { class: "bv-item-code" }, it.code));
          if (it.link) head.append(el("span", { class: "bv-item-link" }, anchor(it.link.text + " \u2197", it.link.href)));
          li.append(head);
        }
        li.append(el("p", { class: "bv-item-title" }, it.title));
        if (it.text) li.append(el("p", { class: "bv-item-text" }, it.text));
        if (it.meta) li.append(el("p", { class: "bv-item-meta" }, it.meta));
        ul.append(li);
      }
      wrap.append(ul); break;
    }
    case "table": {
      // The toolbar card is narrow: every table is stacked as "Label: value" pairs so nothing overflows horizontally.
      if (ctx && ctx.stacked) {
        const stack = el("div", { class: "bv-stack" });
        const cols = b.columns || [];
        for (const row of b.rows || []) {
          const r = el("div", { class: "bv-stack-row" });
          row.forEach((c, i) => {
            if (c.text === "" && c.kind !== "badge") return;
            r.append(el("div", { class: "bv-stack-pair" }, el("span", { class: "bv-stack-label" }, cols[i] || ""), el("span", { class: "bv-stack-value" }, cellNode(c))));
          });
          stack.append(r);
        }
        wrap.append(stack); break;
      }
      const table = el("table", { class: "bv-table" });
      const tr = el("tr");
      for (const c of b.columns || []) tr.append(el("th", { scope: "col" }, c));
      table.append(el("thead", null, tr));
      const body = el("tbody");
      for (const row of b.rows || []) {
        const r = el("tr");
        for (const c of row) {
          const td = el("td");
          td.append(cellNode(c));
          r.append(td);
        }
        body.append(r);
      }
      table.append(body);
      wrap.append(el("div", { class: "bv-tablewrap" }, table)); break;
    }
    default: wrap.append(el("p", { class: "bv-text" }, "Unsupported block."));
  }
  return wrap;
}

// ---- page head: read IN THE BROWSER from the page the toolbar is injected into ----------------------------------
// Nothing read here is sent anywhere or stored. The page is hostile input: bounded work (nodes, attribute and script sizes,
// scripts parsed, bytes, output), textContent only, controls and bidi characters escaped, and no parsed key or value is ever
// used as an attribute name, a property to merge, or a function to call. Values reflect the current DOM.
const PAGE_MODE = !!SCRIPT && SCRIPT.dataset.mode === "page";
const DOC = document; // captured reference
const HEAD_MAX_NODES = 300, ATTR_MAX = 2048, LD_MAX_SCRIPTS = 8, LD_MAX_ONE = 64 * 1024, LD_MAX_TOTAL = 256 * 1024;
const LD_MAX_OUT = 32 * 1024, LD_MAX_DEPTH = 32, LD_MAX_NODES = 20000, SHOW_MAX = 500, ENTRY_MAX = 120, SCAN_MEMO_MS = 1000;
const META_NAMES = new Set(["description", "robots", "viewport", "theme-color", "generator", "author", "keywords"]);
// eslint-disable-next-line no-control-regex
const UNSAFE = /[\u0000-\u001f\u007f-\u009f\u00ad\u061c\u180e\u200b-\u200f\u2028-\u202e\u2060-\u206f\ufeff\ufff9-\ufffb]/g;
function esc(s) { return String(s).replace(UNSAFE, c => "\u27e8U+" + c.charCodeAt(0).toString(16).toUpperCase().padStart(4, "0") + "\u27e9"); }
// Every page-derived string shown in the toolbar goes through here (or showVal): bounded, URLs reduced, controls escaped.
function show(s, max) { return esc(reduceText(String(s), max || SHOW_MAX)); }
// N2-style reduction of a URL-like string for DISPLAY: scheme://host[:port]/path, or /path. Userinfo, query and fragment are
// dropped (a "?\u2026" marker says something was removed). Returns null when the value is not URL-like.
const URL_MAX = 300;
function reduceUrl(v) {
  if (typeof v !== "string") return null;
  const t = v.length > ATTR_MAX ? v.slice(0, ATTR_MAX) : v;
  let out = null, removed = false;
  if (/^https?:\/\//i.test(t)) {
    try {
      const u = new URL(t);
      removed = !!(u.search || u.hash);
      out = u.origin + u.pathname;
    } catch { return "(unreadable URL)"; }
  } else if (t[0] === "/" && t[1] !== "/" && !/\s/.test(t)) {
    const cut = t.search(/[?#]/);
    removed = cut >= 0;
    out = cut >= 0 ? t.slice(0, cut) : t;
  } else return null;
  if (out.length > URL_MAX) out = out.slice(0, URL_MAX) + "\u2026";
  return out + (removed ? "?\u2026" : "");
}
// URLs embedded in prose ("See https://u:p@x/p?token=..."): every scheme://... run is reduced like a whole URL. The text is
// truncated to `max` FIRST, so the scan is linear over at most a few hundred characters.
const EMBEDDED_URL = /[a-z][a-z0-9+.-]{0,30}:\/\/[^\s"'<>]+/gi;
function reduceText(v, max) {
  const whole = reduceUrl(v);
  if (whole !== null) return whole;
  const t = v.length > max ? v.slice(0, max) + "\u2026" : v;
  return t.replace(EMBEDDED_URL, m => (/^https?:/i.test(m) ? reduceUrl(m) : null) ?? (m.slice(0, m.indexOf(":")) + "://\u2026"));
}
// A value for display: URLs (whole or embedded) are reduced, everything is truncated and has controls and bidi characters escaped.
function showVal(v, max) { return esc(reduceText(String(v), max || SHOW_MAX)); }
function headOf() {
  try { return Object.getOwnPropertyDescriptor(Document.prototype, "head").get.call(DOC); } catch { return null; }
}
function attr(e, n) { const v = e.getAttribute(n); return v !== null && v.length <= ATTR_MAX ? v : null; }
// Text of an element, or null when it is larger than `max` (checked on the text nodes' lengths BEFORE any copy).
function boundedText(e, max) {
  let sum = 0, nodes = 0;
  for (let c = e.firstChild; c; c = c.nextSibling) {
    if (++nodes > 200) return null;
    if (c.nodeType !== 3 && c.nodeType !== 4) continue;
    sum += c.data.length;
    if (sum > max) return null;
  }
  let out = "";
  for (let c = e.firstChild; c; c = c.nextSibling) if (c.nodeType === 3 || c.nodeType === 4) out += c.data;
  return out;
}
let _scan = null, _scanAt = 0;
function scanHead() {
  const now = Date.now();
  if (_scan && now - _scanAt < SCAN_MEMO_MS) return _scan;
  const r = { title: null, meta: [], links: [], ld: [], inspected: 0, capped: false, ldSkipped: 0 };
  const head = headOf();
  if (head) {
    const kids = head.children, n = Math.min(kids.length, HEAD_MAX_NODES);
    r.capped = kids.length > HEAD_MAX_NODES;
    let bytes = 0;
    for (let i = 0; i < n; i++) {
      const e = kids[i];
      r.inspected++;
      const tag = e.localName;
      if (tag === "title") {
        if (r.title === null) { const t = boundedText(e, 4096); r.title = t === null ? "" : t; }
      } else if (tag === "meta") {
        if (r.meta.length >= ENTRY_MAX) continue;
        const name = attr(e, "name"), prop = attr(e, "property"), content = attr(e, "content");
        if (content === null) continue;
        const nl = name ? name.toLowerCase() : null, pl = prop ? prop.toLowerCase() : null;
        if (nl && (META_NAMES.has(nl) || nl.startsWith("twitter:"))) r.meta.push({ k: nl, v: content });
        else if (pl && pl.startsWith("og:")) r.meta.push({ k: pl, v: content });
      } else if (tag === "link") {
        if (r.links.length >= ENTRY_MAX) continue;
        const rel = attr(e, "rel"), href = attr(e, "href");
        if (rel === null || href === null) continue;
        const tokens = rel.toLowerCase().split(/\s+/);
        const kind = tokens.includes("canonical") ? "canonical" : tokens.includes("alternate") ? "alternate" : tokens.includes("manifest") ? "manifest" : tokens.includes("icon") ? "icon" : null;
        if (kind) r.links.push({ k: kind, v: href, lang: attr(e, "hreflang") });
      } else if (tag === "script") {
        const type = attr(e, "type");
        if (!type || type.trim().toLowerCase() !== "application/ld+json") continue;
        if (r.ld.length >= LD_MAX_SCRIPTS) { r.ldSkipped++; continue; }
        if (bytes >= LD_MAX_TOTAL) { r.ld.push({ state: "large" }); continue; }
        const text = boundedText(e, LD_MAX_ONE);
        if (text === null) { r.ld.push({ state: "large" }); bytes += LD_MAX_ONE; continue; }
        bytes += text.length;
        r.ld.push(parseLd(text));
      }
    }
  }
  _scan = r; _scanAt = now;
  return r;
}
// JSON-LD: parse in try/catch, verify depth and size iteratively, then format with a bounded writer.
function parseLd(src) {
  let v;
  try { v = JSON.parse(src); } catch { return { state: "bad" }; }
  const stack = [[v, 1]];
  let count = 0;
  while (stack.length) {
    const [x, d] = stack.pop();
    if (++count > LD_MAX_NODES) return { state: "large" };
    if (d > LD_MAX_DEPTH) return { state: "deep" };
    if (x !== null && typeof x === "object") for (const k of Object.keys(x)) stack.push([x[k], d + 1]);
  }
  const text = formatJson(v);
  const types = [];
  const collect = n => { const ty = n && typeof n === "object" && !Array.isArray(n) ? n["@type"] : null; if (typeof ty === "string") types.push(ty); else if (Array.isArray(ty)) for (const q of ty) if (typeof q === "string") types.push(q); };
  const g = v && typeof v === "object" && !Array.isArray(v) ? v["@graph"] : null;
  if (Array.isArray(g)) { for (let i = 0; i < Math.min(g.length, 50); i++) collect(g[i]); } else if (Array.isArray(v)) { for (let i = 0; i < Math.min(v.length, 50); i++) collect(v[i]); } else collect(v);
  return { state: "ok", text, types: types.slice(0, 20).map(s => show(s, 40)) };
}
// Bounded pretty-printer (output capped at 32 KB of escaped text, never stringify-then-truncate).
function formatJson(v) {
  const w = { out: [], len: 0, full: false };
  fmt(v, 0, w);
  if (w.full) w.out.push("\n\u2026 (truncated)");
  return w.out.join("");
}
function put(w, s) {
  if (w.full) return;
  if (w.len + s.length > LD_MAX_OUT) { w.out.push(s.slice(0, Math.max(0, LD_MAX_OUT - w.len))); w.len = LD_MAX_OUT; w.full = true; return; }
  w.out.push(s); w.len += s.length;
}
function fmt(v, depth, w) {
  if (w.full) return;
  if (v === null || typeof v !== "object") {
    if (typeof v === "string") put(w, esc(JSON.stringify(reduceText(v, 300))));
    else put(w, String(v));
    return;
  }
  const pad = "  ".repeat(depth + 1), end = "  ".repeat(depth);
  if (Array.isArray(v)) {
    if (!v.length) { put(w, "[]"); return; }
    put(w, "[\n");
    for (let i = 0; i < v.length && !w.full; i++) { put(w, pad); fmt(v[i], depth + 1, w); put(w, i + 1 < v.length ? ",\n" : "\n"); }
    put(w, end + "]");
    return;
  }
  const keys = Object.keys(v);
  if (!keys.length) { put(w, "{}"); return; }
  put(w, "{\n");
  for (let i = 0; i < keys.length && !w.full; i++) {
    const k = keys[i];
    put(w, pad + esc(JSON.stringify(reduceText(k, 100))) + ": ");
    fmt(v[k], depth + 1, w);
    put(w, i + 1 < keys.length ? ",\n" : "\n");
  }
  put(w, end + "}");
}
// Strict site-relative path: no traversal (raw or encoded), no //, no backslash, only URL path characters.
function strictPath(p) {
  return typeof p === "string" && p.length > 0 && p.length <= ATTR_MAX && p[0] === "/" && p[1] !== "/" &&
    /^\/[A-Za-z0-9\-._~!$&'()*+,;=:@%/]*$/.test(p) && !/%(2e|2f|5c|00)/i.test(p) &&
    !p.split("/").some(s => s === "." || s === "..");
}
// Classify an image URL from the page: "own" (loadable path on this origin), "remote" (text only) or "bad".
// Query and fragment are removed before display and before loading.
function classifyImage(raw, allow) {
  const bad = { kind: "bad" };
  if (typeof raw !== "string" || raw.length === 0 || raw.length > ATTR_MAX) return bad;
  if (/[\u0000-\u0020\u007f-\u009f\\]/.test(raw) || /%(2e|2f|5c|00)/i.test(raw) || /(^|\/)\.{1,2}(\/|\?|#|$)/.test(raw)) return bad;
  let u;
  try {
    if (raw[0] === "/") { if (raw[1] === "/") return bad; u = new URL(raw, location.origin); }
    else if (/^https?:\/\//i.test(raw)) u = new URL(raw);
    else return bad;
  } catch { return bad; }
  if ((u.protocol !== "http:" && u.protocol !== "https:") || u.username || u.password) return bad;
  const path = u.pathname;
  const display = u.origin + path;
  if (u.origin === location.origin) return strictPath(path) ? { kind: "own", path, display } : bad;
  const so = SCRIPT && SCRIPT.dataset.siteOrigin;
  if (so) {
    let site = null;
    try { site = new URL(so).origin; } catch { site = null; }
    const sp = (SCRIPT.dataset.sitePath || "").replace(/\/+$/, "");
    const base = (SCRIPT.dataset.pathBase || "").replace(/\/+$/, "");
    if (site && site === u.origin) {
      if (sp !== "") {
        // The deployed site path is known: remap only inside it, at a path segment boundary.
        if (path === sp || path.startsWith(sp + "/")) {
          const final = base + (path.slice(sp.length) || "/");
          if (strictPath(final)) return { kind: "own", path: final, display };
        }
      } else if (Array.isArray(allow) && allow.includes(path) && strictPath(path)) {
        // The deployed path is unknown: only a card route this server generates (exact match) is loaded locally.
        const final = base + path;
        if (strictPath(final)) return { kind: "own", path: final, display };
      }
      return { kind: "production", display };
    }
  }
  return { kind: "remote", display };
}
function stackRow(label, valueNode) {
  return el("div", { class: "bv-stack-row" }, el("div", { class: "bv-stack-pair" }, el("span", { class: "bv-stack-label" }, label), el("span", { class: "bv-stack-value" }, valueNode)));
}
function firstMeta(scan, k) { for (const m of scan.meta) if (m.k === k) return m.v; return null; }
function check(tone, text) { return { tone, text }; }
function seoChecks(scan) {
  const out = [];
  const t = scan.title;
  if (t === null || t.trim() === "") out.push(check("warning", "The page has no <title>."));
  else { const n = t.trim().length; out.push(n < 10 || n > 60 ? check("warning", "The title is " + n + " characters; aim for 10 to 60.") : check("success", "The title is " + n + " characters.")); }
  const d = firstMeta(scan, "description");
  if (d === null || d.trim() === "") out.push(check("warning", "The page has no meta description."));
  else { const n = d.trim().length; out.push(n < 50 || n > 160 ? check("warning", "The description is " + n + " characters; aim for 50 to 160.") : check("success", "The description is " + n + " characters.")); }
  const canon = scan.links.filter(l => l.k === "canonical");
  if (canon.length === 0) out.push(check("warning", "The page has no canonical link."));
  else if (canon.length > 1) out.push(check("warning", "The page has " + canon.length + " canonical links; use exactly one."));
  else { let ok = false; try { const u = new URL(canon[0].v); ok = (u.protocol === "http:" || u.protocol === "https:") && /^https?:\/\//i.test(canon[0].v); } catch { ok = false; } out.push(ok ? check("success", "The canonical link is an absolute URL.") : check("warning", "The canonical link is not an absolute http(s) URL.")); }
  for (const k of ["og:title", "og:description", "og:image"]) { const v = firstMeta(scan, k); out.push(v === null || v.trim() === "" ? check("warning", k + " is missing.") : check("success", k + " is present.")); }
  const img = firstMeta(scan, "og:image");
  if (img !== null && img.trim() !== "") { let abs = false; try { abs = /^https?:\/\//i.test(img) && !!new URL(img); } catch { abs = false; } out.push(abs ? check("success", "og:image is an absolute URL.") : check("warning", "og:image is not an absolute URL.")); }
  out.push(firstMeta(scan, "twitter:card") === null ? check("warning", "twitter:card is missing.") : check("success", "twitter:card is present."));
  const robots = firstMeta(scan, "robots");
  if (robots !== null && /noindex/i.test(robots)) out.push(check("warning", "This page asks search engines not to index it."));
  const bad = scan.ld.filter(x => x.state !== "ok").length;
  if (scan.ld.length) out.push(bad ? check("warning", bad + " of " + scan.ld.length + " JSON-LD script(s) could not be read.") : check("success", scan.ld.length + " JSON-LD script(s) parse."));
  return out;
}
const LD_MSG = { bad: "This script is not valid JSON.", large: "This script is too large to show.", deep: "This script is nested too deeply to show." };
function pageHeadMeta(ctx) {
  const scan = scanHead();
  if (ctx.host) ctx.host.setAttribute("data-head-tags", String(scan.inspected));
  const wrap = el("div", { class: "bv-pagehead" });
  wrap.append(el("p", { class: "bv-label bv-block-title" }, "Current page (as loaded in your browser)"));
  const all = seoChecks(scan);
  const problems = all.filter(c => c.tone !== "success"), passes = all.filter(c => c.tone === "success");
  wrap.append(el("p", { class: "bv-label bv-block-title" }, "SEO checks \u00b7 " + passes.length + " of " + all.length + " pass"));
  if (problems.length) {
    const list = el("ul", { class: "bv-items" });
    for (const c of problems) list.append(el("li", { class: "bv-item" }, el("div", { class: "bv-item-head" }, badge("check", c.tone)), el("p", { class: "bv-item-title" }, c.text)));
    wrap.append(list);
  }
  if (passes.length) {
    const list = el("ul", { class: "bv-checks" });
    for (const c of passes) list.append(el("li", null, el("span", { class: "bv-check-mark", "aria-hidden": "true" }, "\u2713"), c.text));
    wrap.append(list);
  }
  const tags = el("div", { class: "bv-stack" });
  if (scan.title !== null) tags.append(stackRow("title", showVal(scan.title)));
  for (const m of scan.meta) tags.append(stackRow(show(m.k, 60), showVal(m.v)));
  for (const l of scan.links) {
    const c = classifyImage(l.v);
    const text = showVal(l.v) + (l.lang ? " (" + show(l.lang, 20) + ")" : "");
    tags.append(stackRow("link " + l.k, c.kind === "own" ? anchor(text, c.path) : text));
  }
  wrap.append(el("p", { class: "bv-label bv-block-title" }, "Head tags"), tags);
  if (scan.capped) wrap.append(el("p", { class: "bv-text" }, "Only the first " + HEAD_MAX_NODES + " head elements were read."));
  scan.ld.forEach((x, i) => {
    const types = x.state === "ok" && x.types.length ? " \u2014 " + x.types.join(", ") : "";
    const d = el("details", { class: "bv-ld" }, el("summary", null, "JSON-LD #" + (i + 1) + types));
    d.append(x.state === "ok" ? el("pre", { class: "bv-code" }, x.text) : el("p", { class: "bv-text" }, LD_MSG[x.state] || LD_MSG.bad));
    wrap.append(d);
  });
  if (scan.ldSkipped) wrap.append(el("p", { class: "bv-text" }, scan.ldSkipped + " more JSON-LD script(s) were not read."));
  wrap.append(el("p", { class: "bv-text bv-muted" }, "Read in your browser from the current DOM. Nothing leaves this page."));
  return wrap;
}
function pageHeadImage(ctx, allow) {
  const scan = scanHead();
  if (ctx.host) ctx.host.setAttribute("data-head-tags", String(scan.inspected));
  const wrap = el("div", { class: "bv-pagehead" });
  const raw = firstMeta(scan, "og:image");
  const mark = v => { if (ctx.host) ctx.host.setAttribute("data-head-image", v); };
  if (raw === null || raw.trim() === "") { mark("none"); wrap.append(el("p", { class: "bv-text" }, "This page has no og:image.")); return wrap; }
  const c = classifyImage(raw.trim(), allow);
  const dim = k => { const v = Number(firstMeta(scan, k)); return Number.isInteger(v) && v > 0 && v < 20000 ? v : null; };
  const alt = firstMeta(scan, "og:image:alt");
  const rows = el("div", { class: "bv-stack" });
  if (c.kind === "bad") { mark("bad"); wrap.append(el("p", { class: "bv-text" }, "The og:image value is not a URL the toolbar can show.")); return wrap; }
  if (c.kind === "own") {
    mark("img");
    const f = thumb({ src: c.path, alt: alt ? show(alt, 200) : "Social card for this page", width: dim("og:image:width"), height: dim("og:image:height") }, false);
    if (f) wrap.append(f);
    rows.append(stackRow("og:image", anchor(showVal(c.display), c.path)));
  } else {
    mark("text");
    rows.append(stackRow("og:image", showVal(c.display)));
    wrap.append(el("p", { class: "bv-text" }, c.kind === "production" ? "Hosted at the production URL; not loaded locally." : "Hosted elsewhere; not loaded."));
  }
  if (dim("og:image:width") && dim("og:image:height")) rows.append(stackRow("size", dim("og:image:width") + " \u00d7 " + dim("og:image:height") + " px"));
  if (alt) rows.append(stackRow("og:image:alt", show(alt, 200)));
  wrap.append(rows);
  return wrap;
}

// ---- state ------------------------------------------------------------------------------------------------------
function loadState() {
  try { const s = JSON.parse(localStorage.getItem(KEY) || "{}"); return { hidden: !!s.hidden, pos: ["left", "center", "right"].includes(s.pos) ? s.pos : "center" }; }
  catch { return { hidden: false, pos: "center" }; }
}
function saveState(s) { try { localStorage.setItem(KEY, JSON.stringify(s)); } catch { /* storage unavailable */ } }

const STATUS_TONE = { ok: "success", info: "info", warning: "warning", error: "error", unavailable: "neutral" };

async function adoptStyles(root) {
  const href = new URL("devtools.css", import.meta.url).href;
  try {
    const css = await (await fetch(href, { credentials: "same-origin" })).text();
    if ("adoptedStyleSheets" in root) {
      const sheet = new CSSStyleSheet();
      sheet.replaceSync(css);
      root.adoptedStyleSheets = [sheet];
      return;
    }
  } catch { /* fall through to a link */ }
  root.append(el("link", { rel: "stylesheet", href }));
}

class BevelDevTools extends HTMLElement {
  connectedCallback() {
    if (this._root) return;
    this.setAttribute("data-pagefind-ignore", "");
    this.setAttribute("aria-label", "Bevel dev tools");
    this.setAttribute("role", "region");
    this._root = this.attachShadow({ mode: "closed" });
    this._state = loadState();
    this._api = (SCRIPT && SCRIPT.dataset.api) || "";
    this._base = this._api.replace(/\/api\/v1\/?$/, "");
    this._open = null;
    this._actionState = Object.create(null);
    window.addEventListener("bevel:devtools:action-state", e => {
      const d = e && e.detail;
      if (!d || typeof d.id !== "string") return;
      const prev = this._actionState[d.id] || {};
      const cur = { ...prev };
      if (typeof d.active === "boolean") cur.active = d.active;
      if (d.count === null || (Number.isInteger(d.count) && d.count >= 0)) cur.count = d.count;
      if (typeof d.tip === "string" || d.tip === null) cur.tip = d.tip;
      if (typeof d.badge === "string" || d.badge === null) cur.badge = d.badge;
      if (typeof d.status === "string" || d.status === null) cur.status = d.status;
      if (typeof d.canStep === "boolean") cur.canStep = d.canStep;
      if (typeof d.focused === "boolean") cur.focused = d.focused;
      if (typeof d.prevTip === "string" || d.prevTip === null) cur.prevTip = d.prevTip;
      if (typeof d.nextTip === "string" || d.nextTip === null) cur.nextTip = d.nextTip;
      if (cur.active === prev.active && cur.count === prev.count && cur.tip === prev.tip && cur.badge === prev.badge && cur.status === prev.status && cur.canStep === prev.canStep && cur.focused === prev.focused && cur.prevTip === prev.prevTip && cur.nextTip === prev.nextTip) return;
      this._actionState[d.id] = cur;
      if (this._tb) this._render();
    });
    adoptStyles(this._root).then(() => { this._render(); this._load(); this._connectLiveReload(); });
    document.addEventListener("keydown", e => this._key(e), true);
    // Not modal: a press anywhere outside the toolbar closes the open card (popover behaviour).
    document.addEventListener("pointerdown", e => {
      if (this._open && !e.composedPath().includes(this)) this._close(false);
    }, true);
    this._root.addEventListener("focusin", () => this._syncFocus());
    this._root.addEventListener("focusout", () => setTimeout(() => this._syncFocus(), 0));
  }

  _connectLiveReload() {
    if (!SCRIPT || SCRIPT.dataset.liveReload !== "1" || typeof EventSource !== "function") return;
    try {
      const savedY = sessionStorage.getItem("bevel.livereload.scroll");
      if (savedY !== null) {
        sessionStorage.removeItem("bevel.livereload.scroll");
        const y = Number(savedY);
        if (Number.isFinite(y) && y > 0) requestAnimationFrame(() => window.scrollTo(0, y));
      }
    } catch { /* ignore */ }

    const es = new EventSource(this._base + "/live");
    this._es = es;
    const closeEs = () => { try { es.close(); } catch { /* ignore */ } };
    window.addEventListener("beforeunload", closeEs, { once: true });
    window.addEventListener("pagehide", closeEs, { once: true });

    const swapCss = urls => {
      const ts = String(Date.now());
      const links = [...document.querySelectorAll('link[rel~="stylesheet"][href]')];
      for (const raw of urls || []) {
        const target = String(raw).split("?")[0].toLowerCase();
        for (const link of links) {
          let pathname = "";
          try { pathname = new URL(link.href, location.href).pathname.toLowerCase(); } catch { continue; }
          if (pathname !== target && !pathname.endsWith(target)) continue;
          const next = link.cloneNode();
          const u = new URL(link.href, location.href);
          u.searchParams.set("__bevel_t", ts);
          next.href = u.toString();
          let cleaned = false;
          const cleanup = () => { if (cleaned) return; cleaned = true; link.remove(); };
          next.addEventListener("load", cleanup, { once: true });
          next.addEventListener("error", cleanup, { once: true });
          link.after(next);
          setTimeout(cleanup, 1500);
        }
      }
    };

    const urlMatchesTarget = (rawUrl, target) => {
      let pathname = "";
      try { pathname = new URL(rawUrl, location.href).pathname.toLowerCase(); } catch { return false; }
      return pathname === target || pathname.endsWith(target);
    };

    const bustAssets = urls => {
      const ts = String(Date.now());
      let reloadReason = null;
      for (const raw of urls || []) {
        const target = String(raw).split("?")[0].toLowerCase();
        if (target.endsWith(".js") || target.endsWith(".mjs")) { reloadReason = "js"; continue; }
        for (const source of document.querySelectorAll("picture source[srcset]")) {
          const candidates = (source.getAttribute("srcset") || "").split(",");
          if (candidates.some(c => urlMatchesTarget(c.trim().split(/\s+/)[0], target))) {
            reloadReason = reloadReason || "image";
          }
        }
        for (const img of document.querySelectorAll("img[src]")) {
          if (!urlMatchesTarget(img.src, target)) continue;
          const picture = img.closest("picture");
          if (picture && picture.querySelector("source[srcset]")) {
            reloadReason = reloadReason || "image";
            continue;
          }
          const u = new URL(img.src, location.href);
          u.searchParams.set("__bevel_t", ts);
          img.src = u.toString();
        }
      }
      if (reloadReason) reloadNow({ type: "reload", reason: reloadReason });
    };

    const reloadNow = msg => {
      try { sessionStorage.setItem("bevel.livereload.scroll", String(window.scrollY || 0)); } catch { /* ignore */ }
      window.dispatchEvent(new CustomEvent("bevel:livereload:reloading", { detail: msg }));
      location.reload();
    };

    const showLiveError = err => {
      this._liveError = err && err.message ? err : null;
      this._renderLiveError();
    };

    es.addEventListener("message", ev => {
      let msg;
      try { msg = JSON.parse(ev.data); } catch { return; }
      if (!msg || typeof msg.type !== "string") return;
      if (msg.type === "connected") {
        showLiveError(msg.error || null);
      } else if (msg.type === "css") {
        swapCss(msg.urls);
      } else if (msg.type === "asset") {
        bustAssets(msg.urls);
      } else if (msg.type === "reload") {
        showLiveError(null);
        reloadNow(msg);
      } else if (msg.type === "error") {
        showLiveError(msg);
      } else if (msg.type === "clear-error") {
        showLiveError(null);
      }
    });
  }

  _renderLiveError() {
    if (!this._root) return;
    const existing = this._root.querySelector(".tb-live-err");
    if (existing) existing.remove();
    const err = this._liveError;
    if (!err) return;
    const loc = err.file ? (err.line ? err.file + ":" + err.line : err.file) : "";
    const banner = el("div", { class: "tb-live-err bevel", role: "alert", "aria-live": "assertive" },
      el("div", { class: "tb-live-err-head" },
        el("span", { class: "tb-live-err-badge" }, String(err.code || "BEVEL")),
        loc ? el("span", { class: "bv-mono tb-live-err-loc" }, loc) : null,
        el("span", { class: "tb-sp" }),
        (() => {
          const btn = el("button", { type: "button", class: "tb-live-err-close", "aria-label": "Dismiss reload error" }, icon("close"));
          btn.addEventListener("click", () => { this._liveError = null; this._renderLiveError(); });
          return btn;
        })()),
      el("div", { class: "tb-live-err-msg" }, String(err.message || "Live reload failed.")),
      el("div", { class: "tb-live-err-foot" }, "Previous healthy data is still live. Fix and save to recover automatically."));
    this._root.append(banner);
  }

  async _get(path) {
    const r = await fetch(this._api + path, { headers: { "X-Bevel-DevTools": "1" }, credentials: "same-origin" });
    if (!r.ok) throw new Error(String(r.status));
    return r.json();
  }

  _load() {
    const run = async () => {
      try {
        const data = await this._get("/page?path=" + encodeURIComponent(location.pathname));
        this._data = data;
        this._build = (data.panels || []).find(p => p.id === "bevel.build") || null;
        if (!this._build) {
          try { const site = await this._get("/site"); this._build = (site.panels || []).find(p => p.id === "bevel.build") || null; } catch { /* no build line */ }
        }
        this._failed = false;
      } catch { this._failed = true; }
      this._render();
    };
    if ("requestIdleCallback" in window) requestIdleCallback(run, { timeout: 2000 }); else setTimeout(run, 200);
  }

  _key(e) {
    if (e.key === "Escape" && this._open) { e.stopPropagation(); this._close(true); return; }
    if (e.altKey && e.shiftKey && (e.key === "B" || e.key === "b" || e.code === "KeyB")) {
      e.preventDefault(); this._setHidden(!this._state.hidden); return;
    }
    if (e.key === "Tab" && this._open && this._tb) {
      // The card is not modal: only intercept Tab while focus is inside the card, so it cycles there. If focus is
      // elsewhere (the page) Tab behaves normally.
      const pop = this._tb.querySelector(".tb-pop");
      const active = this._root.activeElement;
      if (!pop || !active || !pop.contains(active)) return;
      const items = [...pop.querySelectorAll("button, a[href], [tabindex='0']")].filter(x => !x.hidden);
      if (!items.length) return;
      const i = items.indexOf(active);
      if (e.shiftKey && (i <= 0)) { e.preventDefault(); items[items.length - 1].focus(); }
      else if (!e.shiftKey && (i === items.length - 1)) { e.preventDefault(); items[0].focus(); }
    }
  }

  _syncFocus() {
    const a = this._root.activeElement;
    const pop = this._tb && this._tb.querySelector(".tb-pop");
    // State only (testability hook; carries no data).
    this.setAttribute("data-focus", pop && a && pop.contains(a) ? "inside" : "outside");
  }

  _ctx() {
    return this._cx || (this._cx = { root: this._root, stacked: true, host: this });
  }

  _setHidden(h) {
    this._state.hidden = h; saveState(this._state); this._open = null; this._render();
    const target = this._root.querySelector(h ? ".tb-tab" : ".tb-bar button");
    if (target) target.focus();
  }

  _close(refocus) {
    const id = this._open; this._open = null; this._render();
    if (refocus && id) { const b = this._root.querySelector('[data-panel="' + CSS.escape(id) + '"]'); if (b) b.focus(); }
  }

  _render() {
    const root = this._root;
    // Mirror UI state on the host (testability/styling hook only; carries no data).
    this.setAttribute("data-state", this._state.hidden ? "hidden" : this._open ? "open" : "collapsed");
    this.setAttribute("data-panel-open", this._open || ""); // the open panel's public id (state only)
    for (const n of [...root.childNodes]) if (n.nodeName !== "LINK") root.removeChild(n);
    if (this._state.hidden) {
      const tab = el("button", { type: "button", class: "tb-tab bevel", "aria-label": "Show Bevel dev tools" }, gem("tb-gem"), "Bevel");
      tab.addEventListener("click", () => this._setHidden(false));
      root.append(tab);
      this._renderLiveError();
      return;
    }
    const panels = ((this._data && this._data.panels) || []).filter(p => p.id !== "bevel.build");
    const tabPanels = this._build ? [...panels, this._build] : panels;
    const actions = (this._data && Array.isArray(this._data.actions) ? this._data.actions : []);
    const focusedAction = actions.find(a => {
      const st = this._actionState[a.id];
      return a.kind !== "trigger" && st && st.active && (st.focused || st.canStep || (typeof st.status === "string" && st.status.length > 0));
    }) || null;
    this.setAttribute("data-action-mode", focusedAction ? focusedAction.id : "");
    const tb = el("div", { class: "tb", "data-pos": this._state.pos });
    this._tb = tb;

    const open = tabPanels.find(p => p.id === this._open);
    if (open) tb.append(this._popover(open, tabPanels));

    const bar = el("div", { class: "tb-bar bevel", role: "toolbar", "aria-label": "Bevel dev tools" });
    const tipEl = el("div", { class: "tb-tip bevel", role: "tooltip", hidden: true });
    const showTip = target => {
      if (this._open) { tipEl.hidden = true; return; }
      const text = target && target.getAttribute && target.getAttribute("data-tip");
      if (!text) { tipEl.hidden = true; return; }
      tipEl.textContent = text;
      tipEl.hidden = false;
      const barRect = bar.getBoundingClientRect();
      const btnRect = target.getBoundingClientRect();
      const center = btnRect.left - barRect.left + btnRect.width / 2;
      tipEl.style.left = Math.max(12, Math.min(barRect.width - 12, center)) + "px";
    };
    const hideTip = () => { tipEl.hidden = true; };
    bar.addEventListener("pointerover", e => { const t = e.target && e.target.closest ? e.target.closest("[data-tip]") : null; if (t) showTip(t); else hideTip(); });
    bar.addEventListener("pointerleave", hideTip);
    bar.addEventListener("focusin", e => { const t = e.target && e.target.closest ? e.target.closest("[data-tip]") : null; if (t) showTip(t); });
    bar.addEventListener("focusout", hideTip);
    const buildActionBtn = a => {
      const st = this._actionState[a.id] || {};
      const isToggle = a.kind !== "trigger";
      const active = !!st.active;
      const defaultTip = a.hint ? a.title + " (" + a.hint + ")" : a.title;
      const tip = st.tip || defaultTip;
      const attrs = {
        type: "button",
        class: "tb-action",
        "data-action": a.id,
        "data-tip": tip,
        "aria-label": tip
      };
      if (isToggle) attrs["aria-pressed"] = active ? "true" : "false";
      const btn = active
        ? el("button", attrs, icon(a.icon || "edit"), el("span", { class: "tb-action-label" }, a.title))
        : el("button", attrs, icon(a.icon || "edit"));
      if (active) {
        if (st.badge) {
          btn.append(el("span", { class: "tb-count" }, st.badge));
        } else if (Number.isInteger(st.count)) {
          btn.append(el("span", { class: "tb-count" + (st.count === 0 ? " tb-count--zero" : "") }, st.count));
        }
      } else if (st.badge) {
        btn.append(el("span", { class: "tb-badge-num" }, st.badge));
      } else if (Number.isInteger(st.count)) {
        btn.append(el("span", { class: "tb-badge-num" + (st.count === 0 ? " tb-badge-num--zero" : "") }, st.count));
      }
      btn.addEventListener("click", () => {
        const next = isToggle ? !active : true;
        if (isToggle) {
          this._actionState[a.id] = { ...st, active: next };
          if (next) this._open = null;
          this._render();
        }
        window.dispatchEvent(new CustomEvent("bevel:devtools:action", { detail: { id: a.id, active: next } }));
      });
      return btn;
    };
    bar.append(gem("tb-gem"));
    const move = el("button", { type: "button", class: "tb-util tb-move", "aria-label": "Move toolbar (" + this._state.pos + ")", "data-tip": "Move (" + this._state.pos + ")" }, icon("move"));
    move.addEventListener("click", () => { const o = ["left", "center", "right"]; this._state.pos = o[(o.indexOf(this._state.pos) + 1) % 3]; saveState(this._state); this._render(); const m = this._root.querySelector('[aria-label^="Move toolbar"]'); if (m) m.focus(); });
    const hide = el("button", { type: "button", class: "tb-util", "aria-label": "Hide dev tools (Alt+Shift+B to show)", "data-tip": "Hide (Alt+Shift+B)" }, icon("minimize"));
    hide.addEventListener("click", () => this._setHidden(true));
    if (focusedAction && !this._open) {
      const st = this._actionState[focusedAction.id];
      const hasStatus = typeof st.status === "string" && st.status.length > 0;
      bar.append(buildActionBtn(focusedAction));
      if (st.canStep || hasStatus) {
        bar.append(el("span", { class: "tb-sep", "aria-hidden": "true" }));
        if (st.canStep) {
          const prevTip = st.prevTip || "Previous region (k)";
          const nextTip = st.nextTip || "Next region (j)";
          const prevBtn = el("button", { type: "button", class: "tb-util tb-step", "data-step": "-1", "aria-label": prevTip, "data-tip": prevTip }, icon("up"));
          prevBtn.addEventListener("click", () => {
            window.dispatchEvent(new CustomEvent("bevel:devtools:action", { detail: { id: focusedAction.id, step: -1 } }));
          });
          const nextBtn = el("button", { type: "button", class: "tb-util tb-step", "data-step": "1", "aria-label": nextTip, "data-tip": nextTip }, icon("down"));
          nextBtn.addEventListener("click", () => {
            window.dispatchEvent(new CustomEvent("bevel:devtools:action", { detail: { id: focusedAction.id, step: 1 } }));
          });
          bar.append(prevBtn, nextBtn);
        }
        if (hasStatus) bar.append(el("span", { class: "tb-mode-hint" }, st.status));
      }
      const exitLabel = "Exit " + focusedAction.title + " (Esc)";
      const exitBtn = el("button", {
        type: "button",
        class: "tb-util",
        "aria-label": exitLabel,
        "data-tip": exitLabel
      }, icon("close"));
      exitBtn.addEventListener("click", () => {
        this._actionState[focusedAction.id] = { ...st, active: false };
        this._render();
        window.dispatchEvent(new CustomEvent("bevel:devtools:action", {
          detail: { id: focusedAction.id, active: false }
        }));
      });
      bar.append(el("span", { class: "tb-sep", "aria-hidden": "true" }), exitBtn);
    } else {
      const b = this._build;
      if (b) {
        const fullBuild = b.summary || "build";
        const buildBtn = el("button", {
          type: "button",
          class: "tb-build-btn",
          "data-panel": b.id,
          "aria-expanded": this._open === b.id ? "true" : "false",
          "aria-label": "Build: " + fullBuild,
          "data-tip": fullBuild
        }, el("span", { class: "tb-build-hash" }, shortBuild(fullBuild)));
        if (/dirty|\*|\+/i.test(fullBuild)) buildBtn.append(el("span", { class: "tb-dirty", "aria-hidden": "true" }));
        buildBtn.addEventListener("click", () => {
          this._open = this._open === b.id ? null : b.id;
          this._render();
          if (this._open) { const body = this._root.querySelector(".tb-pop-body"); if (body) body.focus(); }
          else { const cur = this._root.querySelector('[data-panel="' + CSS.escape(b.id) + '"]'); if (cur) cur.focus(); }
        });
        bar.append(buildBtn);
      }
      if (this._failed) bar.append(el("span", { class: "tb-note" }, "offline"));
      else if (this._data && this._data.routeNote) bar.append(el("span", { class: "tb-note" }, this._data.routeNote));
      if (panels.length) bar.append(el("span", { class: "tb-sep", "aria-hidden": "true" }));
      for (const p of panels) {
        const showCount = hasPositiveCount(p.count);
        const tip = p.summary ? p.title + " \u00b7 " + p.summary : p.title;
        const btn = el("button", {
          type: "button",
          class: "tb-iconbtn" + (showCount ? " tb-iconbtn--count" : ""),
          "data-panel": p.id,
          "aria-expanded": this._open === p.id ? "true" : "false",
          "aria-label": p.title + (p.summary ? ": " + p.summary : ""),
          "data-tip": tip
        }, icon(iconFor(p.id)));
        btn.append(el("span", { class: "bv-dot bv-dot--" + (STATUS_TONE[p.status] ? p.status : "info"), "aria-hidden": "true" }));
        if (showCount) btn.append(el("span", { class: "tb-badge-num" }, p.count));
        btn.addEventListener("click", () => {
          this._open = this._open === p.id ? null : p.id;
          this._render();
          if (this._open) { const body = this._root.querySelector(".tb-pop-body"); if (body) body.focus(); }
          else { const cur = this._root.querySelector('[data-panel="' + CSS.escape(p.id) + '"]'); if (cur) cur.focus(); }
        });
        bar.append(btn);
      }
      if (actions.length) {
        bar.append(el("span", { class: "tb-sep", "aria-hidden": "true" }));
        for (const a of actions) bar.append(buildActionBtn(a));
      }
      const devHref = this._base + "/routes?path=" + encodeURIComponent(location.pathname);
      const link = el("a", { class: "tb-util", href: devHref, "aria-label": "Open dev tools", "data-tip": "Open /_bevel" }, icon("open"));
      bar.append(el("span", { class: "tb-sep", "aria-hidden": "true" }), link, move, hide);
    }
    const dockWrap = el("div", { class: "tb-dock" }, tipEl, bar);
    tb.append(dockWrap);
    root.append(tb);
    this._renderLiveError();
    this.setAttribute("data-overflow", "none");
    this._syncFocus();
    if (open) requestAnimationFrame(() => {
      // State only: whether the card scrolls horizontally (testability hook; carries no data).
      const body = tb.querySelector(".tb-pop-body"), pop = tb.querySelector(".tb-pop");
      const x = (body && body.scrollWidth > body.clientWidth + 1) || (pop && pop.scrollWidth > pop.clientWidth + 1);
      this.setAttribute("data-overflow", x ? "x" : "none");
    });
  }

  _popover(p, tabPanels) {
    const pop = el("section", { class: "tb-pop bevel", role: "dialog", "aria-label": p.title });
    if (tabPanels && tabPanels.length > 1) {
      const strip = el("div", { class: "tb-tabs", role: "tablist", "aria-label": "Dev tools panels" });
      for (const tp of tabPanels) {
        const active = tp.id === p.id;
        const tab = el("button", {
          type: "button",
          class: "tb-tab-btn",
          role: "tab",
          "aria-selected": active ? "true" : "false",
          "data-tab": tp.id
        }, el("span", null, tp.title));
        if (hasPositiveCount(tp.count)) tab.append(el("span", { class: "tb-tab-num" }, tp.count));
        tab.addEventListener("click", () => {
          if (tp.id === this._open) return;
          this._open = tp.id;
          this._render();
          const cur = this._root.querySelector('[data-tab="' + CSS.escape(tp.id) + '"]');
          if (cur) cur.focus();
        });
        strip.append(tab);
      }
      pop.append(strip);
    }
    const devHref = this._base + "/routes?path=" + encodeURIComponent(location.pathname);
    const head = el("div", { class: "tb-pop-head" }, el("h2", null, p.title),
      badge(p.freshness === "lastExport" ? "last export" : p.freshness || "unknown", p.freshness === "live" ? "success" : p.freshness === "lastExport" ? "info" : "neutral"));
    if (p.summary) head.append(el("span", { class: "bv-mono tb-sumtxt" }, p.summary));
    head.append(el("span", { class: "tb-sp" }));
    head.append(el("a", { class: "tb-pop-link", href: devHref }, "Open /_bevel \u2197"));
    const close = el("button", { type: "button", "aria-label": "Close panel" }, icon("close"));
    close.addEventListener("click", () => this._close(true));
    head.append(close);
    const body = el("div", { class: "tb-pop-body", tabindex: "0" });
    for (const blk of p.blocks || []) body.append(renderBlock(blk, this._ctx()));
    if (!(p.blocks || []).length) body.append(el("p", { class: "bv-empty" }, "Nothing to show."));
    pop.append(head, body);
    return pop;
  }
}

// ---- page mode: the /_bevel page loads this script to add filtering to long tables ------------------------------
function pageMode() {
  for (const a of document.querySelectorAll("a.bv-img")) {
    const img = a.querySelector("img");
    const fig = a.closest("figure");
    if (img && fig) watchBroken(img, fig, a.getAttribute("href") || "");
  }
  for (const wrap of document.querySelectorAll("[data-bevel-filterable]")) {
    const table = wrap.querySelector("table");
    if (!table) continue;
    const rows = [...table.tBodies[0].rows];
    if (rows.length < 8) continue;
    const input = el("input", { type: "search", class: "bv-filter", placeholder: "Filter rows", "aria-label": "Filter rows" });
    input.addEventListener("input", () => {
      const q = input.value.trim().toLowerCase();
      for (const r of rows) r.hidden = q !== "" && !r.textContent.toLowerCase().includes(q);
    });
    wrap.prepend(input);
  }
}

if (SCRIPT && SCRIPT.dataset.mode === "page") {
  pageMode();
} else if (!document.querySelector("bevel-devtools")) {
  if (!customElements.get("bevel-devtools")) customElements.define("bevel-devtools", BevelDevTools);
  document.body.append(document.createElement("bevel-devtools"));
}

// Pure helpers, exported so a browser test can exercise them directly (no behavior change for the toolbar).
export { esc as escapeVisible, show as showText, reduceUrl, reduceText, formatJson, classifyImage };
