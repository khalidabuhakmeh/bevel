/*
 * Bevel & Bottle: demo cart and pretend checkout. Vanilla JS, no dependencies, works in static exported HTML.
 *
 * What it keeps:   [{ sku, qty }] in localStorage, namespaced by the site's PathBase. Nothing else: no prices, no
 *                  titles, no personal data.
 * Where prices come from:  /catalog.json (generated from the product Markdown). Money is integer cents; the only
 *                  conversion to dollars is for display.
 * How it renders:  DOM APIs and textContent only. No innerHTML anywhere, so catalog or storage text can never become markup.
 * Configuration:   data-shop-* attributes on <body>, written by the layout through ISiteLinks (so they are PathBase-safe).
 *
 * Test hooks (see README): [data-add-to-cart], [data-cart-count], [data-cart-root], [data-checkout-root],
 * [data-confirmation-root], [data-add-status], #cart-live, and ?fail on /checkout to preview a failed simulation.
 */
(() => {
  "use strict";

  const body = document.body;
  const cfg = {
    catalog: body.dataset.shopCatalog,
    cart: body.dataset.shopCart,
    checkout: body.dataset.shopCheckout,
    confirmation: body.dataset.shopConfirmation,
    shop: body.dataset.shopHome,
  };
  if (!cfg.catalog) return;

  // ---------------------------------------------------------------- constants and namespacing
  const SKU_RE = /^[A-Z0-9][A-Z0-9-]{2,31}$/;
  const REF_RE = /^DEMO-[A-Z2-9]{6}$/;
  const MAX_STORED_CHARS = 4096;
  const MAX_PRICE_CENTS = 10000000;
  const DEFAULT_MAX_QTY = 10;
  const DEFAULT_MAX_LINES = 20;
  const FETCH_TIMEOUT_MS = 8000;
  const FAKE_PROCESSING_MS = 1400;

  // The path base keeps two copies of the sample (or two samples) on one origin from sharing a cart.
  const basePath = (() => {
    try {
      return new URL(cfg.catalog, location.href).pathname.replace(/\/catalog\.json$/, "").replace(/\/+$/, "");
    } catch {
      return "";
    }
  })();
  const NS = "bevel-bottle:" + (basePath || "/");
  const CART_KEY = NS + ":cart:v1";
  const ORDER_KEY = NS + ":order:v1";

  // ---------------------------------------------------------------- storage with a memory fallback
  const memory = { cart: [], order: null };
  let storageOk = probe(() => window.localStorage);
  let sessionOk = probe(() => window.sessionStorage);

  function probe(get) {
    try {
      const s = get();
      const k = "__probe__";
      s.setItem(k, "1");
      s.removeItem(k);
      return true;
    } catch {
      return false;
    }
  }

  // ---------------------------------------------------------------- small helpers
  const clamp = (n, lo, hi) => Math.min(hi, Math.max(lo, n));
  const isCents = (n) => Number.isSafeInteger(n) && n >= 0;
  const safePath = (u) => (typeof u === "string" && /^\/(?!\/)[^\\\s]*$/.test(u) ? u : null);

  function el(tag, props, ...kids) {
    const node = document.createElement(tag);
    if (props) {
      for (const [k, v] of Object.entries(props)) {
        if (v === undefined || v === null || v === false) continue;
        if (k === "class") node.className = v;
        else if (k === "text") node.textContent = v;
        else if (k === "on") for (const [ev, fn] of Object.entries(v)) node.addEventListener(ev, fn);
        else node.setAttribute(k, v === true ? "" : String(v));
      }
    }
    for (const kid of kids.flat()) {
      if (kid === null || kid === undefined || kid === false) continue;
      node.append(kid instanceof Node ? kid : document.createTextNode(String(kid)));
    }
    return node;
  }

  let moneyFormatter;

  /** Exact for integer cents: dollars are grouped by Intl, the cents are padded as text, so no float ever shows. */
  function money(cents) {
    if (!isCents(cents)) return "—";
    const dollars = Math.trunc(cents / 100);
    let grouped;
    try {
      moneyFormatter ??= new Intl.NumberFormat("en-US");
      grouped = moneyFormatter.format(dollars);
    } catch {
      grouped = String(dollars);
    }
    return "$" + grouped + "." + String(cents % 100).padStart(2, "0");
  }

  const plural = (n, one, many) => (n === 1 ? one : many);

  // ---------------------------------------------------------------- catalog (the only source of prices)
  let catalogPromise = null;

  function loadCatalog(fresh) {
    if (fresh || !catalogPromise) {
      catalogPromise = fetchCatalog().catch((err) => {
        catalogPromise = null; // a failure must not be cached: the next try asks the network again
        throw err;
      });
    }
    return catalogPromise;
  }

  async function fetchCatalog() {
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), FETCH_TIMEOUT_MS);
    try {
      const res = await fetch(cfg.catalog, { headers: { Accept: "application/json" }, cache: "no-cache", signal: ctrl.signal });
      if (!res.ok) throw new Error("catalog HTTP " + res.status);
      return normalizeCatalog(await res.json());
    } finally {
      clearTimeout(timer);
    }
  }

  function normalizeCatalog(data) {
    if (!data || typeof data !== "object" || !Array.isArray(data.products)) throw new Error("catalog shape");
    const products = new Map();
    for (const p of data.products) {
      if (!p || typeof p !== "object") continue;
      if (typeof p.sku !== "string" || !SKU_RE.test(p.sku)) continue;
      if (!Number.isSafeInteger(p.priceCents) || p.priceCents < 1 || p.priceCents > MAX_PRICE_CENTS) continue;
      if (typeof p.title !== "string" || p.title.length === 0 || p.title.length > 120) continue;
      products.set(p.sku, {
        sku: p.sku,
        title: p.title,
        priceCents: p.priceCents,
        available: p.available === true,
        size: typeof p.size === "string" ? p.size.slice(0, 60) : "",
        url: safePath(p.url),
      });
    }
    const ship = data.shipping && typeof data.shipping === "object" ? data.shipping : {};
    return {
      products,
      maxQty: Number.isInteger(data.maxQuantity) ? clamp(data.maxQuantity, 1, 99) : DEFAULT_MAX_QTY,
      maxLines: Number.isInteger(data.maxLines) ? clamp(data.maxLines, 1, 50) : DEFAULT_MAX_LINES,
      shipping: {
        flatRateCents: isCents(ship.flatRateCents) ? ship.flatRateCents : 0,
        freeOverCents: isCents(ship.freeOverCents) ? ship.freeOverCents : 0,
        name: typeof ship.name === "string" ? ship.name.slice(0, 80) : "Demo shipping",
      },
    };
  }

  // ---------------------------------------------------------------- cart storage: validate everything that comes out
  /** Turns untrusted data into clean [{sku, qty}] lines. Reports what had to be dropped or adjusted. */
  function sanitize(raw, maxQty, maxLines) {
    const out = [];
    const bySku = new Map();
    let dropped = 0;
    let adjusted = 0;
    if (!Array.isArray(raw)) return { lines: [], dropped: 1, adjusted: 0 };
    for (const entry of raw) {
      if (!entry || typeof entry !== "object" || Array.isArray(entry) || typeof entry.sku !== "string" || !SKU_RE.test(entry.sku) || !Number.isInteger(entry.qty) || entry.qty < 1) {
        dropped++;
        continue;
      }
      const existing = bySku.get(entry.sku);
      if (existing) {
        existing.qty = Math.min(maxQty, existing.qty + Math.min(entry.qty, maxQty));
        adjusted++;
        continue;
      }
      if (out.length >= maxLines) {
        dropped++;
        continue;
      }
      if (entry.qty > maxQty) adjusted++;
      const line = { sku: entry.sku, qty: Math.min(entry.qty, maxQty) };
      bySku.set(line.sku, line);
      out.push(line);
    }
    return { lines: out, dropped, adjusted };
  }

  /** Reads the stored cart. `corrupt` is true when the stored text could not be used at all. */
  function readCart(maxQty = DEFAULT_MAX_QTY, maxLines = DEFAULT_MAX_LINES) {
    if (!storageOk) return { ...sanitize(memory.cart, maxQty, maxLines), corrupt: false };
    let text;
    try {
      text = window.localStorage.getItem(CART_KEY);
    } catch {
      storageOk = false;
      return { ...sanitize(memory.cart, maxQty, maxLines), corrupt: false };
    }
    if (text === null) return { lines: [], dropped: 0, adjusted: 0, corrupt: false };
    if (text.length > MAX_STORED_CHARS) return { lines: [], dropped: 0, adjusted: 0, corrupt: true };
    let parsed;
    try {
      parsed = JSON.parse(text);
    } catch {
      return { lines: [], dropped: 0, adjusted: 0, corrupt: true };
    }
    if (!Array.isArray(parsed)) return { lines: [], dropped: 0, adjusted: 0, corrupt: true };
    return { ...sanitize(parsed, maxQty, maxLines), corrupt: false };
  }

  /** Stores only sku + qty. Returns false when the browser refused (the cart then lives in memory for this page). */
  function writeCart(lines) {
    memory.cart = lines.map((l) => ({ sku: l.sku, qty: l.qty }));
    if (!storageOk) return false;
    try {
      if (memory.cart.length === 0) window.localStorage.removeItem(CART_KEY);
      else window.localStorage.setItem(CART_KEY, JSON.stringify(memory.cart));
      return true;
    } catch {
      storageOk = false; // quota or privacy mode: fall back for the rest of this page
      return false;
    }
  }

  const countItems = (lines) => lines.reduce((n, l) => n + l.qty, 0);

  /** Applies the catalog to a cart: unknown and sold-out products go, and the user is told. */
  function reconcile(read, catalog) {
    const { lines, dropped, adjusted, corrupt } = sanitize(read.lines, catalog.maxQty, catalog.maxLines);
    const kept = [];
    const removed = [];
    for (const line of lines) {
      const p = catalog.products.get(line.sku);
      if (!p) removed.push("an item that is no longer in the catalog");
      else if (!p.available) removed.push(p.title + " (sold out)");
      else kept.push(line);
    }
    const notices = [];
    if (read.corrupt || corrupt) notices.push("Your saved cart could not be read, so it was cleared.");
    if (dropped + read.dropped > 0) notices.push("Some saved entries were not valid and were removed.");
    if (adjusted + read.adjusted > 0) notices.push("Some quantities were adjusted to the limit of " + catalog.maxQty + ".");
    if (removed.length) notices.push("Removed from your cart: " + removed.join(", ") + ".");
    const changed = notices.length > 0;
    return { lines: kept, notices, changed };
  }

  function totals(lines, catalog) {
    let subtotal = 0;
    for (const l of lines) subtotal += catalog.products.get(l.sku).priceCents * l.qty; // integer cents, bounded
    const s = catalog.shipping;
    const shipping = subtotal === 0 || (s.freeOverCents > 0 && subtotal >= s.freeOverCents) ? 0 : s.flatRateCents;
    return { subtotal, shipping, total: subtotal + shipping };
  }

  // ---------------------------------------------------------------- header count + announcements
  const live = document.getElementById("cart-live");

  function announce(text) {
    if (!live) return;
    live.textContent = "";
    // A changed text node is what makes screen readers speak; the timeout lets the empty state register first.
    setTimeout(() => (live.textContent = text), 30);
  }

  function updateHeader() {
    const lines = readCart().lines;
    const n = countItems(lines);
    for (const badge of document.querySelectorAll("[data-cart-count]")) {
      badge.textContent = String(n);
      badge.hidden = n === 0;
    }
    for (const link of document.querySelectorAll("[data-cart-link]")) {
      link.setAttribute("aria-label", n === 0 ? "Cart, empty" : "Cart, " + n + " " + plural(n, "item", "items"));
    }
  }

  // ---------------------------------------------------------------- add to cart
  function statusFor(btn) {
    return btn.closest("[data-product-page]")?.querySelector("[data-add-status]") ?? null;
  }

  function say(btn, text, kind) {
    const target = statusFor(btn);
    if (target) {
      target.textContent = text;
      target.dataset.kind = kind;
    }
    announce(text);
  }

  async function onAdd(btn) {
    const sku = btn.dataset.sku;
    const title = btn.dataset.title || "This product";
    if (!sku || !SKU_RE.test(sku)) return say(btn, "That product could not be added.", "error");
    btn.disabled = true;
    btn.setAttribute("aria-busy", "true");
    try {
      let catalog;
      try {
        catalog = await loadCatalog();
      } catch {
        return say(btn, "We couldn't reach the catalog, so nothing was added. Check your connection and try again.", "error");
      }
      const product = catalog.products.get(sku);
      if (!product) return say(btn, title + " isn't in the catalog right now, so it wasn't added.", "error");
      if (!product.available) return say(btn, product.title + " is sold out.", "error");

      const read = readCart(catalog.maxQty, catalog.maxLines);
      const lines = read.lines;
      const existing = lines.find((l) => l.sku === sku);
      if (existing) {
        if (existing.qty >= catalog.maxQty) return say(btn, "You already have the most of " + product.title + " that one demo order allows (" + catalog.maxQty + ").", "error");
        existing.qty += 1;
      } else {
        if (lines.length >= catalog.maxLines) return say(btn, "Your cart is full (" + catalog.maxLines + " different products). Remove one to add another.", "error");
        lines.push({ sku, qty: 1 });
      }
      const saved = writeCart(lines);
      updateHeader();
      const n = countItems(lines);
      let text = "Added " + product.title + ". Your cart has " + n + " " + plural(n, "item", "items") + ".";
      if (!saved) text += " Your browser is blocking storage, so this cart only lasts until you leave this page.";
      say(btn, text, saved ? "ok" : "warn");
      flashLabel(btn);
    } finally {
      btn.disabled = false;
      btn.removeAttribute("aria-busy");
    }
  }

  function flashLabel(btn) {
    const label = btn.querySelector("span");
    if (!label) return;
    const original = label.textContent;
    label.textContent = "Added";
    setTimeout(() => (label.textContent = original), 1600);
  }

  document.addEventListener("click", (e) => {
    const btn = e.target instanceof Element ? e.target.closest("[data-add-to-cart]") : null;
    if (btn && !btn.disabled) {
      e.preventDefault();
      onAdd(btn);
    }
  });

  // ---------------------------------------------------------------- shared view pieces
  function notice(text, kind) {
    return el("p", { class: "notice" + (kind ? " notice--" + kind : "") }, text);
  }

  function storageWarning() {
    return notice(
      "Your browser is blocking site storage. This cart is held in memory and will be lost when you leave the page, so " +
        "it can't follow you from the shop to checkout. Allow storage for this site to use the demo cart.",
      "warn"
    );
  }

  function errorView(message, retry) {
    return el(
      "div",
      { class: "state state--error", role: "alert" },
      el("h2", { text: "Something went wrong", tabindex: "-1", "data-focus-id": "heading" }),
      el("p", { text: message }),
      el("div", { class: "state__actions" },
        retry ? el("button", { type: "button", class: "btn", on: { click: retry } }, "Try again") : null,
        el("a", { class: "btn btn--ghost", href: cfg.shop }, "Back to the shop"))
    );
  }

  function emptyView(title, text, headingTag = "h2") {
    return el(
      "div",
      { class: "state" },
      el(headingTag, { text: title, tabindex: "-1", "data-focus-id": "heading" }),
      el("p", { text }),
      el("div", { class: "state__actions" }, el("a", { class: "btn", href: cfg.shop }, "Browse the shop"))
    );
  }

  function productName(p) {
    return p.url ? el("a", { href: p.url }, p.title) : el("span", { text: p.title });
  }

  function thumbFor(sku) {
    const tpl = document.getElementById("cart-thumbs");
    if (!(tpl instanceof HTMLTemplateElement)) return null;
    const holder = [...tpl.content.children].find((n) => n.dataset.thumbSku === sku);
    const media = holder && holder.firstElementChild;
    return media ? media.cloneNode(true) : null;
  }

  function summaryList(t, catalog) {
    const s = catalog.shipping;
    return el(
      "dl",
      { class: "totals" },
      el("div", null, el("dt", { text: "Subtotal" }), el("dd", { text: money(t.subtotal) })),
      el("div", null, el("dt", { text: "Shipping (demo)" }), el("dd", { text: t.shipping === 0 ? "Free" : money(t.shipping) })),
      el("div", { class: "totals__total" }, el("dt", { text: "Estimated total" }), el("dd", { text: money(t.total) }))
    );
  }

  function shippingHint(t, catalog) {
    const s = catalog.shipping;
    if (t.subtotal === 0 || s.freeOverCents === 0 || t.subtotal >= s.freeOverCents) return null;
    return el("p", { class: "hint" }, "Add " + money(s.freeOverCents - t.subtotal) + " more for free demo shipping.");
  }

  /** Re-renders and puts keyboard focus back where the user was. */
  function mount(root, build) {
    const focusId = document.activeElement instanceof HTMLElement ? document.activeElement.dataset.focusId : null;
    root.replaceChildren(build());
    root.removeAttribute("aria-busy");
    const target = (focusId && root.querySelector('[data-focus-id="' + focusId + '"]')) || null;
    if (target instanceof HTMLElement) target.focus();
  }

  // ---------------------------------------------------------------- cart page
  async function renderCart(root, opts = {}) {
    let catalog;
    try {
      catalog = await loadCatalog();
    } catch {
      mount(root, () => errorView("We couldn't load the shop's catalog, so prices can't be shown. Your saved cart is untouched.", () => renderCart(root)));
      return;
    }
    const read = readCart(catalog.maxQty, catalog.maxLines);
    const result = reconcile(read, catalog);
    if (result.changed) writeCart(result.lines);
    updateHeader();
    const notices = [...(opts.notices ?? []), ...result.notices];
    const lines = result.lines;

    mount(root, () => {
      const wrap = el("div", { class: "cart" });
      const alerts = el("div", { class: "notices", role: "status" });
      if (!storageOk) alerts.append(storageWarning());
      for (const n of notices) alerts.append(notice(n, "warn"));
      wrap.append(alerts);

      if (lines.length === 0) {
        wrap.append(emptyView("Your cart is empty", "Nothing here yet. The shop has six invented products to try."));
        return wrap;
      }

      const t = totals(lines, catalog);
      const list = el("ul", { class: "cart-lines", role: "list" });
      for (const line of lines) list.append(lineView(root, line, catalog));

      const aside = el(
        "aside",
        { class: "cart-summary", "aria-labelledby": "summary-heading" },
        el("h2", { id: "summary-heading", text: "Order summary", tabindex: "-1", "data-focus-id": "heading" }),
        summaryList(t, catalog),
        shippingHint(t, catalog),
        el("p", { class: "hint" }, "Demo only: no taxes are calculated and nothing is charged."),
        el("div", { class: "cart-summary__actions" },
          el("a", { class: "btn", href: cfg.checkout }, "Continue to demo checkout"),
          el("a", { class: "btn btn--ghost", href: cfg.shop }, "Keep browsing"),
          el("button", { type: "button", class: "link-btn", "data-clear-cart": "", on: { click: () => clearCart(root) } }, "Clear cart"))
      );
      wrap.append(el("div", { class: "cart__grid" }, list, aside));
      return wrap;
    });
  }

  function lineView(root, line, catalog) {
    const p = catalog.products.get(line.sku);
    const media = el("div", { class: "cart-line__media" });
    const thumb = thumbFor(line.sku);
    if (thumb) media.append(thumb);

    const qty = el("input", {
      type: "number",
      class: "qty__input",
      inputmode: "numeric",
      min: 1,
      max: catalog.maxQty,
      step: 1,
      value: line.qty,
      "aria-label": "Quantity for " + p.title,
      "data-focus-id": "qty-" + line.sku,
      "data-qty-input": line.sku,
    });
    qty.addEventListener("change", () => {
      const text = qty.value.trim();
      const n = /^\d+$/.test(text) ? Number(text) : NaN;
      if (!Number.isInteger(n) || n < 1 || n > catalog.maxQty) {
        qty.value = String(line.qty);
        renderCart(root, { notices: ["Quantity must be a whole number from 1 to " + catalog.maxQty + "."] });
        return;
      }
      setQty(root, line.sku, n);
    });

    const step = (delta, label, icon) =>
      el("button", {
        type: "button",
        class: "qty__btn",
        "aria-label": label + " " + p.title,
        "data-focus-id": (delta < 0 ? "dec-" : "inc-") + line.sku,
        disabled: delta < 0 ? line.qty <= 1 : line.qty >= catalog.maxQty,
        on: { click: () => setQty(root, line.sku, line.qty + delta) },
      }, icon);

    return el(
      "li",
      { class: "cart-line", "data-cart-line": line.sku },
      media,
      el("div", { class: "cart-line__info" },
        el("h3", null, productName(p)),
        el("p", { class: "cart-line__meta" }, money(p.priceCents) + " each" + (p.size ? " · " + p.size : ""))),
      el("div", { class: "qty" }, step(-1, "Decrease quantity of", "−"), qty, step(1, "Increase quantity of", "+")),
      el("p", { class: "cart-line__total" }, el("span", { class: "visually-hidden", text: "Line total " }), money(p.priceCents * line.qty)),
      el("button", {
        type: "button", class: "link-btn", "data-focus-id": "rm-" + line.sku, "aria-label": "Remove " + p.title + " from cart",
        on: { click: () => removeLine(root, line.sku, p.title) },
      }, "Remove")
    );
  }

  async function setQty(root, sku, qty) {
    const catalog = await loadCatalog().catch(() => null);
    const max = catalog ? catalog.maxQty : DEFAULT_MAX_QTY;
    const lines = readCart(max).lines;
    const line = lines.find((l) => l.sku === sku);
    if (!line) return renderCart(root);
    line.qty = clamp(qty, 1, max);
    writeCart(lines);
    await renderCart(root);
  }

  async function removeLine(root, sku, title) {
    const lines = readCart().lines.filter((l) => l.sku !== sku);
    writeCart(lines);
    announce("Removed " + title + " from your cart.");
    // Focus moves to the heading of the re-rendered view, not to a button that no longer exists.
    if (document.activeElement instanceof HTMLElement) document.activeElement.dataset.focusId = "heading";
    await renderCart(root);
  }

  async function clearCart(root) {
    writeCart([]);
    announce("Your cart is empty.");
    if (document.activeElement instanceof HTMLElement) document.activeElement.dataset.focusId = "heading";
    await renderCart(root);
  }

  // ---------------------------------------------------------------- what the customer reviewed
  /** Everything the displayed summary depends on: each line's unit price and quantity, the shipping inputs and the results. */
  function reviewSnapshot(lines, catalog) {
    const t = totals(lines, catalog);
    return {
      lines: lines.map((l) => ({ sku: l.sku, qty: l.qty, unit: catalog.products.get(l.sku).priceCents, title: catalog.products.get(l.sku).title })),
      flat: catalog.shipping.flatRateCents,
      freeOver: catalog.shipping.freeOverCents,
      subtotal: t.subtotal,
      shipping: t.shipping,
      total: t.total,
    };
  }

  /** Human-readable differences between what was reviewed and what the fresh catalog says. Empty means identical. */
  function reviewDifferences(before, after) {
    const out = [];
    const prev = new Map(before.lines.map((l) => [l.sku, l]));
    for (const l of after.lines) {
      const old = prev.get(l.sku);
      if (!old) out.push(l.title + " was not in the order you reviewed.");
      else if (old.qty !== l.qty) out.push("The quantity of " + l.title + " changed from " + old.qty + " to " + l.qty + ".");
      else if (old.unit !== l.unit) out.push("The price of " + l.title + " changed from " + money(old.unit) + " to " + money(l.unit) + ".");
    }
    if (before.lines.length !== after.lines.length) out.push("The items in your order changed.");
    if (before.flat !== after.flat) out.push("The shipping rate changed from " + money(before.flat) + " to " + money(after.flat) + ".");
    if (before.freeOver !== after.freeOver) out.push("The free-shipping threshold changed from " + money(before.freeOver) + " to " + money(after.freeOver) + ".");
    if (before.shipping !== after.shipping) out.push("Your shipping estimate changed from " + (before.shipping === 0 ? "Free" : money(before.shipping)) + " to " + (after.shipping === 0 ? "Free" : money(after.shipping)) + ".");
    if (before.total !== after.total) out.push("Your estimated total changed from " + money(before.total) + " to " + money(after.total) + ".");
    return out;
  }

  // ---------------------------------------------------------------- checkout page (simulated)
  async function renderCheckout(root, extraNotices = []) {
    let catalog;
    try {
      catalog = await loadCatalog();
    } catch {
      mount(root, () => errorView("We couldn't load the shop's catalog, so the demo order can't be shown. Nothing was changed.", () => renderCheckout(root)));
      return;
    }
    const result = reconcile(readCart(catalog.maxQty, catalog.maxLines), catalog);
    if (result.changed) writeCart(result.lines);
    updateHeader();
    const lines = result.lines;

    mount(root, () => {
      const wrap = el("div", { class: "checkout" });
      const alerts = el("div", { class: "notices", role: "status" });
      if (!storageOk) alerts.append(storageWarning());
      for (const n of [...extraNotices, ...result.notices]) alerts.append(notice(n, "warn"));
      wrap.append(alerts);

      if (lines.length === 0) {
        wrap.append(emptyView("There is nothing to check out", "Add something to your cart first."));
        return wrap;
      }

      const t = totals(lines, catalog);
      const reviewed = reviewSnapshot(lines, catalog);
      const status = el("p", { class: "form-status", role: "alert", "data-checkout-status": "", hidden: true });
      const ack = el("input", { type: "checkbox", id: "ack", name: "ack", "data-focus-id": "ack" });
      const submit = el("button", { type: "submit", class: "btn", "data-place-order": "" }, "Place demo order");

      const form = el(
        "form",
        { class: "checkout__form", novalidate: true },
        el("h2", { text: "Pretend payment", tabindex: "-1", "data-focus-id": "heading" }),
        el("p", null, "This demo asks for no card number, name, email or address. Pressing the button runs a short simulation in your browser and nothing else."),
        el("label", { class: "check", for: "ack" }, ack,
          el("span", null, "I understand this is a demo: nothing will be charged, shipped or saved on a server.")),
        status,
        el("div", { class: "state__actions" }, submit, el("a", { class: "btn btn--ghost", href: cfg.cart }, "Back to cart"))
      );
      form.addEventListener("submit", (e) => {
        e.preventDefault();
        placeOrder(root, form, ack, submit, status, reviewed);
      });

      const items = el("ul", { class: "order-lines", role: "list" });
      for (const l of lines) {
        const p = catalog.products.get(l.sku);
        items.append(el("li", null,
          el("span", { class: "order-lines__name" }, productName(p), " ", el("span", { class: "order-lines__qty", text: "× " + l.qty })),
          el("span", { text: money(p.priceCents * l.qty) })));
      }
      const aside = el("aside", { class: "cart-summary", "aria-labelledby": "order-heading" },
        el("h2", { id: "order-heading", text: "Your demo order" }), items, summaryList(t, catalog),
        el("p", { class: "hint" }, "Demo only: no taxes are calculated and nothing is charged."));
      wrap.append(el("div", { class: "cart__grid cart__grid--checkout" }, form, aside));
      return wrap;
    });
  }

  const wait = (ms) => new Promise((r) => setTimeout(r, ms));

  function showStatus(status, text) {
    status.hidden = false;
    status.textContent = text;
  }

  async function placeOrder(root, form, ack, submit, status, reviewed) {
    status.hidden = true;
    if (!ack.checked) {
      showStatus(status, "Please tick the box to confirm you understand this is a demo.");
      ack.focus();
      return;
    }
    submit.disabled = true;
    submit.setAttribute("aria-busy", "true");
    submit.textContent = "Processing demo order…";
    root.setAttribute("aria-busy", "true");
    try {
      await wait(FAKE_PROCESSING_MS); // pretend to talk to a payment provider
      if (new URLSearchParams(location.search).has("fail")) throw new Error("simulated failure");
      // A real shop would re-check stock on the server. Here the catalog is fetched again, bypassing any cache.
      const catalog = await loadCatalog(true);
      const result = reconcile(readCart(catalog.maxQty, catalog.maxLines), catalog);
      if (result.changed) {
        // Stock or prices moved while "processing": stop, tell the user, and let them review what is left.
        writeCart(result.lines);
        updateHeader();
        return renderCheckout(root, ["The demo order was not placed because your cart changed while stock was checked.", ...result.notices]);
      }
      // Prices or shipping moved since the summary was shown: refresh it and make the customer look again.
      // The cart is left alone, no order or reference exists, and the acknowledgement box starts unticked.
      const changes = reviewDifferences(reviewed, reviewSnapshot(result.lines, catalog));
      if (changes.length > 0) {
        return renderCheckout(root, ["Nothing was ordered: the details changed while we checked. The summary below is updated, so please review it and tick the box again.", ...changes]);
      }
      const order = { v: 1, ref: newRef(), placedAt: new Date().toISOString(), lines: result.lines.map((l) => ({ sku: l.sku, qty: l.qty })) };
      // Only after the simulated success does anything about an order exist.
      const stored = saveOrder(order);
      writeCart([]);
      updateHeader();
      if (stored) location.assign(cfg.confirmation);
      else renderConfirmation(root, order); // no sessionStorage: show the result in place instead of on a new page
    } catch {
      submit.disabled = false;
      submit.removeAttribute("aria-busy");
      submit.textContent = "Try demo order again";
      root.removeAttribute("aria-busy");
      showStatus(status, "The demo order did not go through. This is a simulated failure and nothing was charged. Your cart is unchanged, so you can try again.");
    }
  }

  function newRef() {
    // 32 symbols, no look-alikes (no I, O, 0 or 1). 256 is a multiple of 32, so the modulo is unbiased.
    const alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    const bytes = new Uint8Array(6);
    window.crypto.getRandomValues(bytes);
    let out = "";
    for (const b of bytes) out += alphabet[b % alphabet.length];
    return "DEMO-" + out;
  }

  function saveOrder(order) {
    memory.order = order;
    if (!sessionOk) return false;
    try {
      window.sessionStorage.setItem(ORDER_KEY, JSON.stringify(order));
      return true;
    } catch {
      sessionOk = false;
      return false;
    }
  }

  function loadOrder() {
    let order = memory.order;
    if (!order && sessionOk) {
      try {
        const text = window.sessionStorage.getItem(ORDER_KEY);
        if (text && text.length <= MAX_STORED_CHARS) order = JSON.parse(text);
      } catch {
        order = null;
      }
    }
    if (!order || typeof order !== "object" || order.v !== 1 || typeof order.ref !== "string" || !REF_RE.test(order.ref)) return null;
    const placed = typeof order.placedAt === "string" ? new Date(order.placedAt) : null;
    if (!placed || Number.isNaN(placed.getTime())) return null;
    const { lines } = sanitize(order.lines, 99, 50);
    return lines.length ? { ref: order.ref, placedAt: placed, lines } : null;
  }

  // ---------------------------------------------------------------- confirmation page
  async function renderConfirmation(root, given) {
    const order = given ? { ...given, placedAt: new Date(given.placedAt) } : loadOrder();
    if (!order) {
      // The confirmation page has no static heading, so the empty state is the page's level-one heading.
      mount(root, () => emptyView("No demo order to show", "A confirmation only appears after you place a demo order, in the same browser tab.", "h1"));
      return;
    }
    let catalog = null;
    try {
      catalog = await loadCatalog();
    } catch {
      catalog = null;
    }

    mount(root, () => {
      const wrap = el("div", { class: "confirmation" });
      wrap.append(
        el("h1", { text: "Demo order placed", tabindex: "-1", "data-focus-id": "heading" }),
        el("p", { class: "lead" }, "Thank you for trying the demo. This was a simulation: ",
          el("strong", null, "no order exists, nothing was charged and nothing will ship.")),
        el("p", { class: "order-ref" }, "Demo reference ", el("code", { "data-order-ref": "", text: order.ref }))
      );
      if (!catalog) {
        wrap.append(notice("The catalog couldn't be loaded, so prices aren't shown. The demo order itself is unaffected.", "warn"));
      } else {
        const known = order.lines.filter((l) => catalog.products.has(l.sku));
        const items = el("ul", { class: "order-lines", role: "list" });
        for (const l of known) {
          const p = catalog.products.get(l.sku);
          items.append(el("li", null,
            el("span", { class: "order-lines__name" }, productName(p), " ", el("span", { class: "order-lines__qty", text: "× " + l.qty })),
            el("span", { text: money(p.priceCents * l.qty) })));
        }
        wrap.append(el("section", { class: "cart-summary cart-summary--flat", "aria-label": "Demo order summary" }, items, summaryList(totals(known, catalog), catalog)));
      }
      wrap.append(el("div", { class: "state__actions" },
        el("a", { class: "btn", href: cfg.shop, on: { click: forgetOrder } }, "Back to the shop")));
      return wrap;
    });
  }

  function forgetOrder() {
    memory.order = null;
    try {
      window.sessionStorage.removeItem(ORDER_KEY);
    } catch {
      /* nothing to forget */
    }
  }

  // ---------------------------------------------------------------- boot
  function boot() {
    updateHeader();
    const cart = document.querySelector("[data-cart-root]");
    const checkout = document.querySelector("[data-checkout-root]");
    const confirmation = document.querySelector("[data-confirmation-root]");
    if (cart) renderCart(cart);
    if (checkout) renderCheckout(checkout);
    if (confirmation) renderConfirmation(confirmation);

    // Another tab changed the cart: keep this one honest.
    window.addEventListener("storage", (e) => {
      if (e.key !== CART_KEY) return;
      updateHeader();
      if (cart) renderCart(cart);
      if (checkout) renderCheckout(checkout);
    });
    // Back/forward cache can show a stale count.
    window.addEventListener("pageshow", (e) => {
      if (e.persisted) updateHeader();
    });
  }

  boot();
})();
