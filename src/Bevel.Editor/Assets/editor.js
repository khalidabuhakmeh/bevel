// Bevel.Editor (Development, loopback only). Vanilla ES module, closed Shadow DOM, zero HTML parsing.
const SCRIPT = document.querySelector("script[data-bevel-editor]");
const API = (SCRIPT && SCRIPT.dataset.api) || "";
const ACTION_ID = "editor.toggle";
const ACTIVE_KEY = "bevel.editor.active";
const RELOADED_KEY = "bevel.editor.reloaded";
const START_RE = /^bevel:edit:start:(\d+)$/;
const END_RE = /^bevel:edit:end:(\d+)$/;

function isTypingTarget(e) {
  const path = e.composedPath ? e.composedPath() : [e.target];
  const node = path[0];
  if (!node || node.nodeType !== 1) return false;
  const tag = node.tagName;
  return tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || node.isContentEditable;
}

function firstElementInRegion(region) {
  let cur = region.start.nextSibling;
  while (cur && cur !== region.end) {
    if (cur.nodeType === 1) return cur;
    cur = cur.nextSibling;
  }
  return region.start.parentElement;
}

function el(tag, attrs, ...kids) {
  const e = document.createElement(tag);
  if (attrs) {
    for (const k of Object.keys(attrs)) {
      if (attrs[k] != null && attrs[k] !== false) e.setAttribute(k, attrs[k] === true ? "" : String(attrs[k]));
    }
  }
  for (const k of kids) if (k != null) e.append(k instanceof Node ? k : document.createTextNode(String(k)));
  return e;
}

function readManifest() {
  const node = document.getElementById("__bevel-editor-regions");
  if (!node) return [];
  try {
    const parsed = JSON.parse(node.textContent || "{}");
    return Array.isArray(parsed.regions) ? parsed.regions : [];
  } catch {
    return [];
  }
}

// Walk comment boundaries <!--bevel:edit:start:N--> ... <!--bevel:edit:end:N--> and preserve nesting.
function scanRegions(manifest) {
  const byId = new Map(manifest.map(r => [r.id, r]));
  const found = new Map();
  const stack = [];
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_COMMENT);
  let node;
  while ((node = walker.nextNode())) {
    const text = (node.nodeValue || "").trim();
    const sm = START_RE.exec(text);
    if (sm) {
      const id = Number(sm[1]);
      const meta = byId.get(id);
      if (!meta) continue;
      const parentId = stack.length ? stack[stack.length - 1].id : null;
      const entry = { id, meta, start: node, end: null, parentId, depth: stack.length };
      stack.push(entry);
      found.set(id, entry);
      continue;
    }
    const em = END_RE.exec(text);
    if (em) {
      const id = Number(em[1]);
      for (let i = stack.length - 1; i >= 0; i--) {
        if (stack[i].id === id) {
          stack[i].end = node;
          stack.splice(i, 1);
          break;
        }
      }
    }
  }
  return [...found.values()].filter(r => r.end !== null);
}

// Compute union bounding rect for all element/text nodes between start and end comments.
function measureRegion(region) {
  let top = Infinity, left = Infinity, right = -Infinity, bottom = -Infinity;
  const includeRect = rect => {
    if (!rect || (rect.width === 0 && rect.height === 0)) return;
    if (rect.top < top) top = rect.top;
    if (rect.left < left) left = rect.left;
    if (rect.right > right) right = rect.right;
    if (rect.bottom > bottom) bottom = rect.bottom;
  };

  try {
    const range = document.createRange();
    range.setStartAfter(region.start);
    range.setEndBefore(region.end);
    for (const r of range.getClientRects()) includeRect(r);
  } catch { /* fallback below */ }

  if (!Number.isFinite(top)) {
    let cur = region.start.nextSibling;
    while (cur && cur !== region.end) {
      if (cur.nodeType === 1) includeRect(cur.getBoundingClientRect());
      cur = cur.nextSibling;
    }
  }

  if (!Number.isFinite(top) || right <= left || bottom <= top) return null;
  return { top, left, width: right - left, height: bottom - top, right, bottom };
}

// Split Markdown into optional YAML front matter + body for the lightweight split editor.
function splitMarkdown(text) {
  const normalized = text.replace(/\r\n/g, "\n");
  if (!normalized.startsWith("---\n") && normalized !== "---") return { hasFm: false, fm: "", body: normalized };
  const rest = normalized.slice(4);
  const idx = rest.search(/^---[ \t]*$/m);
  if (idx < 0) return { hasFm: false, fm: "", body: normalized };
  const fm = rest.slice(0, idx).replace(/\n$/, "");
  const afterClose = rest.slice(idx).replace(/^---[ \t]*\n?/, "");
  return { hasFm: true, fm, body: afterClose };
}

