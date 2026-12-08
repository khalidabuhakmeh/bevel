// Bevel docs code blocks: progressive enhancement over the contract in .weave/notes/code-block-contract.md.
// Highlights via vendored MicroLighter (CSS Custom Highlight API, no spans); adds gutter, line bands and Copy.
import {highlightAll} from "../vendor/microlighter/index.js";

// Plain text has no grammar to load: skip it so no module request 404s.
const SELECTOR = ".code-block code[class*=language-]:not(.language-text):not(.language-txt):not(.language-plaintext):not(.language-none)";

/** "3-5,8" -> Set{3,4,5,8} */
export function parseRanges(value) {
    const set = new Set();
    for (const part of (value || "").split(",")) {
        const m = /^\s*(\d+)\s*(?:-\s*(\d+))?\s*$/.exec(part);
        if (!m) continue;
        const a = +m[1], b = m[2] ? +m[2] : a;
        for (let i = Math.min(a, b); i <= Math.max(a, b); i++) set.add(i);
    }
    return set;
}

function lines(code) {
    const text = code.textContent.replace(/\r\n?/g, "\n").replace(/\n$/, "");
    return text.split("\n");
}

/** Text to copy: code lines minus diff-removed ones. Pure and exported for tests. */
export function getCopyText(figure) {
    const pre = figure.querySelector("pre");
    const code = pre.querySelector("code");
    const removed = parseRanges(pre.dataset.diffRemoved);
    return lines(code).filter((_, i) => !removed.has(i + 1)).join("\n");
}

function row(cls, n, glyph, hasNums, hasDiff) {
    const r = document.createElement("div");
    r.className = "code-block__row" + (cls ? " " + cls : "");
    if (hasNums) {
        const s = document.createElement("span");
        s.className = "code-block__ln";
        s.textContent = n;
        r.append(s);
    }
    if (hasDiff) {
        const s = document.createElement("span");
        s.className = "code-block__glyph";
        s.textContent = glyph;
        r.append(s);
    }
    return r;
}

// One overlay per run of consecutive highlighted lines: a single element (tint plus top and bottom hairline) so no seam can
// show between rows, whatever the fractional pixel position of the block. Rows keep is-hl for the bold line number.
function addRuns(layer, count, kindFor) {
    for (let i = 1; i <= count; i++) {
        if (kindFor(i) !== "is-hl") continue;
        let end = i;
        while (end < count && kindFor(end + 1) === "is-hl") end++;
        const run = document.createElement("div");
        run.className = "code-block__hl-run";
        run.style.top = `calc(var(--cb-pad-top) + ${i - 1} * var(--cb-lh))`;
        run.style.height = `calc(${end - i + 1} * var(--cb-lh))`;
        layer.prepend(run);
        i = end;
    }
}

