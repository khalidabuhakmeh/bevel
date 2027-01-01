// Browser UI for the JSON-LD @graph visualizer and validator.
// Reads the build-time bundle from <script type="application/json" id="jsonld-visualizer-data">.

import {
  extractInput,
  analyzeGraph,
  mergeBlocksToGraph,
  validateDocument,
  layoutGraph,
  renderGraphSvg,
  emitSafeJsonLd,
  emitBevelStructuredData,
  buildRichPreview,
  encodeShareHash,
  decodeShareHash,
  isPlainObject,
  shortId,
} from "./jsonld-visualizer-core.js";

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined && text !== null) node.textContent = String(text);
  return node;
}

function readThemeColors(root) {
  const s = getComputedStyle(root);
  const g = (name, fallback) => s.getPropertyValue(name).trim() || fallback;
  return {
    bg: g("--bg", "#FBF6EE"),
    surface: g("--surface-raised", "#FFFFFF"),
    surfaceMuted: g("--surface", "#F2EADC"),
    text: g("--text", "#16161D"),
    muted: g("--muted", "#5B5B66"),
    line: g("--line", "#E4DACA"),
    edge: g("--edge", "#16161D"),
    shadow: g("--shadow", "#16161D"),
    accent: g("--accent", "#FFC21A"),
    accentTint: g("--accent-tint", "#FFEAA6"),
    onAccent: g("--on-accent", "#16161D"),
    mint: g("--mint", "#2FD18B"),
    brick: g("--brick", "#B4412F"),
    brickTint: g("--brick-tint", "#F6E0DA"),
    warning: g("--warning", "#C77A00"),
  };
}

function parseSvgFragment(markup) {
  const parser = new DOMParser();
  const doc = parser.parseFromString(markup, "image/svg+xml");
  const svg = doc.documentElement;
  if (!svg || svg.nodeName.toLowerCase() !== "svg") return null;
  return document.importNode(svg, true);
}

function copyText(text) {
  if (navigator.clipboard?.writeText) {
    return navigator.clipboard.writeText(text);
  }
  const ta = document.createElement("textarea");
  ta.value = text;
  ta.style.position = "fixed";
  ta.style.opacity = "0";
  document.body.appendChild(ta);
  ta.select();
  try {
    document.execCommand("copy");
    return Promise.resolve();
  } catch (err) {
    return Promise.reject(err);
  } finally {
    ta.remove();
  }
}