function joinMarkdown(hasFm, fm, body) {
  if (!hasFm && !fm.trim()) return body;
  const cleanFm = fm.replace(/\r\n/g, "\n").replace(/\n+$/, "");
  const cleanBody = body.replace(/\r\n/g, "\n");
  return "---\n" + cleanFm + "\n---\n" + cleanBody;
}

async function adoptStyles(root) {
  const href = new URL("editor.css", import.meta.url).href;
  try {
    const css = await (await fetch(href, { credentials: "same-origin" })).text();
    if ("adoptedStyleSheets" in root) {
      const sheet = new CSSStyleSheet();
      sheet.replaceSync(css);
      root.adoptedStyleSheets = [sheet];
      return;
    }
  } catch { /* fall through */ }
  root.append(el("link", { rel: "stylesheet", href }));
}

class BevelEditorHost extends HTMLElement {
  connectedCallback() {
    if (this._root) return;
    this.setAttribute("data-pagefind-ignore", "");
    this.setAttribute("aria-label", "Bevel data editor");
    this._root = this.attachShadow({ mode: "closed" });
    this._manifest = readManifest();
    this._regions = [];
    this._regionById = new Map();
    this._active = false;
    this._hoveredId = null;
    this._selectedId = null;
    this._activeTarget = null; // { path, dataset, role, startLine, endLine }
    this._file = null; // { path, format, content, original, etag, ideUri }
    this._mode = "raw"; // "raw" | "md-split"
    this._error = null; // { kind: "validation"|"conflict"|"error", message, line, col, currentEtag?, currentContent? }
    this._status = null; // { tone: "ok"|"warn", text }
    this._saving = false;
    this._toast = null;
    this._raf = 0;

    adoptStyles(this._root).then(() => {
      this._refreshRegions();
      this._bindEvents();
      this._restoreSession();
    });
  }

  _refreshRegions() {
    this._regions = scanRegions(this._manifest);
    this._regionById = new Map(this._regions.map(r => [r.id, r]));
    this._syncToolbarState();
  }

  _syncToolbarState() {
    this.setAttribute("data-active", this._active ? "true" : "false");
    this.setAttribute("data-drawer", this._selectedId != null ? "open" : "closed");
    this.setAttribute("data-regions", String(this._regions.length));
    this.setAttribute("data-file-state", this._fileState || "idle");
    const focused = this._selectedId != null ? this._selectedId : this._hoveredId;
    const focusedIdx = focused != null ? this._regions.findIndex(r => r.id === focused) : -1;
    this.setAttribute("data-focused-region", focused != null ? String(focused) : "");
    const badge = this._active && focusedIdx >= 0 && this._regions.length > 0
      ? `${focusedIdx + 1}/${this._regions.length}`
      : null;
    const canStep = this._active && this._regions.length > 1;
    const focusedMode = this._active;
    const status = this._active && this._regions.length === 0 ? "No <Editable> regions" : null;
    const prevTip = this._selectedId != null ? "Previous region (Alt+K)" : "Previous region (k)";
    const nextTip = this._selectedId != null ? "Next region (Alt+J)" : "Next region (j)";
    let tip = null;
    if (this._active && focusedIdx >= 0) {
      const label = `${focusedIdx + 1}/${this._regions.length} \u00b7 ${this._regions[focusedIdx].meta.label}`;
      tip = this._selectedId != null ? label : `${label} (Enter)`;
    }
    window.dispatchEvent(new CustomEvent("bevel:devtools:action-state", {
      detail: { id: ACTION_ID, active: this._active, focused: focusedMode, count: this._regions.length, badge, tip, status, canStep, prevTip, nextTip }
    }));
  }

  _restoreSession() {
    try {
      const wasActive = sessionStorage.getItem(ACTIVE_KEY) === "1";
      const justReloaded = sessionStorage.getItem(RELOADED_KEY) === "1";
      if (justReloaded) {
        sessionStorage.removeItem(RELOADED_KEY);
        this._showToast("Saved & reloaded", "ok", 3500);
      }
      if (wasActive) this._setActive(true);
      else this._syncToolbarState();
    } catch {
      this._syncToolbarState();
    }
  }