function enhanceLayout(figure) {
    const pre = figure.querySelector("pre");
    if (!pre || figure.dataset.enhanced) return;
    figure.dataset.enhanced = "";
    const code = pre.querySelector("code");
    const count = lines(code).length;
    const hl = parseRanges(pre.dataset.highlight);
    const add = parseRanges(pre.dataset.diffAdded);
    const del = parseRanges(pre.dataset.diffRemoved);
    const nums = pre.hasAttribute("data-line-numbers");
    const diff = add.size > 0 || del.size > 0;

    const body = document.createElement("div");
    body.className = "code-block__body";
    pre.replaceWith(body);
    body.append(pre);
    pre.tabIndex = 0; // keyboard-scrollable long lines
    pre.setAttribute("role", "region");
    const titleEl = figure.querySelector(".code-block__title");
    if (titleEl) titleEl.title = titleEl.textContent; // the bar ellipsizes long names on narrow screens
    pre.setAttribute("aria-label", (titleEl?.textContent || "Code") + " code");

    const kindFor = i => del.has(i) ? "is-del" : add.has(i) ? "is-add" : hl.has(i) ? "is-hl" : "";
    // A run of consecutive highlighted lines is one block: only its first row draws the top rule and only its last row the
    // bottom rule, so there are no rules between its rows. A single highlighted line is both start and end.
    const clsFor = i => {
        const kind = kindFor(i);
        if (kind !== "is-hl") return kind;
        return kind + (kindFor(i - 1) === kind ? "" : " is-hl-start") + (kindFor(i + 1) === kind ? "" : " is-hl-end");
    };
    if (hl.size || diff) {
        const bands = document.createElement("div");
        bands.className = "code-block__bands";
        bands.setAttribute("aria-hidden", "true");
        for (let i = 1; i <= count; i++) bands.append(row(clsFor(i)));
        addRuns(bands, count, kindFor);
        body.prepend(bands);
    }
    if (nums || diff) {
        const gutter = document.createElement("div");
        gutter.className = "code-block__gutter";
        gutter.setAttribute("aria-hidden", "true");
        for (let i = 1; i <= count; i++) gutter.append(row(clsFor(i), i, del.has(i) ? "\u2212" : add.has(i) ? "+" : "", nums, diff));
        addRuns(gutter, count, kindFor);
        body.append(gutter);
        body.style.setProperty("--cb-gutter", (nums ? 44 : 0) + (diff ? 28 : 0) + "px");
    }
}

function addCopyButton(figure) {
    const header = figure.querySelector(".code-block__header");
    if (!header || header.querySelector(".code-block__copy")) return;
    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = "code-block__copy";
    const label = document.createElement("span");
    label.textContent = "Copy";
    btn.append(label);
    const title = figure.querySelector(".code-block__title")?.textContent;
    btn.setAttribute("aria-label", title ? `Copy code from ${title}` : "Copy code");
    const live = document.createElement("span");
    live.className = "code-block__live";
    live.setAttribute("role", "status");
    live.style.cssText = "position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0)";
    let timer;
    const set = (state, text) => {
        btn.dataset.state = state;
        label.textContent = text;
        live.textContent = state === "idle" ? "" : text;
        clearTimeout(timer);
        if (state !== "idle") timer = setTimeout(() => set("idle", "Copy"), 2000);
    };
    btn.addEventListener("click", async () => {
        const text = getCopyText(figure);
        try {
            await writeClipboard(text);
            set("copied", "Copied");
        } catch {
            set("failed", "Press Ctrl+C");
            selectCode(figure);
        }
    });
    header.append(btn, live);
}

async function writeClipboard(text) {
    if (navigator.clipboard?.writeText) {
        try {
            return await navigator.clipboard.writeText(text);
        } catch { /* fall through to legacy path */
        }
    }
    const ta = document.createElement("textarea");
    ta.value = text;
    ta.setAttribute("readonly", "");
    ta.style.cssText = "position:fixed;opacity:0;top:0;left:0";
    document.body.append(ta);
    ta.select();
    let ok = false;
    try {
        ok = document.execCommand("copy");
    } finally {
        ta.remove();
    }
    if (!ok) throw new Error("copy failed");
}

function selectCode(figure) {
    const code = figure.querySelector("pre code");
    const sel = getSelection();
    if (!sel || !code) return;
    const r = document.createRange();
    r.selectNodeContents(code);
    sel.removeAllRanges();
    sel.addRange(r);
}

export async function initCodeBlocks(root = document) {
    const figures = [...root.querySelectorAll("figure.code-block")];
    for (const f of figures) {
        try {
            enhanceLayout(f);
            addCopyButton(f);
        } catch (e) {
            console.warn("code-blocks:", e);
        }
    }
    if (typeof CSS !== "undefined" && CSS.highlights) {
        try {
            await highlightAll({root, selector: SELECTOR});
        } catch (e) {
            console.warn("code-blocks: highlight failed", e);
        }
    }
}

if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", () => initCodeBlocks());
else initCodeBlocks();