function downloadBlob(content, filename, mime) {
  const blob = new Blob([content], { type: mime });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function formatPropValue(val) {
  if (val === null || val === undefined) return "null";
  if (typeof val === "string") return val.length > 90 ? val.slice(0, 87) + "…" : val;
  if (typeof val === "number" || typeof val === "boolean") return String(val);
  if (Array.isArray(val)) return `${val.length} item${val.length === 1 ? "" : "s"}`;
  if (isPlainObject(val)) {
    if (typeof val["@id"] === "string" && Object.keys(val).length === 1) return `→ ${shortId(val["@id"])}`;
    if (val["@type"]) return `{ @type: ${Array.isArray(val["@type"]) ? val["@type"].join(", ") : val["@type"]} }`;
    return `{ ${Object.keys(val).length} keys }`;
  }
  return String(val);
}

async function mount(root) {
  const dataEl = root.querySelector("#jsonld-visualizer-data");
  const appEl = root.querySelector("[data-jlv-app]");
  const fallbackEl = root.querySelector("[data-jlv-fallback]");
  if (!dataEl || !appEl) return;

  let bundle;
  try {
    bundle = JSON.parse(dataEl.textContent || "{}");
  } catch {
    return;
  }
  const presets = bundle.presets ?? [];
  const defaultPreset = presets[0] ?? { id: "default", label: "Example", input: "{}" };

  const state = {
    text: defaultPreset.input,
    presetId: defaultPreset.id,
    merchant: false,
    selectedKey: null,
    activeTab: "checks",
    prettyJson: true,
    mergeJson: true,
    zoom: 1,
    panX: 0,
    panY: 0,
  };

  // Restore shared state from URL hash when present
  const restored = await decodeShareHash(location.hash);
  if (restored) {
    if (restored.presetId) {
      const found = presets.find((p) => p.id === restored.presetId);
      if (found) {
        state.text = found.input;
        state.presetId = found.id;
      }
    } else if (typeof restored.text === "string") {
      state.text = restored.text;
      state.presetId = null;
    }
    state.merchant = Boolean(restored.merchant);
  }

  // Last computed model
  let model = null;

  // Build skeleton DOM
  appEl.textContent = "";

  // Top toolbar strip
  const toolbar = el("div", "jlv__toolbar");
  const presetGroup = el("div", "jlv__presets");
  presetGroup.setAttribute("role", "group");
  presetGroup.setAttribute("aria-label", "Example presets");
  const presetBtns = new Map();
  for (const p of presets) {
    const b = el("button", "jlv__btn jlv__btn--quiet", p.label);
    b.type = "button";
    b.dataset.preset = p.id;
    b.title = p.summary || p.label;
    b.addEventListener("click", () => {
      state.text = p.input;
      state.presetId = p.id;
      state.selectedKey = null;
      state.zoom = 1;
      textarea.value = state.text;
      recompute(true);
      announce(`Loaded ${p.label} preset.`);
    });
    presetBtns.set(p.id, b);
    presetGroup.appendChild(b);
  }

  const actions = el("div", "jlv__actions");
  const mergeBtn = el("button", "jlv__btn jlv__btn--accent");
  mergeBtn.type = "button";
  mergeBtn.append(el("span", "icon", "account_tree"), document.createTextNode(" Merge into @graph"));
  mergeBtn.addEventListener("click", () => {
    if (!model?.extracted?.blocks?.length) return;
    const valid = model.extracted.blocks.filter((b) => b.parsed !== null && b.error === null);
    if (!valid.length) {
      announce("Fix JSON syntax errors before merging.");
      return;
    }
    const merged = mergeBlocksToGraph(valid);
    state.text = JSON.stringify(merged, null, 2);
    state.presetId = null;
    textarea.value = state.text;
    recompute(true);
    announce(`Merged ${valid.length} block${valid.length === 1 ? "" : "s"} into one @graph.`);
  });

  const formatBtn = el("button", "jlv__btn jlv__btn--quiet");
  formatBtn.type = "button";
  formatBtn.append(el("span", "icon", "code"), document.createTextNode(" Format"));
  formatBtn.addEventListener("click", () => {
    if (!model?.extracted?.blocks?.length) return;
    const valid = model.extracted.blocks.filter((b) => b.parsed !== null && b.error === null);
    if (model.extracted.mode === "json" && valid.length === 1) {
      state.text = JSON.stringify(valid[0].parsed, null, 2);
      state.presetId = null;
      textarea.value = state.text;
      recompute(false);
      announce("Formatted JSON.");
    } else if (valid.length > 0) {
      const merged = mergeBlocksToGraph(valid);
      state.text = JSON.stringify(merged, null, 2);
      state.presetId = null;
      textarea.value = state.text;
      recompute(true);
      announce("Extracted and formatted into one @graph.");
    }
  });

  const svgBtn = el("button", "jlv__btn jlv__btn--quiet");
  svgBtn.type = "button";
  svgBtn.append(el("span", "icon", "download"), document.createTextNode(" SVG"));
  svgBtn.addEventListener("click", () => {
    if (!model?.layout?.nodes?.length) {
      announce("No graph nodes to export yet.");
      return;
    }
    const colors = readThemeColors(root);
    const svg = renderGraphSvg(model.layout, {
      selectedKey: null,
      standalone: true,
      colors,
      includeColophon: true,
    });
    downloadBlob(svg, "jsonld-graph.svg", "image/svg+xml;charset=utf-8");
    announce("Downloaded jsonld-graph.svg.");
  });

  const shareBtn = el("button", "jlv__btn jlv__btn--quiet");
  shareBtn.type = "button";
  shareBtn.append(el("span", "icon", "link"), document.createTextNode(" Share link"));
  shareBtn.addEventListener("click", async () => {
    const hash = await encodeShareHash(state);
    if (!hash) {
      announce("Input is too large to fit in a shareable link.");
      return;
    }
    const url = `${location.origin}${location.pathname}${hash}`;
    try {
      history.replaceState(null, "", hash);
    } catch {
      // ignore
    }
    try {
      await copyText(url);
      announce("Copied shareable link to clipboard.");
    } catch {
      announce("Updated URL hash with shareable link.");
    }
  });

  const merchantLabel = el("label", "jlv__check");
  const merchantToggle = el("input");
  merchantToggle.type = "checkbox";
  merchantToggle.checked = state.merchant;
  merchantToggle.addEventListener("change", () => {
    state.merchant = merchantToggle.checked;
    recompute(false);
  });
  merchantLabel.append(merchantToggle, document.createTextNode("Merchant checks"));

  actions.append(merchantLabel, mergeBtn, formatBtn, svgBtn, shareBtn);
  toolbar.append(presetGroup, actions);

  const metaStrip = el("div", "jlv__meta");
  const privacy = el("span", "jlv__privacy");
  privacy.append(el("span", "icon", "info"), document.createTextNode(" Runs locally in your browser. Nothing is uploaded."));
  const statusEl = el("div", "jlv__status");
  statusEl.setAttribute("role", "status");
  statusEl.setAttribute("aria-live", "polite");
  metaStrip.append(privacy, statusEl);

  function announce(msg) {
    statusEl.textContent = msg;
  }

  // Two-column main workspace
  const layoutGrid = el("div", "jlv__layout");

  // Left pane: Editor + Selected Node Inspector
  const leftPane = el("div", "jlv__left");
  const editorCard = el("div", "jlv__panel");
  const editorHead = el("div", "jlv__panel-head");
  const editorTitle = el("label", "jlv__panel-title", "JSON-LD or HTML input");
  editorTitle.htmlFor = "jlv-input";
  const editorActions = el("div", "jlv__panel-actions");
  const clearBtn = el("button", "jlv__btn jlv__btn--ghost", "Clear");
  clearBtn.type = "button";
  clearBtn.addEventListener("click", () => {
    state.text = "";
    state.presetId = null;
    state.selectedKey = null;
    textarea.value = "";
    recompute(false);
    textarea.focus();
  });
  editorActions.append(clearBtn);
  editorHead.append(editorTitle, editorActions);

  const textarea = el("textarea", "jlv__textarea");
  textarea.id = "jlv-input";
  textarea.spellcheck = false;
  textarea.autocomplete = "off";
  textarea.placeholder = "Paste JSON-LD or a full HTML page with <script type=\"application/ld+json\"> tags, or drop a .json/.html file here.";
  textarea.value = state.text;

  let debounceTimer = null;
  textarea.addEventListener("input", () => {
    state.text = textarea.value;
    state.presetId = null;
    clearTimeout(debounceTimer);
    debounceTimer = setTimeout(() => recompute(false), 160);
  });

  // Drag-and-drop file support
  textarea.addEventListener("dragover", (e) => {
    e.preventDefault();
    editorCard.classList.add("is-dragover");
  });
  textarea.addEventListener("dragleave", () => editorCard.classList.remove("is-dragover"));
  textarea.addEventListener("drop", (e) => {
    e.preventDefault();
    editorCard.classList.remove("is-dragover");
    const file = e.dataTransfer?.files?.[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => {
      if (typeof reader.result === "string") {
        state.text = reader.result;
        state.presetId = null;
        state.selectedKey = null;
        textarea.value = state.text;
        recompute(true);
        announce(`Loaded ${file.name}.`);
      }
    };
    reader.readAsText(file);
  });

  const statsBar = el("div", "jlv__stats");
  editorCard.append(editorHead, textarea, statsBar);

  // Selected Node Inspector
  const inspectorCard = el("div", "jlv__panel jlv__inspector");
  leftPane.append(editorCard, inspectorCard);

  // Right pane: Graph stage + tabbed output viewer
  const rightPane = el("div", "jlv__right");

  const graphCard = el("div", "jlv__panel jlv__graph-card");
  const graphHead = el("div", "jlv__panel-head");
  const graphTitle = el("span", "jlv__panel-title");
  graphTitle.append(el("span", "icon", "account_tree"), document.createTextNode(" Entity @graph"));

  const zoomBar = el("div", "jlv__zoom");
  const zoomOut = el("button", "jlv__btn jlv__btn--ghost", "−");
  zoomOut.type = "button";
  zoomOut.setAttribute("aria-label", "Zoom out");
  const zoomIn = el("button", "jlv__btn jlv__btn--ghost", "+");
  zoomIn.type = "button";
  zoomIn.setAttribute("aria-label", "Zoom in");
  const zoomFit = el("button", "jlv__btn jlv__btn--ghost", "Fit");
  zoomFit.type = "button";
  zoomOut.addEventListener("click", () => { state.zoom = Math.max(0.4, +(state.zoom - 0.15).toFixed(2)); applyZoom(); });
  zoomIn.addEventListener("click", () => { state.zoom = Math.min(2.0, +(state.zoom + 0.15).toFixed(2)); applyZoom(); });
  zoomFit.addEventListener("click", () => { state.zoom = 1; applyZoom(); });
  zoomBar.append(zoomOut, zoomIn, zoomFit);
  graphHead.append(graphTitle, zoomBar);

  const stage = el("div", "jlv__stage");
  stage.setAttribute("aria-label", "Interactive entity graph");

  const legend = el("div", "jlv__legend");
  const legendItems = [
    ["jlv__dot--ref", "@id link"],
    ["jlv__dot--inline", "Inline object"],
    ["jlv__dot--err", "Dangling / error"],
    ["jlv__dot--warn", "Advice / orphan"],
    ["jlv__dot--ok", "Valid"],
  ];
  for (const [cls, text] of legendItems) {
    const item = el("span", "jlv__legend-item");
    item.append(el("span", `jlv__dot ${cls}`), document.createTextNode(text));
    legend.appendChild(item);
  }
  graphCard.append(graphHead, stage, legend);

  // Tabbed viewer (shares Bevel quiet surface treatment via .jlv__viewer in site.css)
  const viewer = el("div", "jlv__viewer");
  const tabBar = el("div", "jlv__tabs");
  tabBar.setAttribute("role", "tablist");
  tabBar.setAttribute("aria-label", "Inspection results and exports");

  const tabs = [
    { id: "checks", label: "Checks" },
    { id: "preview", label: "Search preview" },
    { id: "jsonld", label: "Safe JSON-LD" },
    { id: "bevel", label: "Bevel C#" },
  ];
  const tabButtons = new Map();
  const tabPanels = new Map();

  for (const t of tabs) {
    const btn = el("button", "jlv__tab", t.label);
    btn.type = "button";
    btn.id = `jlv-tab-${t.id}`;
    btn.setAttribute("role", "tab");
    btn.setAttribute("aria-controls", `jlv-panel-${t.id}`);
    btn.addEventListener("click", () => {
      state.activeTab = t.id;
      renderTabs();
    });
    tabButtons.set(t.id, btn);
    tabBar.appendChild(btn);

    const panel = el("div", "jlv__out");
    panel.id = `jlv-panel-${t.id}`;
    panel.setAttribute("role", "tabpanel");
    panel.setAttribute("aria-labelledby", btn.id);
    tabPanels.set(t.id, panel);
  }

  viewer.append(tabBar, ...tabs.map((t) => tabPanels.get(t.id)));
  rightPane.append(graphCard, viewer);
  layoutGrid.append(leftPane, rightPane);
  appEl.append(toolbar, metaStrip, layoutGrid);

  function applyZoom() {
    const svg = stage.querySelector("svg");
    if (!svg || !model?.layout) return;
    if (state.zoom === 1) {
      svg.style.width = "100%";
      svg.style.height = "auto";
    } else {
      svg.style.width = `${Math.round(model.layout.width * state.zoom)}px`;
      svg.style.height = "auto";
    }
  }

  function renderStats() {
    statsBar.textContent = "";
    const { extracted, graph, validation } = model;
    const chip = (label, value, tone = "") => {
      const c = el("span", `jlv__stat${tone ? ` jlv__stat--${tone}` : ""}`);
      c.append(el("strong", "", value), document.createTextNode(` ${label}`));
      return c;
    };
    statsBar.append(
      chip(extracted.blockCount === 1 ? "block" : "blocks", extracted.blockCount),
      chip(graph.nodes.filter((n) => !n.missing).length === 1 ? "node" : "nodes", graph.nodes.filter((n) => !n.missing).length),
      chip(graph.edges.length === 1 ? "link" : "links", graph.edges.length),
      chip(validation.errorCount === 1 ? "error" : "errors", validation.errorCount, validation.errorCount > 0 ? "err" : "ok"),
      chip("advice", validation.warningCount, validation.warningCount > 0 ? "warn" : "ok"),
    );
  }

  function renderGraph() {
    stage.textContent = "";
    if (model.layout.nodes.length === 0) {
      const empty = el("div", "jlv__empty");
      empty.append(
        el("span", "icon", "data_object"),
        el("p", "", state.text.trim() ? "Fix the input errors or paste a JSON-LD block to see its graph." : "Paste JSON-LD or HTML in the editor to visualize its @graph."),
      );
      stage.appendChild(empty);
      return;
    }

    const colors = readThemeColors(root);
    const markup = renderGraphSvg(model.layout, {
      selectedKey: state.selectedKey,
      standalone: false,
      colors,
      includeColophon: false,
    });
    const svgEl = parseSvgFragment(markup);
    if (!svgEl) return;

    svgEl.addEventListener("click", (e) => {
      const nodeEl = e.target.closest?.("[data-node-key]");
      if (!nodeEl) {
        if (state.selectedKey !== null) {
          state.selectedKey = null;
          renderGraph();
          renderInspector();
        }
        return;
      }
      const key = nodeEl.getAttribute("data-node-key");
      state.selectedKey = state.selectedKey === key ? null : key;
      renderGraph();
      renderInspector();
    });

    svgEl.addEventListener("keydown", (e) => {
      if (e.key !== "Enter" && e.key !== " ") return;
      const nodeEl = e.target.closest?.("[data-node-key]");
      if (!nodeEl) return;
      e.preventDefault();
      const key = nodeEl.getAttribute("data-node-key");
      state.selectedKey = state.selectedKey === key ? null : key;
      renderGraph();
      renderInspector();
    });

    stage.appendChild(svgEl);
    applyZoom();
  }

  function renderInspector() {
    inspectorCard.textContent = "";
    const head = el("div", "jlv__panel-head");
    const node = state.selectedKey ? model.graph.nodes.find((n) => n.key === state.selectedKey) : null;

    if (!node) {
      head.append(el("span", "jlv__panel-title", "Node inspector"));
      inspectorCard.append(
        head,
        el("p", "jlv__inspector-empty", "Click any node in the graph to inspect its @type, @id, linked edges, and checks."),
      );
      return;
    }

    head.append(el("span", "jlv__panel-title", `${node.types.join(" + ")} · ${node.label}`));
    const closeBtn = el("button", "jlv__btn jlv__btn--ghost");
    closeBtn.type = "button";
    closeBtn.setAttribute("aria-label", "Clear selection");
    closeBtn.appendChild(el("span", "icon", "close"));
    closeBtn.addEventListener("click", () => {
      state.selectedKey = null;
      renderGraph();
      renderInspector();
    });
    head.appendChild(closeBtn);
    inspectorCard.appendChild(head);

    const body = el("div", "jlv__inspector-body");
    if (node.id) {
      const idRow = el("div", "jlv__id-row");
      idRow.append(el("span", "jlv__id-label", "@id"), el("code", "", node.id));
      body.appendChild(idRow);
    }

    if (node.missing) {
      body.appendChild(el("p", "jlv__note jlv__note--err", "No node in this document defines this @id. Add a matching node or fix the reference."));
    } else {
      const props = Object.keys(node.raw).filter((k) => k !== "@context" && k !== "@id" && k !== "@type");
      if (props.length > 0) {
        const list = el("dl", "jlv__props");
        for (const p of props.slice(0, 14)) {
          list.append(el("dt", "", p), el("dd", "", formatPropValue(node.raw[p])));
        }
        body.appendChild(list);
      }
    }

    const nodeIssues = model.validation.issues.filter((i) => i.nodeKey === node.key);
    if (nodeIssues.length > 0) {
      const ul = el("ul", "jlv__node-issues");
      for (const iss of nodeIssues) {
        const li = el("li", `jlv__issue jlv__issue--${iss.severity}`);
        li.append(el("code", "jlv__code-pill", iss.code), el("span", "", iss.message));
        ul.appendChild(li);
      }
      body.appendChild(ul);
    } else if (!node.missing) {
      body.appendChild(el("p", "jlv__note jlv__note--ok", "No issues reported for this node."));
    }

    inspectorCard.appendChild(body);
  }

  function renderTabs() {
    for (const t of tabs) {
      const active = state.activeTab === t.id;
      const btn = tabButtons.get(t.id);
      btn.setAttribute("aria-selected", active ? "true" : "false");
      btn.tabIndex = active ? 0 : -1;
      tabPanels.get(t.id).hidden = !active;
    }
    const checksBtn = tabButtons.get("checks");
    const total = (model?.validation.errorCount ?? 0) + (model?.validation.warningCount ?? 0);
    checksBtn.textContent = total > 0 ? `Checks (${total})` : "Checks (OK)";
  }

  function renderChecksPanel() {
    const panel = tabPanels.get("checks");
    panel.textContent = "";

    const head = el("div", "jlv__out-head");
    const stamp = el("span", "jlv__out-note", `Pinned Google guidance checked ${bundle.checkedOn || "2026-12-03"}`);
    head.append(el("span", "jlv__file", "Validation report"), stamp);
    panel.appendChild(head);

    const { issues } = model.validation;
    if (issues.length === 0) {
      const ok = el("div", "jlv__checks-ok");
      ok.append(
        el("span", "icon", "rule"),
        el("span", "", "All checks passed. No script-safety hazards, conflicting @id values, or missing Google properties found."),
      );
      panel.appendChild(ok);
      return;
    }

    const list = el("ul", "jlv__issue-list");
    for (const iss of issues) {
      const li = el("li", `jlv__issue-row jlv__issue-row--${iss.severity}`);
      const iconName = iss.severity === "error" ? "error" : "warning";
      const top = el("div", "jlv__issue-top");
      top.append(
        el("span", "icon", iconName),
        el("code", "jlv__code-pill", iss.code),
        el("span", "jlv__issue-sev", iss.severity === "error" ? "Error" : "Advice"),
      );
      if (iss.nodeKey) {
        const jump = el("button", "jlv__link-btn", iss.nodeLabel);
        jump.type = "button";
        jump.addEventListener("click", () => {
          state.selectedKey = iss.nodeKey;
          renderGraph();
          renderInspector();
        });
        top.appendChild(jump);
      } else {
        top.appendChild(el("span", "jlv__issue-node", iss.nodeLabel));
      }

      const msg = el("p", "jlv__issue-msg", iss.message);
      if (iss.docUrl) {
        const a = el("a", "jlv__issue-doc", "Docs");
        a.href = iss.docUrl;
        a.target = "_blank";
        a.rel = "noopener";
        top.appendChild(a);
      }
      li.append(top, msg);
      list.appendChild(li);
    }
    panel.appendChild(list);
  }

  function renderPreviewPanel() {
    const panel = tabPanels.get("preview");
    panel.textContent = "";

    const head = el("div", "jlv__out-head");
    head.append(el("span", "jlv__file", "Simulated rich result preview"), el("span", "jlv__out-note", "Illustrative only; search engines choose what to display."));
    panel.appendChild(head);

    const p = buildRichPreview(model.graph);
    const wrap = el("div", "jlv__serp-wrap");
    const card = el("div", "jlv__serp");
    const siteRow = el("div", "jlv__serp-site");
    siteRow.append(el("span", "jlv__serp-icon", (p.siteName || "S")[0].toUpperCase()));
    const siteText = el("div", "jlv__serp-site-text");
    siteText.append(el("div", "jlv__serp-name", p.siteName), el("div", "jlv__serp-url", p.trail));
    siteRow.appendChild(siteText);

    const title = el("div", "jlv__serp-title", p.title);
    const desc = el("div", "jlv__serp-desc", p.description || "Add a description or headline to preview your search snippet.");
    card.append(siteRow, title, desc);

    if (p.meta.length > 0) {
      const meta = el("div", "jlv__serp-meta");
      for (const m of p.meta) meta.appendChild(el("span", "jlv__serp-chip", m));
      card.appendChild(meta);
    }
    wrap.appendChild(card);
    panel.appendChild(wrap);
  }

  function renderJsonLdPanel() {
    const panel = tabPanels.get("jsonld");
    panel.textContent = "";

    const codeText = emitSafeJsonLd(model.extracted.blocks, { pretty: state.prettyJson, merge: state.mergeJson });

    const head = el("div", "jlv__out-head");
    head.append(el("span", "jlv__file", "Safe <script type=\"application/ld+json\">"));

    const acts = el("div", "jlv__out-actions");
    const mergeToggle = el("button", "jlv__btn jlv__btn--ghost", state.mergeJson ? "Merged" : "Per block");
    mergeToggle.type = "button";
    mergeToggle.addEventListener("click", () => {
      state.mergeJson = !state.mergeJson;
      renderJsonLdPanel();
    });
    const prettyToggle = el("button", "jlv__btn jlv__btn--ghost", state.prettyJson ? "Pretty" : "Minified");
    prettyToggle.type = "button";
    prettyToggle.addEventListener("click", () => {
      state.prettyJson = !state.prettyJson;
      renderJsonLdPanel();
    });
    const copyBtn = el("button", "jlv__btn jlv__btn--quiet", "Copy");
    copyBtn.type = "button";
    copyBtn.addEventListener("click", async () => {
      await copyText(codeText);
      announce("Copied safe JSON-LD script block.");
    });
    const dlBtn = el("button", "jlv__btn jlv__btn--quiet", "Download");
    dlBtn.type = "button";
    dlBtn.addEventListener("click", () => {
      downloadBlob(codeText, "structured-data.html", "text/html;charset=utf-8");
      announce("Downloaded structured-data.html.");
    });
    acts.append(mergeToggle, prettyToggle, copyBtn, dlBtn);
    head.appendChild(acts);

    const note = el("p", "jlv__out-note", "Escapes '<' as \\u003C and '>' as \\u003E so text values cannot close the script tag.");
    const pre = el("pre", "jlv__code");
    pre.appendChild(el("code", "", codeText || "// Paste valid JSON-LD to generate a safe script tag."));
    panel.append(head, note, pre);
  }

  function renderBevelPanel() {
    const panel = tabPanels.get("bevel");
    panel.textContent = "";

    const generated = emitBevelStructuredData(model.graph);
    const head = el("div", "jlv__out-head");
    head.append(el("span", "jlv__file", "Bevel.StructuredData (C# & Razor)"));

    const acts = el("div", "jlv__out-actions");
    const copyBtn = el("button", "jlv__btn jlv__btn--quiet", "Copy");
    copyBtn.type = "button";
    copyBtn.addEventListener("click", async () => {
      await copyText(generated.combined);
      announce("Copied Bevel.StructuredData C# and Razor code.");
    });
    acts.append(copyBtn);
    head.appendChild(acts);

    const cta = el("div", "jlv__cta");
    const ctaText = el("div", "jlv__cta-text");
    ctaText.append(
      el("strong", "", "Validate every page at build time with Bevel.StructuredData. "),
      document.createTextNode("Run "),
      el("code", "", "dotnet add package Bevel.StructuredData"),
      document.createTextNode(" to emit escaped JSON-LD from typed C# records and fail exports on invalid markup."),
    );
    const ctaLink = el("a", "jlv__btn jlv__btn--accent", "Set it up");
    ctaLink.href = `${root.dataset.base || "/"}extensions/bevel-structureddata/setup/`.replace(/\/+/g, "/");
    cta.append(ctaText, ctaLink);

    const pre = el("pre", "jlv__code");
    pre.appendChild(el("code", "", generated.combined));
    panel.append(head, cta, pre);
  }

  function recompute(clearInvalidSelection) {
    const extracted = extractInput(state.text);
    const graph = analyzeGraph(extracted.blocks);
    const validation = validateDocument(extracted, graph, bundle, { merchantListing: state.merchant });
    const layout = layoutGraph(graph);
    model = { extracted, graph, validation, layout };

    if (clearInvalidSelection || (state.selectedKey && !graph.nodes.some((n) => n.key === state.selectedKey))) {
      state.selectedKey = null;
    }

    for (const [id, b] of presetBtns) {
      b.setAttribute("aria-pressed", state.presetId === id ? "true" : "false");
    }

    merchantLabel.hidden = !graph.hasProduct;
    mergeBtn.classList.toggle("jlv__btn--accent", graph.needsMerge);
    mergeBtn.classList.toggle("jlv__btn--quiet", !graph.needsMerge);
    mergeBtn.disabled = !graph.needsMerge && extracted.blockCount <= 1;

    renderStats();
    renderGraph();
    renderInspector();
    renderChecksPanel();
    renderPreviewPanel();
    renderJsonLdPanel();
    renderBevelPanel();
    renderTabs();
  }

  // Re-render SVG colors when the site theme toggles
  const observer = new MutationObserver(() => {
    if (model) renderGraph();
  });
  observer.observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });
  window.matchMedia?.("(prefers-color-scheme: dark)")?.addEventListener?.("change", () => {
    if (model) renderGraph();
  });

  if (fallbackEl) fallbackEl.hidden = true;
  appEl.hidden = false;
  recompute(false);
}

for (const root of document.querySelectorAll("[data-jlv]")) {
  mount(root);
}