  _bindEvents() {
    window.addEventListener("bevel:devtools:action", e => {
      const d = e && e.detail;
      if (!d || d.id !== ACTION_ID) return;
      if (d.step === 1 || d.step === -1) {
        this._jumpRegion(d.step, this._selectedId != null);
        return;
      }
      this._setActive(!!d.active);
    });

    window.addEventListener("bevel:livereload:reloading", () => {
      if (this._awaitingReload) {
        this._awaitingReload = false;
        try { sessionStorage.setItem(RELOADED_KEY, "1"); } catch { /* ignore */ }
      }
    });

    document.addEventListener("keydown", e => {
      if (e.altKey && e.shiftKey && (e.key === "E" || e.key === "e" || e.code === "KeyE")) {
        e.preventDefault();
        this._setActive(!this._active);
        return;
      }
      if (this._selectedId != null && (e.metaKey || e.ctrlKey) && (e.key === "s" || e.key === "S")) {
        e.preventDefault();
        this._save(false);
        return;
      }
      // Alt+J / Alt+K (use e.code so macOS Option-key symbols work) jump between edit zones anywhere, even inside the drawer.
      if (this._active && e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey) {
        if (e.code === "KeyJ" || e.key === "ArrowDown") {
          e.preventDefault();
          e.stopPropagation();
          this._jumpRegion(1, this._selectedId != null);
          return;
        }
        if (e.code === "KeyK" || e.key === "ArrowUp") {
          e.preventDefault();
          e.stopPropagation();
          this._jumpRegion(-1, this._selectedId != null);
          return;
        }
      }
      // In Pick Mode (drawer closed, not typing in an input): Vim-style j/k (or ]/[) cycle regions and Enter opens the drawer.
      if (this._active && this._selectedId == null && !e.altKey && !e.ctrlKey && !e.metaKey && !isTypingTarget(e)) {
        if (e.key === "j" || e.key === "]") {
          e.preventDefault();
          e.stopPropagation();
          this._jumpRegion(1, false);
          return;
        }
        if (e.key === "k" || e.key === "[") {
          e.preventDefault();
          e.stopPropagation();
          this._jumpRegion(-1, false);
          return;
        }
        if (e.key === "Enter" && this._hoveredId != null) {
          e.preventDefault();
          e.stopPropagation();
          this._selectRegion(this._hoveredId);
          return;
        }
      }
      if (e.key === "Escape") {
        if (this._selectedId != null) {
          e.preventDefault();
          e.stopPropagation();
          this._closeDrawer();
        } else if (this._active) {
          e.preventDefault();
          e.stopPropagation();
          this._setActive(false);
        }
      }
    }, true);

    const scheduleLayout = () => {
      if (!this._active || this._raf) return;
      this._raf = requestAnimationFrame(() => {
        this._raf = 0;
        this._renderOverlays();
      });
    };
    window.addEventListener("scroll", scheduleLayout, true);
    window.addEventListener("resize", scheduleLayout);

    document.addEventListener("pointermove", e => {
      if (!this._active) return;
      if (this._isInsideOwnUi(e)) {
        if (this._hoveredId !== null) { this._hoveredId = null; this._renderOverlays(); }
        return;
      }
      const hit = this._hitTest(e.clientX, e.clientY);
      const nextId = hit ? hit.id : null;
      if (nextId !== this._hoveredId) {
        this._hoveredId = nextId;
        this._renderOverlays();
      }
    }, true);

    document.addEventListener("click", e => {
      if (!this._active) return;
      if (this._isInsideOwnUi(e) || this._isInsideDevToolsBar(e)) return;
      const hit = this._hitTest(e.clientX, e.clientY);
      if (!hit) return;
      e.preventDefault();
      e.stopPropagation();
      this._selectRegion(hit.id);
    }, true);
  }

  _isInsideOwnUi(e) {
    return e.composedPath().includes(this);
  }

  _isInsideDevToolsBar(e) {
    return e.composedPath().some(n => n && n.localName === "bevel-devtools");
  }

  // Pick the deepest (and smallest area on ties) editable region containing (x, y).
  _hitTest(x, y) {
    let best = null;
    let bestArea = Infinity;
    for (const r of this._regions) {
      const box = measureRegion(r);
      if (!box) continue;
      if (x >= box.left && x <= box.right && y >= box.top && y <= box.bottom) {
        const area = box.width * box.height;
        if (!best || r.depth > best.depth || (r.depth === best.depth && area < bestArea)) {
          best = r;
          bestArea = area;
        }
      }
    }
    return best;
  }

  _scrollRegionIntoView(region) {
    const node = firstElementInRegion(region);
    if (!node || !node.scrollIntoView) return;
    const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    node.scrollIntoView({ behavior: reduced ? "auto" : "smooth", block: "center" });
    setTimeout(() => this._renderOverlays(), 180);
  }

  _jumpRegion(delta, openInDrawer) {
    if (!this._regions.length) return;
    const currentId = this._selectedId != null ? this._selectedId : this._hoveredId;
    const idx = currentId != null ? this._regions.findIndex(r => r.id === currentId) : -1;
    let nextIdx;
    if (idx < 0) nextIdx = delta > 0 ? 0 : this._regions.length - 1;
    else nextIdx = (idx + delta + this._regions.length) % this._regions.length;

    const next = this._regions[nextIdx];
    if (!next) return;
    this._hoveredId = next.id;
    this._scrollRegionIntoView(next);
    if (openInDrawer) {
      this._selectRegion(next.id);
    } else {
      this._syncToolbarState();
      this._renderOverlays();
    }
  }

  _setActive(active) {
    this._active = active;
    try { sessionStorage.setItem(ACTIVE_KEY, active ? "1" : "0"); } catch { /* ignore */ }
    if (!active) {
      this._hoveredId = null;
      this._selectedId = null;
      this._file = null;
      this._error = null;
      this._status = null;
      this._toast = null;
      clearTimeout(this._toastTimer);
    } else {
      this._refreshRegions();
    }
    this._syncToolbarState();
    this._renderAll();
  }

  _showToast(text, tone, ms) {
    clearTimeout(this._toastTimer);
    this._toast = { text, tone };
    this._renderToast();
    if (ms) {
      this._toastTimer = setTimeout(() => {
        this._toast = null;
        this._renderToast();
      }, ms);
    }
  }

  _isDirty() {
    return !!(this._file && this._file.content !== this._file.original);
  }

  async _selectRegion(id) {
    if (this._isDirty() && this._selectedId !== id) {
      if (!window.confirm("You have unsaved edits. Discard them and open the selected region?")) return;
    }
    const region = this._regionById.get(id);
    if (!region) return;
    this._selectedId = id;
    this._syncToolbarState();
    await this._openTarget(region.meta.primary);
  }

  async _openTarget(target) {
    if (this._fetchAbort) this._fetchAbort.abort();
    const ctrl = new AbortController();
    this._fetchAbort = ctrl;
    this._activeTarget = target;
    this._error = null;
    this._status = null;
    this._mode = "raw";
    this._file = null;
    this._fileState = "loading";
    this._syncToolbarState();
    this._renderAll();
    try {
      const qs = "?path=" + encodeURIComponent(target.path) + (target.startLine ? "&line=" + target.startLine : "");
      const res = await fetch(API + "/file" + qs, {
        headers: { "X-Bevel-DevTools": "1" },
        credentials: "same-origin",
        signal: ctrl.signal
      });
      const body = await res.json();
      if (!res.ok) {
        this._fileState = "error";
        this._error = { kind: "error", message: body.message || ("HTTP " + res.status) };
      } else {
        this._fileState = "ready";
        this._file = {
          path: body.path,
          format: body.format,
          content: body.content,
          original: body.content,
          etag: body.etag,
          ideUri: body.ideUri || null
        };
      }
    } catch (err) {
      if (err && err.name === "AbortError") return;
      this._fileState = "error";
      this._error = { kind: "error", message: "Could not load file from the local dev server." };
    }
    this._syncToolbarState();
    this._renderAll();
    if (this._file && target.startLine > 1) {
      requestAnimationFrame(() => this._scrollToLine(target.startLine));
    }
  }

  _closeDrawer() {
    if (this._isDirty() && !window.confirm("Discard unsaved changes?")) return;
    if (this._fetchAbort) this._fetchAbort.abort();
    this._selectedId = null;
    this._activeTarget = null;
    this._file = null;
    this._fileState = "idle";
    this._error = null;
    this._status = null;
    this._syncToolbarState();
    this._renderAll();
  }

  _scrollToLine(line) {
    const ta = this._root.querySelector(".ed-textarea");
    const gutter = this._root.querySelector(".ed-gutter");
    if (!ta) return;
    const targetTop = Math.max(0, (line - 4) * 20);
    ta.scrollTop = targetTop;
    if (gutter) gutter.scrollTop = targetTop;
    // Place caret at start of target line.
    const lines = (this._file ? this._file.content : "").split("\n");
    let pos = 0;
    for (let i = 0; i < Math.min(line - 1, lines.length); i++) pos += lines[i].length + 1;
    try { ta.focus(); ta.setSelectionRange(pos, pos); } catch { /* ignore */ }
  }

  async _save(force) {
    if (!this._file || this._saving) return;
    this._saving = true;
    this._error = null;
    this._status = null;
    this._renderDrawer();

    try {
      const res = await fetch(API + "/file", {
        method: "PUT",
        headers: { "Content-Type": "application/json", "X-Bevel-DevTools": "1" },
        credentials: "same-origin",
        body: JSON.stringify({
          path: this._file.path,
          content: this._file.content,
          etag: this._file.etag,
          force: !!force
        })
      });
      const body = await res.json();
      if (res.status === 422) {
        this._error = { kind: "validation", message: body.message || "Syntax error.", line: body.line, col: body.column };
      } else if (res.status === 409) {
        this._error = {
          kind: "conflict",
          message: body.message || "File changed on disk.",
          currentEtag: body.currentEtag,
          currentContent: body.currentContent
        };
      } else if (!res.ok) {
        this._error = { kind: "error", message: body.message || ("Save failed (HTTP " + res.status + ").") };
      } else {
        this._file.original = this._file.content;
        this._file.etag = body.etag;
        if (body.watching) {
          this._awaitingReload = true;
          this._status = { tone: "ok", text: "Saved — reloading\u2026" };
          this._waitForRestart(body.bootId);
        } else {
          this._status = {
            tone: "warn",
            text: "Saved to disk. Run with `dotnet watch --no-hot-reload` for automatic reload, or restart the app."
          };
        }
      }
    } catch {
      this._error = { kind: "error", message: "Could not reach the local dev server to save." };
    } finally {
      this._saving = false;
      this._renderDrawer();
    }
  }

  _waitForRestart(previousBootId) {
    const started = Date.now();
    const poll = async () => {
      if (Date.now() - started > 20000) {
        this._status = {
          tone: "warn",
          text: "Saved to disk. Reload the page once your build finishes."
        };
        this._renderDrawer();
        return;
      }
      try {
        const res = await fetch(API + "/ping", {
          headers: { "X-Bevel-DevTools": "1" },
          credentials: "same-origin",
          cache: "no-store"
        });
        if (res.ok) {
          const data = await res.json();
          if (data.bootId && data.bootId !== previousBootId) {
            try { sessionStorage.setItem(RELOADED_KEY, "1"); } catch { /* ignore */ }
            location.reload();
            return;
          }
        }
      } catch { /* server restarting */ }
      setTimeout(poll, 350);
    };
    setTimeout(poll, 400);
  }

  _breadcrumbs(region) {
    const chain = [];
    let cur = region;
    while (cur) {
      chain.unshift(cur);
      cur = cur.parentId != null ? this._regionById.get(cur.parentId) : null;
    }
    return chain;
  }

  _renderAll() {
    this._renderOverlays();
    this._renderToast();
    this._renderDrawer();
  }

  _ensureSlot(cls) {
    let node = this._root.querySelector("." + cls);
    if (!node) {
      node = el("div", { class: cls });
      this._root.append(node);
    }
    return node;
  }

  _renderOverlays() {
    const existing = this._root.querySelector(".ed-layer");
    if (!this._active) {
      if (existing) existing.remove();
      return;
    }
    const layer = existing || this._ensureSlot("ed-layer");
    layer.textContent = "";
    for (const r of this._regions) {
      const box = measureRegion(r);
      if (!box) continue;
      const isHover = r.id === this._hoveredId;
      const isSelected = r.id === this._selectedId;
      const cls = "ed-box" + (isSelected ? " ed-box--selected" : isHover ? " ed-box--hover" : "");
      const div = el("div", {
        class: cls,
        "data-region-id": String(r.id),
        style: `top:${Math.round(box.top)}px;left:${Math.round(box.left)}px;width:${Math.round(box.width)}px;height:${Math.round(box.height)}px;`
      });
      if (isHover || isSelected || r.depth === 0) {
        div.append(el("span", { class: "ed-tag" }, r.meta.label));
      }
      layer.append(div);
    }
  }

  _renderToast() {
    const existing = this._root.querySelector(".ed-toast");
    if (existing) existing.remove();

    if (this._toast) {
      const t = el("div", { class: "ed-toast" + (this._toast.tone === "ok" ? " ed-toast--ok" : ""), role: "status" },
        el("span", { class: "ed-toast-dot", "aria-hidden": "true" }),
        el("span", null, this._toast.text));
      this._root.append(t);
      this.setAttribute("data-toast", "visible");
    } else {
      this.setAttribute("data-toast", "hidden");
    }
  }

  _renderDrawer() {
    const existing = this._root.querySelector(".ed-drawer");
    if (this._selectedId == null) {
      if (existing) existing.remove();
      return;
    }

    const region = this._regionById.get(this._selectedId);
    if (!region) {
      if (existing) existing.remove();
      return;
    }

    const drawer = el("aside", { class: "ed-drawer", role: "dialog", "aria-label": "Bevel data editor" });

    // 1. Header (path + format + dirty + close + parent breadcrumbs)
    const head = el("div", { class: "ed-head" });
    const row = el("div", { class: "ed-head-row" });
    const activePath = (this._activeTarget && this._activeTarget.path) || region.meta.primary.path;
    row.append(el("span", { class: "ed-path", title: activePath }, activePath));
    if (this._file && this._file.format) row.append(el("span", { class: "ed-badge" }, this._file.format));
    if (this._isDirty()) {
      row.append(el("span", { class: "ed-dirty" }, el("span", { class: "ed-dirty-dot", "aria-hidden": "true" }), "Unsaved"));
    }
    if (this._regions.length > 1) {
      const curIdx = this._regions.findIndex(r => r.id === region.id);
      const navGroup = el("span", { class: "ed-jump", role: "group", "aria-label": "Jump between editable regions" });
      const prevBtn = el("button", { type: "button", class: "ed-btn ed-btn--ghost", title: "Previous region (Alt+K)", "aria-label": "Previous region (Alt+K)" }, "\u2039");
      prevBtn.addEventListener("click", () => this._jumpRegion(-1, true));
      const nextBtn = el("button", { type: "button", class: "ed-btn ed-btn--ghost", title: "Next region (Alt+J)", "aria-label": "Next region (Alt+J)" }, "\u203a");
      nextBtn.addEventListener("click", () => this._jumpRegion(1, true));
      navGroup.append(prevBtn, el("span", { class: "ed-jump-pos" }, `${curIdx + 1}/${this._regions.length}`), nextBtn);
      row.append(navGroup);
    }
    const closeBtn = el("button", { type: "button", class: "ed-btn ed-btn--ghost", "aria-label": "Close drawer" }, "Esc");
    closeBtn.addEventListener("click", () => this._closeDrawer());
    row.append(closeBtn);
    head.append(row);

    const crumbs = this._breadcrumbs(region);
    if (crumbs.length > 1) {
      const nav = el("nav", { class: "ed-crumbs", "aria-label": "Nested regions" });
      crumbs.forEach((c, idx) => {
        if (idx > 0) nav.append(el("span", { "aria-hidden": "true" }, "\u203a"));
        const btn = el("button", {
          type: "button",
          class: "ed-crumb" + (c.id === region.id ? " ed-crumb--current" : "")
        }, c.meta.label);
        btn.addEventListener("click", () => { if (c.id !== region.id) this._selectRegion(c.id); });
        nav.append(btn);
      });
      head.append(nav);
    }
    drawer.append(head);

    // 2. Secondary file tabs (for [Reference] links or tuple models)
    const allTargets = [region.meta.primary, ...(region.meta.secondary || [])];
    if (allTargets.length > 1) {
      const chips = el("div", { class: "ed-chips" }, el("span", { class: "ed-chips-label" }, "Files"));
      for (const t of allTargets) {
        const isCurrent = this._activeTarget && this._activeTarget.path === t.path && this._activeTarget.startLine === t.startLine;
        const label = t.role && t.role.startsWith("ref:") ? `${t.role.slice(4)} \u00b7 ${t.path}` : t.path;
        const chip = el("button", { type: "button", class: "ed-chip" + (isCurrent ? " ed-chip--active" : "") }, label);
        chip.addEventListener("click", () => {
          if (isCurrent) return;
          if (this._isDirty() && !window.confirm("Discard unsaved edits before switching files?")) return;
          this._openTarget(t);
        });
        chips.append(chip);
      }
      drawer.append(chips);
    }

    // 3. Action toolbar (format helpers + Open in IDE + Revert + Save)
    const bar = el("div", { class: "ed-toolbar" });
    if (this._file && this._file.format === "markdown") {
      const seg = el("div", { class: "ed-seg", role: "group", "aria-label": "Markdown view" });
      const rawBtn = el("button", { type: "button", "aria-pressed": this._mode === "raw" ? "true" : "false" }, "Raw");
      const splitBtn = el("button", { type: "button", "aria-pressed": this._mode === "md-split" ? "true" : "false" }, "Frontmatter + Body");
      rawBtn.addEventListener("click", () => { this._mode = "raw"; this._renderDrawer(); });
      splitBtn.addEventListener("click", () => { this._mode = "md-split"; this._renderDrawer(); });
      seg.append(rawBtn, splitBtn);
      bar.append(seg);
    }
    if (this._file && this._file.format === "json") {
      const fmtBtn = el("button", { type: "button", class: "ed-btn" }, "Format JSON");
      fmtBtn.addEventListener("click", () => {
        try {
          this._file.content = JSON.stringify(JSON.parse(this._file.content), null, 2) + "\n";
          this._error = null;
          this._renderDrawer();
        } catch (err) {
          this._error = { kind: "validation", message: String(err && err.message || "Invalid JSON.") };
          this._renderDrawer();
        }
      });
      bar.append(fmtBtn);
    }
    if (this._file && this._file.ideUri) {
      bar.append(el("a", { class: "ed-btn", href: this._file.ideUri }, "Open in IDE"));
    }
    bar.append(el("span", { class: "ed-sp" }));

    const revertBtn = el("button", { type: "button", class: "ed-btn", disabled: !this._isDirty() || this._saving }, "Revert");
    revertBtn.addEventListener("click", () => {
      if (!this._file) return;
      this._file.content = this._file.original;
      this._error = null;
      this._renderDrawer();
    });
    const saveBtn = el("button", {
      type: "button",
      class: "ed-btn ed-btn--primary",
      disabled: !this._file || !this._isDirty() || this._saving
    }, this._saving ? "Saving\u2026" : "Save");
    saveBtn.addEventListener("click", () => this._save(false));
    bar.append(revertBtn, saveBtn);
    drawer.append(bar);

    // 4. Error / Conflict / Status banners
    if (this._error) {
      const cls = this._error.kind === "conflict" ? "ed-banner ed-banner--warn" : "ed-banner ed-banner--error";
      const title = this._error.kind === "validation"
        ? "Syntax error" + (this._error.line ? ` (line ${this._error.line}${this._error.col ? ":" + this._error.col : ""})` : "")
        : this._error.kind === "conflict" ? "File changed on disk" : "Error";
      const banner = el("div", { class: cls, role: "alert" },
        el("div", { class: "ed-banner-title" }, title),
        el("div", null, this._error.message));
      const acts = el("div", { class: "ed-banner-actions" });
      if (this._error.kind === "validation") {
        if (this._error.line) {
          const jump = el("button", { type: "button", class: "ed-btn" }, "Jump to line " + this._error.line);
          jump.addEventListener("click", () => {
            this._mode = "raw";
            this._renderDrawer();
            requestAnimationFrame(() => this._scrollToLine(this._error.line));
          });
          acts.append(jump);
        }
        const forceBtn = el("button", { type: "button", class: "ed-btn" }, "Save anyway");
        forceBtn.addEventListener("click", () => this._save(true));
        acts.append(forceBtn);
      } else if (this._error.kind === "conflict") {
        const reloadBtn = el("button", { type: "button", class: "ed-btn" }, "Reload from disk");
        reloadBtn.addEventListener("click", () => {
          if (!this._file) return;
          this._file.content = this._error.currentContent;
          this._file.original = this._error.currentContent;
          this._file.etag = this._error.currentEtag;
          this._error = null;
          this._renderDrawer();
        });
        const overwriteBtn = el("button", { type: "button", class: "ed-btn ed-btn--primary" }, "Overwrite disk");
        overwriteBtn.addEventListener("click", () => {
          if (!this._file) return;
          this._file.etag = this._error.currentEtag;
          this._save(false);
        });
        acts.append(reloadBtn, overwriteBtn);
      }
      if (acts.childNodes.length) banner.append(acts);
      drawer.append(banner);
    }

    if (this._status) {
      const cls = this._status.tone === "ok" ? "ed-banner ed-banner--ok" : "ed-banner ed-banner--warn";
      drawer.append(el("div", { class: cls, role: "status" }, this._status.text));
    }

    // 5. Editor body
    const body = el("div", { class: "ed-body" });
    if (!this._file) {
      body.append(el("p", { style: "padding:16px;margin:0;color:var(--muted);font-family:var(--mono);" },
        this._error ? "Unable to display file." : "Loading\u2026"));
    } else if (this._file.format === "markdown" && this._mode === "md-split") {
      body.append(this._buildMarkdownSplit(saveBtn, revertBtn));
    } else {
      body.append(this._buildRawEditor(saveBtn, revertBtn));
    }
    drawer.append(body);

    // 6. Footer
    const targetSpan = this._activeTarget && this._activeTarget.startLine
      ? (this._activeTarget.endLine && this._activeTarget.endLine > this._activeTarget.startLine
        ? `Item lines ${this._activeTarget.startLine}\u2013${this._activeTarget.endLine}`
        : `Item line ${this._activeTarget.startLine}`)
      : "Whole file";
    drawer.append(el("div", { class: "ed-foot" },
      el("span", null, targetSpan),
      el("span", null, "Cmd/Ctrl+S save \u00b7 Alt+J/K jump \u00b7 Esc close")));

    if (existing) existing.replaceWith(drawer);
    else this._root.append(drawer);
  }

  _buildRawEditor(saveBtn, revertBtn) {
    const wrap = el("div", { class: "ed-codewrap" });
    const gutter = el("div", { class: "ed-gutter", "aria-hidden": "true" });
    const ta = el("textarea", {
      class: "ed-textarea",
      spellcheck: "false",
      autocomplete: "off",
      autocapitalize: "off",
      "aria-label": "Source file editor"
    });
    ta.value = this._file.content;

    const startLine = this._activeTarget && this._activeTarget.startLine;
    const endLine = (this._activeTarget && this._activeTarget.endLine) || startLine;
    const errLine = this._error && this._error.line;

    const updateGutter = () => {
      const count = ta.value.split("\n").length;
      gutter.textContent = "";
      const frag = document.createDocumentFragment();
      for (let i = 1; i <= count; i++) {
        let cls = "ed-ln";
        if (errLine === i) cls += " ed-ln--error";
        else if (startLine && i >= startLine && i <= endLine) cls += " ed-ln--target";
        frag.append(el("div", { class: cls }, String(i)));
      }
      gutter.append(frag);
    };
    updateGutter();

    ta.addEventListener("scroll", () => { gutter.scrollTop = ta.scrollTop; });
    ta.addEventListener("input", () => {
      const wasDirty = this._isDirty();
      this._file.content = ta.value;
      updateGutter();
      const dirty = this._isDirty();
      saveBtn.disabled = !dirty || this._saving;
      revertBtn.disabled = !dirty || this._saving;
      if (dirty !== wasDirty) {
        // Update header dirty badge without tearing down textarea focus.
        const headRow = this._root.querySelector(".ed-head-row");
        if (headRow) {
          const existingDirty = headRow.querySelector(".ed-dirty");
          if (dirty && !existingDirty) {
            const closeBtn = headRow.querySelector(".ed-btn--ghost");
            headRow.insertBefore(
              el("span", { class: "ed-dirty" }, el("span", { class: "ed-dirty-dot", "aria-hidden": "true" }), "Unsaved"),
              closeBtn);
          } else if (!dirty && existingDirty) {
            existingDirty.remove();
          }
        }
      }
    });
    ta.addEventListener("keydown", e => {
      if (e.key === "Tab" && !e.shiftKey && !e.ctrlKey && !e.metaKey) {
        e.preventDefault();
        const s = ta.selectionStart, end = ta.selectionEnd;
        ta.value = ta.value.slice(0, s) + "  " + ta.value.slice(end);
        ta.selectionStart = ta.selectionEnd = s + 2;
        ta.dispatchEvent(new Event("input"));
      }
    });

    wrap.append(gutter, ta);
    return wrap;
  }

  _buildMarkdownSplit(saveBtn, revertBtn) {
    const parts = splitMarkdown(this._file.content);
    const wrap = el("div", { class: "ed-md-split" });

    const fmArea = el("textarea", {
      class: "ed-md-area",
      spellcheck: "false",
      "aria-label": "YAML front matter"
    });
    fmArea.value = parts.fm;

    const bodyArea = el("textarea", {
      class: "ed-md-area",
      spellcheck: "true",
      "aria-label": "Markdown body"
    });
    bodyArea.value = parts.body;

    const sync = () => {
      this._file.content = joinMarkdown(parts.hasFm, fmArea.value, bodyArea.value);
      const dirty = this._isDirty();
      saveBtn.disabled = !dirty || this._saving;
      revertBtn.disabled = !dirty || this._saving;
    };
    fmArea.addEventListener("input", sync);
    bodyArea.addEventListener("input", sync);

    wrap.append(
      el("div", { class: "ed-md-pane ed-md-pane--fm" },
        el("div", { class: "ed-md-label" }, "Front matter (YAML)"),
        fmArea),
      el("div", { class: "ed-md-pane ed-md-pane--body" },
        el("div", { class: "ed-md-label" }, "Body (Markdown)"),
        bodyArea));
    return wrap;
  }
}

if (!document.querySelector("bevel-editor")) {
  if (!customElements.get("bevel-editor")) customElements.define("bevel-editor", BevelEditorHost);
  document.body.append(document.createElement("bevel-editor"));
}

export { splitMarkdown, joinMarkdown };
