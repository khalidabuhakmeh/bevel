// Pure ES module for the JSON-LD @graph visualizer and validator.
// Zero DOM dependencies so it runs identically in browsers and Node tests.

const MAX_DEPTH = 64;
const MAX_BLOCKS = 64;
const MAX_BLOCK_BYTES = 1024 * 1024;
const MAX_SHARE_HASH_CHARS = 16000;
const EVENT_AVAILABILITY = new Set(["InStock", "SoldOut", "PreOrder"]);
const OFFER_AVAILABILITY_NAMES = [
  "BackOrder", "Discontinued", "InStock", "InStoreOnly", "LimitedAvailability",
  "OnlineOnly", "OutOfStock", "PreOrder", "PreSale", "SoldOut",
];
const IDENTIFIER_PROPS = ["sku", "mpn", "gtin", "gtin8", "gtin12", "gtin13", "gtin14"];

const SCRIPT_TAG_RE = /<script\b([^>]*)>([\s\S]*?)<\/script\s*>/gi;
const TYPE_ATTR_RE = /\btype\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'=<>`]+))/i;
const LD_JSON_MIME = /^application\/ld\+json(?:\s*;|$)/i;

// ---------------------------------------------------------------------------
// Input extraction (raw JSON-LD or full HTML with <script type="application/ld+json">)
// ---------------------------------------------------------------------------

/** Compute 1-based line and column for a character offset inside text. */
function offsetToLineCol(text, offset) {
  let line = 1;
  let col = 1;
  const lim = Math.min(offset, text.length);
  for (let i = 0; i < lim; i++) {
    if (text.charCodeAt(i) === 10) {
      line++;
      col = 1;
    } else {
      col++;
    }
  }
  return { line, col };
}

/** Measure maximum JSON nesting depth. */
function measureDepth(value, current = 0) {
  if (current > MAX_DEPTH + 1) return current;
  if (value === null || typeof value !== "object") return current;
  let max = current;
  if (Array.isArray(value)) {
    for (let i = 0; i < value.length; i++) {
      const d = measureDepth(value[i], current + 1);
      if (d > max) max = d;
    }
  } else {
    const keys = Object.keys(value);
    for (let i = 0; i < keys.length; i++) {
      const d = measureDepth(value[keys[i]], current + 1);
      if (d > max) max = d;
    }
  }
  return max;
}

/** Parse one JSON-LD block string and record raw '<' / '</script' hazards. */
function parseBlock(raw, index, startOffset, fullText) {
  const trimmed = raw.trim();
  const hasRawLt = trimmed.includes("<");
  const hasScriptClose = /<\/script/i.test(trimmed);
  const byteLength = new TextEncoder().encode(raw).length;
  const loc = offsetToLineCol(fullText, startOffset);

  if (byteLength > MAX_BLOCK_BYTES) {
    return {
      index,
      raw: trimmed,
      line: loc.line,
      col: loc.col,
      parsed: null,
      error: `Block ${index + 1} exceeds the 1 MB limit.`,
      hasRawLt,
      hasScriptClose,
      depth: 0,
      tooLarge: true,
    };
  }

  if (!trimmed) {
    return {
      index,
      raw: "",
      line: loc.line,
      col: loc.col,
      parsed: null,
      error: `Block ${index + 1} is empty.`,
      hasRawLt: false,
      hasScriptClose: false,
      depth: 0,
      tooLarge: false,
    };
  }

  try {
    const parsed = JSON.parse(trimmed);
    const depth = measureDepth(parsed, 1);
    return {
      index,
      raw: trimmed,
      line: loc.line,
      col: loc.col,
      parsed,
      error: null,
      hasRawLt,
      hasScriptClose,
      depth,
      tooLarge: false,
    };
  } catch (err) {
    const msg = err instanceof Error ? err.message : String(err);
    return {
      index,
      raw: trimmed,
      line: loc.line,
      col: loc.col,
      parsed: null,
      error: msg,
      hasRawLt,
      hasScriptClose,
      depth: 0,
      tooLarge: false,
    };
  }
}

/**
 * Extract one or more JSON-LD blocks from either raw JSON-LD text or a full HTML document.
 * Note: intentionally scans with a regex that matches standard closing tags so a raw
 * "</script>" inside a JSON string in user input is caught carefully using brace-depth fallback.
 */
export function extractInput(rawText) {
  const input = typeof rawText === "string" ? rawText : "";
  const trimmed = input.trim();

  if (!trimmed) {
    return { mode: "empty", blocks: [], blockCount: 0, unclosedScript: false };
  }

  const looksLikeHtml =
    trimmed.startsWith("<") || /<script\b/i.test(input);

  if (!looksLikeHtml) {
    const block = parseBlock(input, 0, 0, input);
    return { mode: "json", blocks: [block], blockCount: 1, unclosedScript: false };
  }

  // Scan <script ... type="application/ld+json"> tags manually so a literal "</script>"
  // inside a JSON string literal doesn't truncate the block prematurely.
  const blocks = [];
  let unclosedScript = false;
  let searchFrom = 0;

  while (searchFrom < input.length && blocks.length < MAX_BLOCKS) {
    const openRe = /<script\b([^>]*)>/gi;
    openRe.lastIndex = searchFrom;
    const match = openRe.exec(input);
    if (!match) break;

    const attrs = match[1] || "";
    const typeMatch = TYPE_ATTR_RE.exec(attrs);
    const mime = typeMatch ? (typeMatch[1] ?? typeMatch[2] ?? typeMatch[3] ?? "").trim() : "";
    const bodyStart = match.index + match[0].length;

    if (!LD_JSON_MIME.test(mime)) {
      searchFrom = bodyStart;
      continue;
    }

    // Find the matching </script>, ignoring occurrences inside double-quoted JSON strings.
    let bodyEnd = -1;
    let nextSearch = bodyStart;
    let inString = false;
    let escaped = false;
    for (let i = bodyStart; i < input.length; i++) {
      const ch = input[i];
      if (inString) {
        if (escaped) {
          escaped = false;
        } else if (ch === "\\") {
          escaped = true;
        } else if (ch === "\"") {
          inString = false;
        }
        continue;
      }
      if (ch === "\"") {
        inString = true;
        continue;
      }
      if (ch === "<" && input.slice(i, i + 8).toLowerCase() === "</script") {
        const closeEnd = input.indexOf(">", i + 8);
        if (closeEnd !== -1) {
          bodyEnd = i;
          nextSearch = closeEnd + 1;
          break;
        }
      }
    }

    if (bodyEnd === -1) {
      // Fallback: check naive closing tag if JSON itself was broken/unterminated string.
      const fallbackRe = /<\/script\s*>/gi;
      fallbackRe.lastIndex = bodyStart;
      const closeMatch = fallbackRe.exec(input);
      if (!closeMatch) {
        unclosedScript = true;
        blocks.push(parseBlock(input.slice(bodyStart), blocks.length, bodyStart, input));
        break;
      }
      bodyEnd = closeMatch.index;
      nextSearch = closeMatch.index + closeMatch[0].length;
    }

    const body = input.slice(bodyStart, bodyEnd);
    blocks.push(parseBlock(body, blocks.length, bodyStart, input));
    searchFrom = nextSearch;
  }

  // Fallback for pasted HTML containing zero JSON-LD script tags
  if (blocks.length === 0) {
    // Also detect any unclosed ld+json opening tag
    if (SCRIPT_TAG_RE.test(input)) {
      SCRIPT_TAG_RE.lastIndex = 0;
    }
    return { mode: "html", blocks: [], blockCount: 0, unclosedScript };
  }

  return { mode: "html", blocks, blockCount: blocks.length, unclosedScript };
}

// ---------------------------------------------------------------------------
// Helpers for inspecting JSON-LD nodes
// ---------------------------------------------------------------------------

export function isPlainObject(v) {
  return v !== null && typeof v === "object" && !Array.isArray(v);
}

export function getTypes(node) {
  if (!isPlainObject(node) || node["@type"] === undefined) return [];
  const t = node["@type"];
  if (typeof t === "string" && t.trim()) return [t.trim()];
  if (Array.isArray(t)) {
    return t.filter((x) => typeof x === "string" && x.trim()).map((x) => x.trim());
  }
  return [];
}

export function getId(node) {
  return isPlainObject(node) && typeof node["@id"] === "string" && node["@id"].trim()
    ? node["@id"].trim()
    : null;
}

export function isNodeRef(node) {
  if (!isPlainObject(node)) return false;
  const keys = Object.keys(node);
  return keys.length === 1 && keys[0] === "@id" && typeof node["@id"] === "string";
}

function asArray(value) {
  if (value === undefined || value === null) return [];
  return Array.isArray(value) ? value : [value];
}

function hasValue(node, prop) {
  if (!isPlainObject(node)) return false;
  const vals = asArray(node[prop]);
  for (const v of vals) {
    if (v === null || v === undefined) continue;
    if (typeof v === "string" && v.trim() === "") continue;
    if (isPlainObject(v) && Object.keys(v).length === 0) continue;
    return true;
  }
  return false;
}

function canonicalize(value) {
  if (Array.isArray(value)) return value.map(canonicalize);
  if (isPlainObject(value)) {
    const out = {};
    for (const k of Object.keys(value).sort()) {
      out[k] = canonicalize(value[k]);
    }
    return out;
  }
  return value;
}

function canonicalJson(obj) {
  return JSON.stringify(canonicalize(obj));
}

export function shortId(id) {
  if (!id) return "";
  const hash = id.indexOf("#");
  if (hash !== -1 && hash < id.length - 1) return id.slice(hash);
  try {
    const u = new URL(id);
    const tail = u.pathname.replace(/\/+$/, "").split("/").pop();
    return tail ? `/${tail}` : u.hostname;
  } catch {
    return id.length > 28 ? id.slice(0, 25) + "…" : id;
  }
}

export function nodeLabel(node) {
  if (!isPlainObject(node)) return "Node";
  if (node.price !== undefined && node.priceCurrency) {
    return `${node.priceCurrency} ${node.price}`;
  }
  const candidates = ["name", "headline", "alternateName", "streetAddress", "priceCurrency"];
  for (const key of candidates) {
    const v = node[key];
    if (typeof v === "string" && v.trim()) {
      const s = v.trim();
      return s.length > 36 ? s.slice(0, 33) + "…" : s;
    }
  }
  if (node.ratingValue !== undefined) {
    return `${node.ratingValue} / ${node.bestRating ?? 5}`;
  }
  const id = getId(node);
  if (id) return shortId(id);
  const types = getTypes(node);
  return types[0] ?? "Entity";
}

function sanitizeDisplay(text) {
  if (typeof text !== "string") return "";
  return text.replace(/[\u0000-\u001F\u007F]/g, " ").trim().slice(0, 120);
}

// ---------------------------------------------------------------------------
// Graph extraction, @id conflict detection, dangling refs & orphan detection
// ---------------------------------------------------------------------------

/**
 * Analyze parsed JSON-LD blocks into nodes, directed edges, conflicts, dangling @id refs,
 * and top-level orphan nodes.
 */
export function analyzeGraph(blocks) {
  const validBlocks = blocks.filter((b) => b.parsed !== null && b.error === null);
  const nodes = [];
  const edges = [];
  const conflicts = [];
  const idToNodeKey = new Map();
  const idToCanonical = new Map();
  const idToRawNode = new Map();
  const topLevelKeys = new Set();
  const edgeKeys = new Set();
  const ruleNodes = [];
  let autoSeq = 0;

  // Step 1: Collect top-level entries from each block (expanding @graph and arrays)
  function collectRoots(entry, blockIndex, contextUrl, depth, isVariant = false) {
    if (depth > 10 || entry === null || entry === undefined) return;
    if (Array.isArray(entry)) {
      for (const item of entry) collectRoots(item, blockIndex, contextUrl, depth + 1, isVariant);
      return;
    }
    if (!isPlainObject(entry)) return;
    const ctx = entry["@context"] ?? contextUrl ?? "https://schema.org";
    if (entry["@graph"] !== undefined) {
      collectRoots(entry["@graph"], blockIndex, ctx, depth + 1, isVariant);
      if (entry["@type"] === undefined) return;
    }
    registerNode(entry, {
      blockIndex,
      parentKey: null,
      edgeLabel: null,
      isTopLevel: true,
      isVariant,
      depth,
    });
  }

  function addEdge(from, to, label, kind) {
    if (!from || !to) return;
    const key = `${from}|${to}|${label}|${kind}`;
    if (edgeKeys.has(key)) return;
    edgeKeys.add(key);
    edges.push({ from, to, label, kind });
  }

  function registerNode(raw, meta) {
    if (!isPlainObject(raw)) return null;
    if (isNodeRef(raw)) return null;

    const id = getId(raw);
    const types = getTypes(raw);
    const primaryType = types[0] ?? "Thing";

    if (id) {
      const stripped = { ...raw };
      delete stripped["@context"];
      const canon = canonicalJson(stripped);

      if (idToNodeKey.has(id)) {
        const existingKey = idToNodeKey.get(id);
        const existingCanon = idToCanonical.get(id);
        if (existingCanon !== canon) {
          conflicts.push({
            id,
            existingKey,
            blockIndex: meta.blockIndex,
            existingProps: diffProps(idToRawNode.get(id), raw),
          });
          const existing = nodes.find((n) => n.key === existingKey);
          if (existing) existing.hasConflict = true;
        }
        if (meta.parentKey && meta.edgeLabel) {
          addEdge(meta.parentKey, existingKey, meta.edgeLabel, "ref");
        }
        return existingKey;
      }

      const key = `id:${id}`;
      const record = {
        key,
        id,
        types,
        primaryType,
        label: nodeLabel(raw),
        raw,
        blockIndex: meta.blockIndex,
        isTopLevel: meta.isTopLevel,
        isVariant: meta.isVariant,
        missing: false,
        hasConflict: false,
        isOrphan: false,
        errorCount: 0,
        warningCount: 0,
      };
      idToNodeKey.set(id, key);
      idToCanonical.set(id, canon);
      idToRawNode.set(id, raw);
      nodes.push(record);
      ruleNodes.push({ node: raw, key, isVariant: meta.isVariant });
      if (meta.isTopLevel) topLevelKeys.add(key);
      if (meta.parentKey && meta.edgeLabel) {
        addEdge(meta.parentKey, key, meta.edgeLabel, meta.isTopLevel ? "ref" : "inline");
      }
      return key;
    }

    // Anonymous node (no @id)
    const key = `anon:${++autoSeq}`;
    const record = {
      key,
      id: null,
      types,
      primaryType,
      label: nodeLabel(raw),
      raw,
      blockIndex: meta.blockIndex,
      isTopLevel: meta.isTopLevel,
      isVariant: meta.isVariant,
      missing: false,
      hasConflict: false,
      isOrphan: false,
      errorCount: 0,
      warningCount: 0,
    };
    nodes.push(record);
    ruleNodes.push({ node: raw, key, isVariant: meta.isVariant });
    if (meta.isTopLevel) topLevelKeys.add(key);
    if (meta.parentKey && meta.edgeLabel) {
      addEdge(meta.parentKey, key, meta.edgeLabel, "inline");
    }
    return key;
  }

  for (const b of validBlocks) {
    collectRoots(b.parsed, b.index, null, 0, false);
  }

  // Step 2: Walk properties of every collected node to discover inline children and @id edges.
  // Queue grows as inline typed objects are discovered.
  const walked = new Set();
  for (let i = 0; i < nodes.length; i++) {
    const record = nodes[i];
    if (record.missing || walked.has(record.key)) continue;
    walked.add(record.key);

    const raw = record.raw;
    const isProductGroup = record.types.includes("ProductGroup");
    const isBreadcrumb = record.types.includes("BreadcrumbList");

    for (const prop of Object.keys(raw)) {
      if (prop.startsWith("@")) continue;
      // Keep BreadcrumbList visually crisp: don't explode every ListItem into a graph box.
      if (isBreadcrumb && prop === "itemListElement") continue;

      const values = asArray(raw[prop]);
      for (const val of values) {
        if (!isPlainObject(val)) continue;

        if (isNodeRef(val)) {
          const targetId = getId(val);
          if (!targetId) continue;
          if (idToNodeKey.has(targetId)) {
            addEdge(record.key, idToNodeKey.get(targetId), prop, "ref");
          } else {
            // Create a synthetic ghost node for the dangling @id reference
            const ghostKey = `missing:${targetId}`;
            if (!idToNodeKey.has(targetId)) {
              idToNodeKey.set(targetId, ghostKey);
              nodes.push({
                key: ghostKey,
                id: targetId,
                types: ["Unresolved"],
                primaryType: "Unresolved",
                label: shortId(targetId),
                raw: { "@id": targetId },
                blockIndex: record.blockIndex,
                isTopLevel: false,
                isVariant: false,
                missing: true,
                hasConflict: false,
                isOrphan: false,
                errorCount: 0,
                warningCount: 0,
              });
            }
            addEdge(record.key, ghostKey, prop, "dangling");
          }
          continue;
        }

        // Inline typed child object
        if (val["@type"] !== undefined || getId(val)) {
          const isVariantChild = isProductGroup && prop === "hasVariant";
          const childKey = registerNode(val, {
            blockIndex: record.blockIndex,
            parentKey: record.key,
            edgeLabel: prop,
            isTopLevel: false,
            isVariant: isVariantChild,
            depth: 1,
          });
          if (childKey && getId(val)) {
            // If it matched an existing node with the same @id, edge was already recorded.
          }
        }
      }
    }
  }

  // Step 3: Orphan detection (only meaningful when there are >= 2 real top-level nodes)
  const degree = new Map();
  for (const n of nodes) degree.set(n.key, { in: 0, out: 0 });
  for (const e of edges) {
    const f = degree.get(e.from);
    const t = degree.get(e.to);
    if (f) f.out++;
    if (t) t.in++;
  }

  const realTopLevel = nodes.filter((n) => n.isTopLevel && !n.missing);
  if (realTopLevel.length >= 2) {
    for (const n of realTopLevel) {
      const deg = degree.get(n.key);
      if (deg.in === 0 && deg.out === 0 && !n.types.includes("BreadcrumbList")) {
        n.isOrphan = true;
      }
    }
  }

  // Map @id -> raw object for validator resolution
  const byId = new Map();
  for (const n of nodes) {
    if (!n.missing && n.id) byId.set(n.id, n.raw);
  }

  const missingNodes = nodes.filter((n) => n.missing);
  const needsMerge =
    validBlocks.length > 1 ||
    (validBlocks.length === 1 &&
      isPlainObject(validBlocks[0].parsed) &&
      validBlocks[0].parsed["@graph"] === undefined &&
      validBlocks[0].parsed["@type"] !== undefined);

  return {
    nodes,
    edges,
    conflicts,
    missingNodes,
    ruleNodes,
    byId,
    needsMerge,
    hasProduct: nodes.some((n) => !n.missing && n.types.includes("Product")),
    blockCount: validBlocks.length,
  };
}

function diffProps(a, b) {
  if (!isPlainObject(a) || !isPlainObject(b)) return [];
  const keys = new Set([...Object.keys(a), ...Object.keys(b)]);
  const changed = [];
  for (const k of keys) {
    if (k === "@context") continue;
    if (canonicalJson(a[k]) !== canonicalJson(b[k])) changed.push(k);
  }
  return changed.sort();
}

// ---------------------------------------------------------------------------
// Merge multiple blocks into one clean @graph
// ---------------------------------------------------------------------------

/** Merge all valid JSON-LD blocks into one normalized @graph object. */
export function mergeBlocksToGraph(blocks) {
  const validBlocks = blocks.filter((b) => b.parsed !== null && b.error === null);
  const graph = [];
  const seenById = new Map();

  function addEntry(entry) {
    if (!isPlainObject(entry)) return;
    if (Array.isArray(entry["@graph"])) {
      for (const item of entry["@graph"]) addEntry(item);
      if (entry["@type"] === undefined) return;
    }
    const clean = { ...entry };
    delete clean["@context"];

    const id = getId(clean);
    if (id && seenById.has(id)) {
      // Merge unique properties onto the first entry, keeping newer non-empty values
      const existing = seenById.get(id);
      for (const k of Object.keys(clean)) {
        if (existing[k] === undefined || existing[k] === null || existing[k] === "") {
          existing[k] = clean[k];
        } else if (k === "@type" && canonicalJson(existing[k]) !== canonicalJson(clean[k])) {
          const merged = new Set([...asArray(existing[k]), ...asArray(clean[k])]);
          existing[k] = [...merged];
        }
      }
      return;
    }
    if (id) seenById.set(id, clean);
    graph.push(clean);
  }

  for (const b of validBlocks) {
    if (Array.isArray(b.parsed)) {
      for (const item of b.parsed) addEntry(item);
    } else {
      addEntry(b.parsed);
    }
  }

  return {
    "@context": "https://schema.org",
    "@graph": graph,
  };
}

// ---------------------------------------------------------------------------
// Validation (mirrors GoogleGuidance.cs and JsonLdDocumentRules.cs)
// ---------------------------------------------------------------------------

function resolveValue(val, byId) {
  if (isNodeRef(val)) {
    const id = getId(val);
    if (id && byId.has(id)) return byId.get(id);
  }
  return val;
}

function hasPrice(offer, byId) {
  if (hasValue(offer, "price")) return true;
  return asArray(offer.priceSpecification)
    .map((ps) => resolveValue(ps, byId))
    .some((ps) => isPlainObject(ps) && hasValue(ps, "price"));
}

function priceOf(offer, byId) {
  const candidates = [
    ...asArray(offer.price),
    ...asArray(offer.priceSpecification)
      .map((ps) => resolveValue(ps, byId))
      .filter(isPlainObject)
      .flatMap((ps) => asArray(ps.price)),
  ];
  for (const v of candidates) {
    if (typeof v === "number" && Number.isFinite(v)) return v;
    if (typeof v === "string" && v.trim() !== "") {
      const n = Number(v);
      if (Number.isFinite(n)) return n;
    }
  }
  return null;
}

function isSpecialRequired(ruleKey, prop) {
  return (
    (ruleKey === "BreadcrumbList" && prop === "itemListElement") ||
    (ruleKey === "Event" && prop === "location") ||
    (ruleKey === "ProfilePage" && prop === "mainEntity")
  );
}

/**
 * Validate extracted blocks and analyzed graph against the build-time GoogleGuidance bundle.
 * Returns { issues, errorCount, warningCount, infoCount }.
 */
export function validateDocument(extracted, graph, bundle, options = {}) {
  const issues = [];
  const rules = bundle?.rules ?? [];
  const nodeRules = rules.filter((r) => r.scope === "node");
  const ruleByScope = new Map();
  for (const r of rules) {
    if (r.scope !== "node") ruleByScope.set(r.scope, r);
  }

  const push = (issue) => issues.push(issue);

  if (extracted.mode === "html" && extracted.blockCount === 0) {
    push({
      code: "BEVEL123",
      severity: "error",
      nodeKey: null,
      nodeLabel: "HTML input",
      property: null,
      message: "No <script type=\"application/ld+json\"> blocks were found in this HTML.",
      docUrl: "https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data",
    });
  }

  if (extracted.unclosedScript) {
    push({
      code: "BEVEL123",
      severity: "error",
      nodeKey: null,
      nodeLabel: "Script tag",
      property: null,
      message: "Found an unterminated <script type=\"application/ld+json\"> tag.",
      docUrl: "https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data",
    });
  }

  for (const b of extracted.blocks) {
    if (b.error) {
      push({
        code: "BEVEL123",
        severity: "error",
        nodeKey: null,
        nodeLabel: `Block ${b.index + 1}`,
        property: null,
        message: `Invalid JSON in block ${b.index + 1} (line ${b.line}): ${b.error}`,
        docUrl: "https://getbevel.dev/reference/diagnostics/bevel123/",
      });
    }
    if (b.hasScriptClose) {
      push({
        code: "BEVEL123",
        severity: "error",
        nodeKey: null,
        nodeLabel: `Block ${b.index + 1}`,
        property: null,
        message: `Block ${b.index + 1} contains a raw </script> sequence. Escape '<' as \\u003C so it cannot break the HTML page.`,
        docUrl: "https://getbevel.dev/reference/diagnostics/bevel123/",
      });
    } else if (b.hasRawLt) {
      push({
        code: "BEVEL123",
        severity: "error",
        nodeKey: null,
        nodeLabel: `Block ${b.index + 1}`,
        property: null,
        message: `Block ${b.index + 1} contains a raw '<' character. Bevel.StructuredData escapes '<' as \\u003C for script safety.`,
        docUrl: "https://getbevel.dev/reference/diagnostics/bevel123/",
      });
    }
    if (b.depth > MAX_DEPTH) {
      push({
        code: "BEVEL123",
        severity: "error",
        nodeKey: null,
        nodeLabel: `Block ${b.index + 1}`,
        property: null,
        message: `Block ${b.index + 1} nests ${b.depth} levels deep (limit is ${MAX_DEPTH}).`,
        docUrl: "https://getbevel.dev/reference/diagnostics/bevel123/",
      });
    }
  }

  if (extracted.blocks.filter((b) => b.parsed !== null).length > 1) {
    push({
      code: "GRAPH",
      severity: "warning",
      nodeKey: null,
      nodeLabel: `${extracted.blocks.length} blocks`,
      property: "@graph",
      message: `Found ${extracted.blocks.length} separate JSON-LD script blocks. Merge them into one @graph to connect entities cleanly.`,
      docUrl: "https://getbevel.dev/extensions/bevel-structureddata/usage/",
    });
  }

  for (const c of graph.conflicts) {
    const props = c.existingProps.length ? ` (differs in: ${c.existingProps.join(", ")})` : "";
    push({
      code: "BEVEL122",
      severity: "error",
      nodeKey: c.existingKey,
      nodeLabel: shortId(c.id),
      property: "@id",
      message: `Duplicate @id '${sanitizeDisplay(c.id)}' is defined more than once with conflicting content${props}.`,
      docUrl: "https://getbevel.dev/reference/diagnostics/bevel122/",
    });
  }

  for (const m of graph.missingNodes) {
    push({
      code: "REF",
      severity: "warning",
      nodeKey: m.key,
      nodeLabel: shortId(m.id),
      property: "@id",
      message: `Dangling @id reference '${sanitizeDisplay(m.id)}': no node in this document defines it.`,
      docUrl: "https://getbevel.dev/extensions/bevel-structureddata/usage/",
    });
  }

  const byId = graph.byId;
  let eventCount = 0;

  function checkReview(review, nodeKey, label, rule, standalone, parentHasName) {
    const prefix = standalone ? "" : "nested review: ";
    if (!standalone && !hasValue(review, "author")) {
      push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "review.author", message: `${prefix}missing required property 'author'.`, docUrl: rule.docUrl });
    }
    if (!standalone && !hasValue(review, "datePublished")) {
      push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "review.datePublished", message: `${prefix}missing recommended property 'datePublished'.`, docUrl: rule.docUrl });
    }
    const rating = asArray(review.reviewRating).map((v) => resolveValue(v, byId)).find(isPlainObject);
    if (!rating || !hasValue(rating, "ratingValue")) {
      push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "reviewRating.ratingValue", message: `${prefix}missing required property 'reviewRating.ratingValue'.`, docUrl: rule.docUrl });
    } else {
      if (!hasValue(rating, "bestRating")) {
        push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "reviewRating.bestRating", message: `${prefix}missing recommended property 'reviewRating.bestRating'.`, docUrl: rule.docUrl });
      }
      if (!hasValue(rating, "worstRating")) {
        push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "reviewRating.worstRating", message: `${prefix}missing recommended property 'reviewRating.worstRating'.`, docUrl: rule.docUrl });
      }
    }

    const author = asArray(review.author).map((v) => resolveValue(v, byId)).find((v) => v !== undefined);
    const authorName = typeof author === "string" ? author : isPlainObject(author) && typeof author.name === "string" ? author.name : null;
    if (authorName && authorName.length >= 100) {
      push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "review.author.name", message: `${prefix}author name should be under 100 characters.`, docUrl: rule.docUrl });
    }
    if (standalone) {
      const item = asArray(review.itemReviewed).map((v) => resolveValue(v, byId)).find(isPlainObject);
      if (!item || !hasValue(item, "name")) {
        push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "itemReviewed.name", message: "missing required property 'itemReviewed' with a 'name'.", docUrl: rule.docUrl });
      }
    } else if (!parentHasName) {
      push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "name", message: `${prefix}the reviewed item (parent) must have a 'name'.`, docUrl: rule.docUrl });
    }
  }

  function checkAggregateRating(ar, nodeKey, label, rule, standalone) {
    const prefix = standalone ? "" : "nested aggregateRating: ";
    if (!standalone) {
      if (!hasValue(ar, "ratingValue")) {
        push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "aggregateRating.ratingValue", message: `${prefix}missing required property 'ratingValue'.`, docUrl: rule.docUrl });
      }
      for (const p of rule.recommended) {
        if (!hasValue(ar, p)) {
          push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: `aggregateRating.${p}`, message: `${prefix}missing recommended property '${p}'.`, docUrl: rule.docUrl });
        }
      }
    }
    if (!hasValue(ar, "ratingCount") && !hasValue(ar, "reviewCount")) {
      push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "ratingCount", message: `${prefix}needs one of 'ratingCount' or 'reviewCount'.`, docUrl: rule.docUrl });
    }
    if (standalone) {
      const item = asArray(ar.itemReviewed).map((v) => resolveValue(v, byId)).find(isPlainObject);
      if (!item || !hasValue(item, "name")) {
        push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "itemReviewed.name", message: "missing required property 'itemReviewed' with a 'name'.", docUrl: rule.docUrl });
      }
    }
  }

  function checkProduct(node, nodeKey, label, rule, isVariant) {
    const productOffer = ruleByScope.get("productOffer") ?? { required: ["price"], recommended: ["priceCurrency", "availability", "priceValidUntil"], docUrl: rule.docUrl };
    const aggOfferRule = nodeRules.find((r) => r.key === "AggregateOffer");
    const reviewRule = nodeRules.find((r) => r.key === "Review") ?? rule;
    const aggRatingRule = nodeRules.find((r) => r.key === "AggregateRating") ?? rule;

    if (!isVariant && !hasValue(node, "review") && !hasValue(node, "aggregateRating") && !hasValue(node, "offers")) {
      push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "offers", message: "needs at least one of 'review', 'aggregateRating', or 'offers'.", docUrl: rule.docUrl });
    }

    const offers = asArray(node.offers);
    offers.forEach((rawOffer, i) => {
      const o = resolveValue(rawOffer, byId);
      if (!isPlainObject(o)) return;
      const at = `offers[${i}]`;
      if (getTypes(o).includes("AggregateOffer") && aggOfferRule) {
        for (const p of aggOfferRule.required) {
          if (!hasValue(o, p)) push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: `offers.${p}`, message: `${at} is missing required property '${p}'.`, docUrl: aggOfferRule.docUrl });
        }
        for (const p of aggOfferRule.recommended) {
          if (!hasValue(o, p)) push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: `offers.${p}`, message: `${at} is missing recommended property '${p}'.`, docUrl: aggOfferRule.docUrl });
        }
        return;
      }
      if (!hasPrice(o, byId)) {
        push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "offers.price", message: `${at} is missing required property 'price'.`, docUrl: productOffer.docUrl });
      }
      for (const p of productOffer.recommended) {
        if (!hasValue(o, p)) {
          push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: `offers.${p}`, message: `${at} is missing recommended property '${p}'.`, docUrl: productOffer.docUrl });
        }
      }
    });

    for (const rawRev of asArray(node.review)) {
      const rev = resolveValue(rawRev, byId);
      if (isPlainObject(rev)) checkReview(rev, nodeKey, label, reviewRule, false, hasValue(node, "name"));
    }
    const ar = asArray(node.aggregateRating).map((v) => resolveValue(v, byId)).find(isPlainObject);
    if (ar) checkAggregateRating(ar, nodeKey, label, aggRatingRule, false);

    if (options.merchantListing) {
      checkMerchantListing(node, nodeKey, label);
    }
  }

  function checkMerchantListing(product, nodeKey, label) {
    const ml = ruleByScope.get("merchantListing");
    const mo = ruleByScope.get("merchantOffer");
    if (!ml || !mo) return;
    const todayIso = options.todayIso ?? new Date().toISOString().slice(0, 10);

    for (const p of ["name", "image"]) {
      if (!hasValue(product, p)) {
        push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: p, message: `Merchant listing: missing required property '${p}'.`, docUrl: ml.docUrl });
      }
    }

    const offers = asArray(product.offers).map((v) => resolveValue(v, byId)).filter(isPlainObject);
    const plain = offers.filter((o) => !getTypes(o).includes("AggregateOffer"));
    if (plain.length === 0) {
      push({
        code: "BEVEL120",
        severity: "error",
        nodeKey,
        nodeLabel: label,
        property: "offers",
        message: offers.length === 0
          ? "Merchant listing: missing required property 'offers' with at least one Offer."
          : "Merchant listing: 'offers' must contain at least one Offer; AggregateOffer is not allowed.",
        docUrl: ml.docUrl,
      });
    } else if (offers.length !== plain.length) {
      push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "offers", message: "Merchant listing: AggregateOffer is not used for merchant listings.", docUrl: ml.docUrl });
    }

    plain.forEach((o, i) => {
      const at = `offers[${i}]`;
      if (!hasPrice(o, byId)) {
        push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "offers.price", message: `Merchant listing: ${at} is missing required property 'price'.`, docUrl: mo.docUrl });
      } else {
        const pr = priceOf(o, byId);
        if (pr !== null && pr <= 0) {
          push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "offers.price", message: `Merchant listing: ${at} 'price' must be greater than 0.`, docUrl: mo.docUrl });
        }
      }
      if (!hasValue(o, "priceCurrency")) {
        push({ code: "BEVEL120", severity: "error", nodeKey, nodeLabel: label, property: "offers.priceCurrency", message: `Merchant listing: ${at} is missing required property 'priceCurrency'.`, docUrl: mo.docUrl });
      }
      for (const p of mo.recommended) {
        if (!hasValue(o, p)) {
          push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: `offers.${p}`, message: `Merchant listing: ${at} is missing recommended property '${p}'.`, docUrl: mo.docUrl });
        }
      }
      const pv = asArray(o.priceValidUntil)[0];
      if (typeof pv === "string" && /^\d{4}-\d{2}-\d{2}/.test(pv) && pv.slice(0, 10) < todayIso) {
        push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "offers.priceValidUntil", message: `Merchant listing: ${at} 'priceValidUntil' has expired.`, docUrl: mo.docUrl });
      }
    });

    if (!hasValue(product, "description")) {
      push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "description", message: "Merchant listing: missing recommended property 'description'.", docUrl: ml.docUrl });
    }
    const brand = asArray(product.brand).map((v) => resolveValue(v, byId))[0];
    const hasBrandName = (typeof brand === "string" && brand.trim() !== "") || (isPlainObject(brand) && hasValue(brand, "name"));
    if (!hasBrandName) {
      push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "brand.name", message: "Merchant listing: missing recommended property 'brand.name'.", docUrl: ml.docUrl });
    }
    if (!IDENTIFIER_PROPS.some((p) => hasValue(product, p))) {
      push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "gtin/mpn/sku", message: "Merchant listing: missing recommended property 'gtin', 'mpn', or 'sku' (at least one).", docUrl: ml.docUrl });
    }
    if (typeof product.sku === "string" && /\s/.test(product.sku)) {
      push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: "sku", message: "Merchant listing: 'sku' should not contain whitespace.", docUrl: ml.docUrl });
    }
    for (const p of ["shippingDetails", "hasMerchantReturnPolicy"]) {
      if (!hasValue(product, p) && !plain.some((o) => hasValue(o, p))) {
        push({ code: "BEVEL121", severity: "warning", nodeKey, nodeLabel: label, property: p, message: `Merchant listing: missing recommended property '${p}'.`, docUrl: ml.docUrl });
      }
    }
  }

  for (const { node, key, isVariant } of graph.ruleNodes) {
    const types = getTypes(node);
    if (types.length === 0) continue;
    const label = nodeLabel(node);

    for (const g of nodeRules) {
      if (!g.names.some((n) => types.includes(n))) continue;
      for (const p of g.required) {
        if (!isSpecialRequired(g.key, p) && !hasValue(node, p)) {
          push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: p, message: `${g.key}: missing required property '${p}'.`, docUrl: g.docUrl });
        }
      }
      for (const p of g.recommended) {
        if (!hasValue(node, p)) {
          const note = g.googleType ? "" : " (valid schema.org, not a Google Article rich-result type)";
          push({ code: "BEVEL121", severity: "warning", nodeKey: key, nodeLabel: label, property: p, message: `${g.key}: missing recommended property '${p}'${note}.`, docUrl: g.docUrl });
        }
      }

      if (g.key === "BreadcrumbList") {
        const items = asArray(node.itemListElement).map((v) => resolveValue(v, byId));
        if (items.length < 2) {
          push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "itemListElement", message: "BreadcrumbList: itemListElement must contain at least 2 ListItem entries.", docUrl: g.docUrl });
        }
        items.forEach((it, idx) => {
          if (!isPlainObject(it)) {
            push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "itemListElement", message: `BreadcrumbList: itemListElement[${idx}] is not an object.`, docUrl: g.docUrl });
            return;
          }
          if (!hasValue(it, "position")) {
            push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "position", message: `BreadcrumbList: itemListElement[${idx}] missing required property 'position'.`, docUrl: g.docUrl });
          }
          const inner = it.item !== undefined ? resolveValue(it.item, byId) : null;
          if (!hasValue(it, "name") && !(isPlainObject(inner) && hasValue(inner, "name"))) {
            push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "name", message: `BreadcrumbList: itemListElement[${idx}] missing required property 'name'.`, docUrl: g.docUrl });
          }
          if (idx < items.length - 1 && !hasValue(it, "item")) {
            push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "item", message: `BreadcrumbList: itemListElement[${idx}] missing required property 'item' (only the last item may omit it).`, docUrl: g.docUrl });
          }
        });
      } else if (g.key === "Event") {
        eventCount++;
        const locs = asArray(node.location).map((v) => resolveValue(v, byId));
        if (!hasValue(node, "location")) {
          push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "location", message: "Event: missing required property 'location'.", docUrl: g.docUrl });
        } else {
          let sawObj = false;
          for (const loc of locs) {
            if (!isPlainObject(loc)) continue;
            sawObj = true;
            if (getTypes(loc).includes("VirtualLocation")) continue;
            if (!hasValue(loc, "name")) push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "location.name", message: "Event: location is missing required property 'name'.", docUrl: g.docUrl });
            if (!hasValue(loc, "address")) push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "location.address", message: "Event: location is missing required property 'address'.", docUrl: g.docUrl });
          }
          if (!sawObj) {
            push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "location", message: "Event: location must be a Place object with 'name' and 'address'.", docUrl: g.docUrl });
          }
        }
        const eventOffer = ruleByScope.get("eventOffer") ?? { recommended: ["price", "priceCurrency", "availability", "url"], docUrl: g.docUrl };
        asArray(node.offers).forEach((rawO, idx) => {
          const o = resolveValue(rawO, byId);
          if (!isPlainObject(o)) return;
          for (const p of eventOffer.recommended) {
            if (hasValue(o, p) || (p === "price" && hasPrice(o, byId))) continue;
            if (p === "availability" && hasValue(o, "validFrom")) continue;
            push({ code: "BEVEL121", severity: "warning", nodeKey: key, nodeLabel: label, property: `offers.${p}`, message: `Event: offers[${idx}] is missing recommended property '${p}'.`, docUrl: eventOffer.docUrl });
          }
          const av = asArray(o.availability)[0];
          if (typeof av === "string") {
            const clean = av.replace(/^https?:\/\/schema\.org\//, "");
            if (!EVENT_AVAILABILITY.has(clean)) {
              push({ code: "BEVEL121", severity: "warning", nodeKey: key, nodeLabel: label, property: "offers.availability", message: `Event: offers[${idx}] 'availability' should be InStock, SoldOut, or PreOrder.`, docUrl: eventOffer.docUrl });
            }
          }
        });
      } else if (g.key === "ProfilePage") {
        const me = asArray(node.mainEntity).map((v) => resolveValue(v, byId)).find(isPlainObject);
        if (!me) {
          push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "mainEntity", message: "ProfilePage: missing required property 'mainEntity'.", docUrl: g.docUrl });
        } else if (!hasValue(me, "name") && !hasValue(me, "alternateName")) {
          push({ code: "BEVEL120", severity: "error", nodeKey: key, nodeLabel: label, property: "mainEntity.name", message: "ProfilePage: mainEntity is missing required property 'name' (or 'alternateName').", docUrl: g.docUrl });
        }
      } else if (g.key === "Product") {
        checkProduct(node, key, label, g, isVariant);
      } else if (g.key === "Review") {
        // Standalone only: skip reviews already nested inside a Product
        const isNested = graph.edges.some((e) => e.to === key && e.label === "review");
        if (!isNested) checkReview(node, key, label, g, true, true);
      } else if (g.key === "AggregateRating") {
        const isNested = graph.edges.some((e) => e.to === key && e.label === "aggregateRating");
        if (!isNested) checkAggregateRating(node, key, label, g, true);
      }
    }
  }

  if (eventCount > 1) {
    const evRule = nodeRules.find((r) => r.key === "Event");
    push({
      code: "BEVEL124",
      severity: "warning",
      nodeKey: null,
      nodeLabel: `${eventCount} Events`,
      property: "@type",
      message: `Document contains ${eventCount} Event nodes; Google expects one Event per page.`,
      docUrl: evRule?.docUrl ?? "https://developers.google.com/search/docs/appearance/structured-data/event",
    });
  }

  for (const n of graph.nodes) {
    if (n.isOrphan) {
      push({
        code: "ORPHAN",
        severity: "warning",
        nodeKey: n.key,
        nodeLabel: n.label,
        property: "@id",
        message: `Disconnected node '${n.label}' has no incoming or outgoing @id links.`,
        docUrl: "https://getbevel.dev/extensions/bevel-structureddata/usage/",
      });
    }
  }

  // Stamp counts onto nodes so the SVG can show error/advice indicators.
  for (const n of graph.nodes) {
    n.errorCount = 0;
    n.warningCount = 0;
  }
  const nodeByKey = new Map(graph.nodes.map((n) => [n.key, n]));
  for (const iss of issues) {
    if (!iss.nodeKey) continue;
    const n = nodeByKey.get(iss.nodeKey);
    if (!n) continue;
    if (iss.severity === "error") n.errorCount++;
    else n.warningCount++;
  }

  const errorCount = issues.filter((i) => i.severity === "error").length;
  const warningCount = issues.filter((i) => i.severity !== "error").length;

  return { issues, errorCount, warningCount };
}

// ---------------------------------------------------------------------------
// Deterministic layered left-to-right graph layout & SVG renderer
// ---------------------------------------------------------------------------

const NODE_W = 212;
const NODE_H = 74;
const COL_GAP = 124;
const ROW_GAP = 32;
const PAD_X = 36;
const PAD_Y = 36;

/** Compute deterministic (x, y) coordinates for every node in a left-to-right layered layout. */
export function layoutGraph(graph) {
  const nodes = graph.nodes;
  const edges = graph.edges;

  if (nodes.length === 0) {
    return { width: 640, height: 240, nodes: [], edges: [] };
  }

  const nodeMap = new Map(nodes.map((n) => [n.key, n]));
  const out = new Map(nodes.map((n) => [n.key, []]));
  const inDeg = new Map(nodes.map((n) => [n.key, 0]));

  for (const e of edges) {
    if (!nodeMap.has(e.from) || !nodeMap.has(e.to)) continue;
    out.get(e.from).push(e.to);
    inDeg.set(e.to, inDeg.get(e.to) + 1);
  }

  // Assign layers via longest-path BFS bounded to prevent cycles from looping.
  const layer = new Map();
  const queue = [];
  for (const n of nodes) {
    if (inDeg.get(n.key) === 0) {
      layer.set(n.key, 0);
      queue.push(n.key);
    }
  }
  if (queue.length === 0) {
    layer.set(nodes[0].key, 0);
    queue.push(nodes[0].key);
  }

  const maxLayerCap = Math.max(4, nodes.length);
  const visitedCount = new Map();
  while (queue.length > 0) {
    const u = queue.shift();
    const lu = layer.get(u) ?? 0;
    for (const v of out.get(u) ?? []) {
      const seen = (visitedCount.get(`${u}>${v}`) ?? 0) + 1;
      if (seen > 3) continue;
      visitedCount.set(`${u}>${v}`, seen);
      const next = Math.min(maxLayerCap, lu + 1);
      if ((layer.get(v) ?? -1) < next) {
        layer.set(v, next);
        queue.push(v);
      }
    }
  }

  // Ensure disconnected cycle nodes still get a layer.
  for (const n of nodes) {
    if (!layer.has(n.key)) layer.set(n.key, 0);
  }

  const columns = new Map();
  for (const n of nodes) {
    const l = layer.get(n.key);
    if (!columns.has(l)) columns.set(l, []);
    columns.get(l).push(n);
  }

  const sortedLayers = [...columns.keys()].sort((a, b) => a - b);
  // Keep primary entities higher in column 0.
  for (const l of sortedLayers) {
    columns.get(l).sort((a, b) => {
      const score = (n) => (n.missing ? 2 : n.isOrphan ? 1 : 0);
      return score(a) - score(b) || a.primaryType.localeCompare(b.primaryType) || a.label.localeCompare(b.label);
    });
  }

  // Single barycenter pass to reduce edge crossings.
  const rowIndex = new Map();
  const updateRowIndex = (list) => list.forEach((n, i) => rowIndex.set(n.key, i));
  for (const l of sortedLayers) updateRowIndex(columns.get(l));

  const incoming = new Map(nodes.map((n) => [n.key, []]));
  for (const e of edges) {
    if (incoming.has(e.to)) incoming.get(e.to).push(e.from);
  }
  for (let i = 1; i < sortedLayers.length; i++) {
    const col = columns.get(sortedLayers[i]);
    col.sort((a, b) => {
      const avg = (n) => {
        const ps = incoming.get(n.key) ?? [];
        if (ps.length === 0) return rowIndex.get(n.key) ?? 0;
        return ps.reduce((sum, p) => sum + (rowIndex.get(p) ?? 0), 0) / ps.length;
      };
      return avg(a) - avg(b);
    });
    updateRowIndex(col);
  }

  const maxRows = Math.max(...sortedLayers.map((l) => columns.get(l).length));
  const totalContentH = maxRows * NODE_H + Math.max(0, maxRows - 1) * ROW_GAP;
  const placedNodes = [];
  const placedMap = new Map();

  sortedLayers.forEach((l, colIdx) => {
    const col = columns.get(l);
    const colH = col.length * NODE_H + Math.max(0, col.length - 1) * ROW_GAP;
    const offsetY = PAD_Y + (totalContentH - colH) / 2;
    const x = PAD_X + colIdx * (NODE_W + COL_GAP);

    col.forEach((n, rIdx) => {
      const y = offsetY + rIdx * (NODE_H + ROW_GAP);
      const placed = { ...n, x, y, w: NODE_W, h: NODE_H, cx: x + NODE_W / 2, cy: y + NODE_H / 2 };
      placedNodes.push(placed);
      placedMap.set(n.key, placed);
    });
  });

  // Compute routed edges with perpendicular spread when multiple edges share endpoints.
  const pairSeen = new Map();
  const placedEdges = [];
  for (const e of edges) {
    const from = placedMap.get(e.from);
    const to = placedMap.get(e.to);
    if (!from || !to) continue;

    const pKey = `${from.key}|${to.key}`;
    const idx = pairSeen.get(pKey) ?? 0;
    pairSeen.set(pKey, idx + 1);
    const spread = idx === 0 ? 0 : (idx % 2 === 1 ? 1 : -1) * Math.ceil(idx / 2) * 18;

    let x1, y1, x2, y2, cx1, cy1, cx2, cy2, lx, ly;
    if (from.x < to.x) {
      x1 = from.x + from.w;
      y1 = from.cy + spread;
      x2 = to.x;
      y2 = to.cy + spread;
      const dx = Math.max(44, (x2 - x1) * 0.45);
      cx1 = x1 + dx;
      cy1 = y1;
      cx2 = x2 - dx;
      cy2 = y2;
      lx = (x1 + x2) / 2;
      ly = (y1 + y2) / 2 - 6 + spread * 0.25;
    } else if (from.x > to.x) {
      // Back-edge: arc cleanly above or below
      x1 = from.x;
      y1 = from.cy;
      x2 = to.x + to.w;
      y2 = to.cy;
      const lift = Math.max(56, Math.abs(from.x - to.x) * 0.25);
      cx1 = x1 - 40;
      cy1 = Math.min(y1, y2) - lift;
      cx2 = x2 + 40;
      cy2 = Math.min(y1, y2) - lift;
      lx = (x1 + x2) / 2;
      ly = Math.min(y1, y2) - lift * 0.72;
    } else {
      // Same column edge: curve out to the right
      x1 = from.x + from.w;
      y1 = from.cy;
      x2 = to.x + to.w;
      y2 = to.cy;
      const outX = Math.max(from.x + from.w, to.x + to.w) + 54 + Math.abs(spread);
      cx1 = outX;
      cy1 = y1;
      cx2 = outX;
      cy2 = y2;
      lx = outX - 6;
      ly = (y1 + y2) / 2;
    }

    const d = `M ${x1.toFixed(1)} ${y1.toFixed(1)} C ${cx1.toFixed(1)} ${cy1.toFixed(1)}, ${cx2.toFixed(1)} ${cy2.toFixed(1)}, ${x2.toFixed(1)} ${y2.toFixed(1)}`;
    placedEdges.push({ ...e, d, lx, ly });
  }

  const width = Math.max(640, sortedLayers.length * NODE_W + Math.max(0, sortedLayers.length - 1) * COL_GAP + PAD_X * 2 + 24);
  const height = Math.max(240, totalContentH + PAD_Y * 2 + 34);

  return { width, height, nodes: placedNodes, edges: placedEdges };
}

function escXml(str) {
  return String(str ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function truncate(str, max) {
  const s = String(str ?? "");
  return s.length > max ? s.slice(0, max - 1) + "…" : s;
}

/**
 * Render the laid-out graph as an SVG markup string.
 * When standalone is true (for Download SVG), embeds concrete colors and the Bevel colophon.
 */
export function renderGraphSvg(layout, opts = {}) {
  const {
    selectedKey = null,
    standalone = false,
    colors = null,
    includeColophon = standalone,
  } = opts;

  const c = colors ?? {
    bg: "#FBF6EE",
    surface: "#FFFFFF",
    surfaceMuted: "#F2EADC",
    text: "#16161D",
    muted: "#5B5B66",
    line: "#E4DACA",
    edge: "#16161D",
    shadow: "#16161D",
    accent: "#FFC21A",
    accentTint: "#FFEAA6",
    onAccent: "#16161D",
    mint: "#2FD18B",
    brick: "#B4412F",
    brickTint: "#F6E0DA",
    warning: "#C77A00",
  };

  const markerSuffix = standalone ? "exp" : "live";
  const cut = 12;

  const edgeSvg = layout.edges
    .map((e) => {
      const isSelected = selectedKey && (e.from === selectedKey || e.to === selectedKey);
      const isDangling = e.kind === "dangling";
      const isInline = e.kind === "inline";
      const stroke = isDangling ? c.brick : isSelected ? c.edge : isInline ? c.muted : c.edge;
      const strokeW = isSelected ? 2.5 : isDangling ? 2 : 1.5;
      const dash = isDangling ? ' stroke-dasharray="6 4"' : isInline ? ' stroke-dasharray="3 3"' : "";
      const marker = isDangling ? `url(#jlv-arr-err-${markerSuffix})` : `url(#jlv-arr-${markerSuffix})`;
      const labelW = Math.max(36, e.label.length * 6.8 + 12);
      return `<g class="jlv-edge${isSelected ? " is-selected" : ""}${isDangling ? " is-dangling" : ""}" data-from="${escXml(e.from)}" data-to="${escXml(e.to)}">
  <path d="${e.d}" fill="none" stroke="${stroke}" stroke-width="${strokeW}"${dash} marker-end="${marker}" opacity="${selectedKey && !isSelected ? 0.35 : 0.95}"/>
  <rect x="${(e.lx - labelW / 2).toFixed(1)}" y="${(e.ly - 9).toFixed(1)}" width="${labelW.toFixed(1)}" height="18" fill="${isDangling ? c.brickTint : c.bg}" stroke="${isDangling ? c.brick : c.line}" stroke-width="1"/>
  <text x="${e.lx.toFixed(1)}" y="${(e.ly + 4).toFixed(1)}" text-anchor="middle" font-family="JetBrains Mono, ui-monospace, monospace" font-size="10.5" font-weight="600" fill="${isDangling ? c.brick : c.muted}">${escXml(truncate(e.label, 18))}</text>
</g>`;
    })
    .join("\n");

  const nodeSvg = layout.nodes
    .map((n) => {
      const isSelected = selectedKey === n.key;
      const x = n.x;
      const y = n.y;
      const w = n.w;
      const h = n.h;
      const poly = `${x},${y} ${x + w - cut},${y} ${x + w},${y + cut} ${x + w},${y + h} ${x},${y + h}`;
      const shadowPoly = `${x + 4},${y + 4} ${x + w - cut + 4},${y + 4} ${x + w + 4},${y + cut + 4} ${x + w + 4},${y + h + 4} ${x + 4},${y + h + 4}`;
      const fill = n.missing ? c.brickTint : isSelected ? c.accentTint : c.surface;
      const stroke = n.missing ? c.brick : n.errorCount > 0 ? c.brick : isSelected ? c.edge : c.edge;
      const strokeW = isSelected || n.errorCount > 0 || n.missing ? 2.5 : 1.5;
      const dash = n.missing ? ' stroke-dasharray="6 3"' : n.isOrphan ? ' stroke-dasharray="4 3"' : "";
      const typeLabel = truncate(n.types.join(" + ") || "Entity", 24);
      const idLine = n.id ? truncate(shortId(n.id), 26) : "(inline object)";
      const badgeBg = n.missing ? c.brick : n.errorCount > 0 ? c.brick : n.warningCount > 0 ? c.accent : n.isOrphan ? c.warning : c.mint;
      const badgeText = n.missing ? "MISSING" : n.errorCount > 0 ? `${n.errorCount} ERR` : n.warningCount > 0 ? `${n.warningCount} WARN` : n.isOrphan ? "ORPHAN" : "OK";
      const badgeFg = n.missing || n.errorCount > 0 ? c.bg : c.onAccent;
      const badgeW = Math.max(32, badgeText.length * 6.4 + 10);

      const inter = standalone ? "" : ` tabindex="0" role="button" aria-label="${escXml(`${typeLabel}: ${n.label} (${badgeText})`)}"`;
      const dim = selectedKey && !isSelected && !layout.edges.some((e) => (e.from === selectedKey && e.to === n.key) || (e.to === selectedKey && e.from === n.key));

      return `<g class="jlv-node${isSelected ? " is-selected" : ""}${n.missing ? " is-missing" : ""}" data-node-key="${escXml(n.key)}"${inter} opacity="${dim ? 0.5 : 1}">
  <polygon points="${shadowPoly}" fill="${c.shadow}" opacity="${n.missing ? 0.25 : 0.9}"/>
  <polygon points="${poly}" fill="${fill}" stroke="${stroke}" stroke-width="${strokeW}"${dash}/>
  <rect x="${x + 12}" y="${y + 11}" width="${Math.min(w - badgeW - 30, Math.max(40, typeLabel.length * 6.6 + 12))}" height="18" fill="${n.missing ? c.brick : c.surfaceMuted}"/>
  <text x="${x + 18}" y="${y + 23.5}" font-family="JetBrains Mono, ui-monospace, monospace" font-size="10" font-weight="700" fill="${n.missing ? c.bg : c.text}">${escXml(typeLabel)}</text>
  <rect x="${x + w - badgeW - 14}" y="${y + 11}" width="${badgeW}" height="18" fill="${badgeBg}"/>
  <text x="${x + w - badgeW / 2 - 14}" y="${y + 23.5}" text-anchor="middle" font-family="JetBrains Mono, ui-monospace, monospace" font-size="9.5" font-weight="700" fill="${badgeFg}">${escXml(badgeText)}</text>
  <text x="${x + 12}" y="${y + 46}" font-family="Inter, system-ui, sans-serif" font-size="13.5" font-weight="800" fill="${c.text}">${escXml(truncate(n.label, 25))}</text>
  <text x="${x + 12}" y="${y + 62}" font-family="JetBrains Mono, ui-monospace, monospace" font-size="10.5" fill="${c.muted}">${escXml(idLine)}</text>
</g>`;
    })
    .join("\n");

  const colophonSvg = includeColophon
    ? `<g transform="translate(${layout.width - 172}, ${layout.height - 26})">
  <polygon points="0,4 6,0 12,4 12,12 6,16 0,12" fill="${c.accent}" stroke="${c.edge}" stroke-width="1.2"/>
  <text x="18" y="12" font-family="JetBrains Mono, ui-monospace, monospace" font-size="11" font-weight="700" fill="${c.muted}">Bevel | getbevel.dev</text>
</g>`
    : "";

  const bgRect = standalone ? `<rect width="${layout.width}" height="${layout.height}" fill="${c.bg}"/>` : "";

  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${layout.width} ${layout.height}" width="${layout.width}" height="${layout.height}" role="img" aria-label="JSON-LD entity graph diagram">
  <defs>
    <marker id="jlv-arr-${markerSuffix}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6.5" markerHeight="6.5" orient="auto-start-reverse">
      <path d="M 0 1 L 10 5 L 0 9 z" fill="${c.edge}"/>
    </marker>
    <marker id="jlv-arr-err-${markerSuffix}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6.5" markerHeight="6.5" orient="auto-start-reverse">
      <path d="M 0 1 L 10 5 L 0 9 z" fill="${c.brick}"/>
    </marker>
  </defs>
  ${bgRect}
  ${edgeSvg}
  ${nodeSvg}
  ${colophonSvg}
</svg>`;
}

// ---------------------------------------------------------------------------
// Safe JSON-LD emitter (escapes '<' as \u003C and '>' as \u003E)
// ---------------------------------------------------------------------------

/** Emit a script-safe <script type="application/ld+json"> snippet. */
export function emitSafeJsonLd(blocks, options = {}) {
  const { pretty = true, merge = true } = options;
  const validBlocks = blocks.filter((b) => b.parsed !== null && b.error === null);
  if (validBlocks.length === 0) return "";

  const escapeSafe = (json) => json.replace(/</g, "\\u003C").replace(/>/g, "\\u003E");
  const indent = pretty ? 2 : 0;

  if (merge) {
    const merged = mergeBlocksToGraph(validBlocks);
    const body = escapeSafe(JSON.stringify(merged, null, indent));
    return `<script type="application/ld+json">\n${body}\n</script>`;
  }

  return validBlocks
    .map((b) => `<script type="application/ld+json">\n${escapeSafe(JSON.stringify(b.parsed, null, indent))}\n</script>`)
    .join("\n\n");
}

// ---------------------------------------------------------------------------
// Bevel.StructuredData C# / Razor code emitter
// ---------------------------------------------------------------------------

function csStr(val) {
  return JSON.stringify(String(val ?? ""));
}

function csList(items, indent) {
  if (!items.length) return "[]";
  if (items.length <= 2 && items.every((x) => x.length < 48)) return `[${items.join(", ")}]`;
  return `[\n${items.map((x) => `${indent}  ${x},`).join("\n")}\n${indent}]`;
}

function schemaDateExpr(val) {
  if (typeof val !== "string") return null;
  if (/^\d{4}-\d{2}-\d{2}$/.test(val)) {
    const [y, m, d] = val.split("-").map(Number);
    return `new DateOnly(${y}, ${m}, ${d})`;
  }
  if (/^\d{4}-\d{2}-\d{2}T/.test(val)) {
    return `DateTimeOffset.Parse(${csStr(val)})`;
  }
  return null;
}

function enumTail(val, allowed) {
  if (typeof val !== "string") return null;
  const tail = val.replace(/^https?:\/\/schema\.org\//, "");
  return allowed.includes(tail) ? tail : null;
}

function emitNodeExpr(raw, indent = "    ", knownKeys = null) {
  if (!isPlainObject(raw)) return null;
  if (isNodeRef(raw)) {
    return `new NodeRef(${csStr(getId(raw))})`;
  }
  const types = getTypes(raw);
  const t = types[0];
  const inner = indent + "  ";
  const lines = [];
  const used = new Set(["@type", "@context", "@id"]);

  if (getId(raw)) lines.push(`${inner}Id = ${csStr(getId(raw))},`);

  const addStr = (csName, jsonName) => {
    if (typeof raw[jsonName] === "string") {
      used.add(jsonName);
      lines.push(`${inner}${csName} = ${csStr(raw[jsonName])},`);
    }
  };
  const addNum = (csName, jsonName) => {
    if (typeof raw[jsonName] === "number") {
      used.add(jsonName);
      lines.push(`${inner}${csName} = ${raw[jsonName]}${Number.isInteger(raw[jsonName]) ? "" : "m"},`);
    }
  };
  const addStrList = (csName, jsonName) => {
    const vals = asArray(raw[jsonName]).filter((x) => typeof x === "string");
    if (vals.length) {
      used.add(jsonName);
      lines.push(`${inner}${csName} = ${csList(vals.map(csStr), inner)},`);
    }
  };
  const addDate = (csName, jsonName) => {
    const expr = schemaDateExpr(raw[jsonName]);
    if (expr) {
      used.add(jsonName);
      lines.push(`${inner}${csName} = ${expr},`);
    }
  };
  const addChild = (csName, jsonName) => {
    const v = asArray(raw[jsonName])[0];
    if (isPlainObject(v)) {
      const expr = emitNodeExpr(v, inner, knownKeys);
      if (expr) {
        used.add(jsonName);
        lines.push(`${inner}${csName} = ${expr},`);
      }
    }
  };
  const addChildList = (csName, jsonName) => {
    const items = asArray(raw[jsonName])
      .filter(isPlainObject)
      .map((x) => emitNodeExpr(x, inner + "  ", knownKeys))
      .filter(Boolean);
    if (items.length) {
      used.add(jsonName);
      lines.push(`${inner}${csName} = ${csList(items, inner)},`);
    }
  };

  let ctor = null;
  if (t === "WebSite") {
    ctor = "WebSiteNode";
    addStr("Name", "name");
    addStr("AlternateName", "alternateName");
    addStr("Description", "description");
    addStr("Url", "url");
    addStr("InLanguage", "inLanguage");
    addChild("Publisher", "publisher");
  } else if (t === "Organization") {
    ctor = "OrganizationNode";
    addStr("Name", "name");
    addStr("Url", "url");
    addStr("Logo", "logo");
    addStrList("SameAs", "sameAs");
  } else if (t === "Person") {
    ctor = "PersonNode";
    addStr("Name", "name");
    addStr("Url", "url");
    addStr("Image", "image");
    addStr("JobTitle", "jobTitle");
    addStr("Description", "description");
    addStrList("SameAs", "sameAs");
  } else if (t === "ProfilePage") {
    ctor = "ProfilePageNode";
    addStr("Name", "name");
    addStr("Url", "url");
    addChild("MainEntity", "mainEntity");
    addDate("DateCreated", "dateCreated");
    addDate("DateModified", "dateModified");
  } else if (["Article", "BlogPosting", "NewsArticle", "TechArticle"].includes(t)) {
    ctor = "ArticleNode";
    lines.push(`${inner}Type = ArticleType.${t},`);
    addStr("Headline", "headline");
    addStr("Description", "description");
    addStr("Url", "url");
    addStrList("Images", "image");
    addDate("DatePublished", "datePublished");
    addDate("DateModified", "dateModified");
    addChildList("Authors", "author");
    addChild("Publisher", "publisher");
    addStrList("Keywords", "keywords");
    if (typeof raw.wordCount === "number") {
      used.add("wordCount");
      lines.push(`${inner}WordCount = ${raw.wordCount},`);
    }
    addStr("InLanguage", "inLanguage");
    addChild("IsPartOf", "isPartOf");
  } else if (t === "BreadcrumbList") {
    ctor = "BreadcrumbNode";
    const items = asArray(raw.itemListElement)
      .filter(isPlainObject)
      .map((it) => {
        const name = it.name ?? (isPlainObject(it.item) ? it.item.name : "") ?? "";
        const url = typeof it.item === "string" ? it.item : isPlainObject(it.item) ? it.item["@id"] ?? it.item.url : null;
        return url ? `new BreadcrumbItem(${csStr(name)}, ${csStr(url)})` : `new BreadcrumbItem(${csStr(name)})`;
      });
    if (items.length) {
      used.add("itemListElement");
      lines.push(`${inner}Items = ${csList(items, inner)},`);
    }
  } else if (t === "PostalAddress") {
    ctor = "PostalAddressNode";
    addStr("StreetAddress", "streetAddress");
    addStr("AddressLocality", "addressLocality");
    addStr("AddressRegion", "addressRegion");
    addStr("PostalCode", "postalCode");
    addStr("AddressCountry", "addressCountry");
  } else if (t === "Place") {
    ctor = "PlaceNode";
    addStr("Name", "name");
    addStr("Url", "url");
    if (typeof raw.address === "string") addStr("AddressText", "address");
    else if (isPlainObject(raw.address)) addChild("Address", "address");
  } else if (t === "Event") {
    ctor = "EventNode";
    addStr("Name", "name");
    addStr("Description", "description");
    addDate("StartDate", "startDate");
    addDate("EndDate", "endDate");
    const st = enumTail(raw.eventStatus, ["EventScheduled", "EventCancelled", "EventMovedOnline", "EventPostponed", "EventRescheduled"]);
    if (st) {
      used.add("eventStatus");
      lines.push(`${inner}Status = EventStatus.${st.replace(/^Event/, "")},`);
    }
    const mode = enumTail(raw.eventAttendanceMode, ["OfflineEventAttendanceMode", "OnlineEventAttendanceMode", "MixedEventAttendanceMode"]);
    if (mode) {
      used.add("eventAttendanceMode");
      lines.push(`${inner}AttendanceMode = EventAttendanceMode.${mode.replace(/EventAttendanceMode$/, "")},`);
    }
    addStrList("Images", "image");
    addStr("Url", "url");
    addChild("Location", "location");
    addChild("Organizer", "organizer");
    addChildList("Performers", "performer");
    addChildList("Offers", "offers");
  } else if (t === "Brand") {
    ctor = "BrandNode";
    addStr("Name", "name");
  } else if (t === "Offer") {
    ctor = "OfferNode";
    addNum("Price", "price");
    addStr("PriceCurrency", "priceCurrency");
    const av = enumTail(raw.availability, OFFER_AVAILABILITY_NAMES);
    if (av) {
      used.add("availability");
      lines.push(`${inner}Availability = OfferAvailability.${av},`);
    }
    const cond = enumTail(raw.itemCondition, ["NewCondition", "RefurbishedCondition", "UsedCondition"]);
    if (cond) {
      used.add("itemCondition");
      lines.push(`${inner}ItemCondition = OfferItemCondition.${cond.replace(/Condition$/, "")},`);
    }
    addStr("Url", "url");
    addDate("PriceValidUntil", "priceValidUntil");
    addDate("ValidFrom", "validFrom");
    addDate("ValidThrough", "validThrough");
    addChild("Seller", "seller");
  } else if (t === "AggregateOffer") {
    ctor = "AggregateOfferNode";
    addNum("LowPrice", "lowPrice");
    addNum("HighPrice", "highPrice");
    addStr("PriceCurrency", "priceCurrency");
    if (typeof raw.offerCount === "number") {
      used.add("offerCount");
      lines.push(`${inner}OfferCount = ${raw.offerCount},`);
    }
  } else if (t === "Rating") {
    ctor = "RatingNode";
    addNum("RatingValue", "ratingValue");
    addNum("BestRating", "bestRating");
    addNum("WorstRating", "worstRating");
  } else if (t === "AggregateRating") {
    ctor = "AggregateRatingNode";
    addNum("RatingValue", "ratingValue");
    if (typeof raw.ratingCount === "number") {
      used.add("ratingCount");
      lines.push(`${inner}RatingCount = ${raw.ratingCount},`);
    }
    if (typeof raw.reviewCount === "number") {
      used.add("reviewCount");
      lines.push(`${inner}ReviewCount = ${raw.reviewCount},`);
    }
    addNum("BestRating", "bestRating");
    addNum("WorstRating", "worstRating");
    addChild("ItemReviewed", "itemReviewed");
  } else if (t === "Review") {
    ctor = "ReviewNode";
    addChild("Author", "author");
    addChild("ReviewRating", "reviewRating");
    addChild("ItemReviewed", "itemReviewed");
    addStr("Name", "name");
    addStr("ReviewBody", "reviewBody");
    addDate("DatePublished", "datePublished");
  } else if (t === "Product") {
    ctor = "ProductNode";
    addStr("Name", "name");
    addStr("Description", "description");
    addStrList("Images", "image");
    addStr("Sku", "sku");
    addStr("Mpn", "mpn");
    for (const gp of ["gtin14", "gtin13", "gtin12", "gtin8", "gtin"]) {
      if (typeof raw[gp] === "string") {
        used.add(gp);
        lines.push(`${inner}Gtin = ${csStr(raw[gp])},`);
        break;
      }
    }
    addChild("Brand", "brand");
    addStr("Category", "category");
    addStr("Color", "color");
    addStr("Size", "size");
    addStr("Material", "material");
    addStr("Pattern", "pattern");
    addStr("Url", "url");
    addChildList("Offers", "offers");
    addChildList("Reviews", "review");
    addChild("AggregateRating", "aggregateRating");
  } else if (t === "ProductGroup") {
    ctor = "ProductGroupNode";
    addStr("Name", "name");
    addStr("Description", "description");
    addStr("Url", "url");
    addChild("Brand", "brand");
    addStr("ProductGroupId", "productGroupID");
    addStrList("VariesBy", "variesBy");
    addChildList("HasVariant", "hasVariant");
  }

  if (!ctor) {
    const safeJson = JSON.stringify(raw, null, 2).replace(/</g, "\\u003C");
    return `new RawStructuredDataNode(JsonDocument.Parse("""\n${safeJson}\n""").RootElement.Clone())`;
  }

  const extras = Object.keys(raw).filter((k) => !used.has(k) && !k.startsWith("@"));
  if (extras.length > 0) {
    const extraPairs = extras
      .filter((k) => typeof raw[k] === "string" || typeof raw[k] === "number" || typeof raw[k] === "boolean")
      .map((k) => `${inner}  [${csStr(k)}] = ${typeof raw[k] === "string" ? csStr(raw[k]) : String(raw[k])},`);
    if (extraPairs.length) {
      lines.push(`${inner}Extra = new Dictionary<string, object?>\n${inner}{\n${extraPairs.join("\n")}\n${inner}},`);
    }
  }

  return `new ${ctor}\n${indent}{\n${lines.join("\n")}\n${indent}}`;
}

/** Generate idiomatic Program.cs + Razor snippets for Bevel.StructuredData. */
export function emitBevelStructuredData(graph) {
  const tops = graph.nodes.filter((n) => n.isTopLevel && !n.missing);
  const site = tops.find((n) => n.types.includes("WebSite"));
  const org = tops.find((n) => n.types.includes("Organization"));

  let siteUrl = "https://example.com";
  if (site?.raw?.url) {
    try {
      siteUrl = new URL(site.raw.url).origin;
    } catch {
      // keep default
    }
  }

  const progLines = [
    "using Bevel.StructuredData;",
    "",
    "builder.AddBevel(options =>",
    `    options.SiteUrl = ${csStr(siteUrl)});`,
    "",
    "builder.Services.AddBevelStructuredData(o =>",
    "{",
    `    o.SiteName = ${csStr(site?.raw?.name ?? "My site")};`,
    `    o.Language = ${csStr(site?.raw?.inLanguage ?? "en")};`,
  ];
  if (org?.raw?.name) progLines.push(`    o.OrganizationName = ${csStr(org.raw.name)};`);
  if (org?.raw?.url) progLines.push(`    o.OrganizationUrl = ${csStr(org.raw.url)};`);
  if (typeof org?.raw?.logo === "string") progLines.push(`    o.OrganizationLogo = ${csStr(org.raw.logo)};`);
  progLines.push("});");

  // Emit non-WebSite/Organization top-level nodes as Razor <StructuredDataNode> components.
  const pageNodes = tops.filter((n) => !n.types.includes("WebSite") && !n.types.includes("Organization"));
  const razorNodes = pageNodes.length > 0 ? pageNodes : tops;
  const razorParts = razorNodes.map((n) => {
    const expr = emitNodeExpr(n.raw, "  ");
    return `<StructuredDataNode Node="@(${expr})" />`;
  });

  const razor = razorParts.length
    ? razorParts.join("\n\n")
    : `@* Add a JSON-LD node to generate Razor markup. *@`;

  return {
    programCs: progLines.join("\n"),
    razor,
    combined: `// Program.cs\n${progLines.join("\n")}\n\n@* Page.razor *@\n${razor}`,
  };
}

// ---------------------------------------------------------------------------
// Google rich snippet preview builder
// ---------------------------------------------------------------------------

/** Extract structured fields to display in a realistic mock Google search result card. */
export function buildRichPreview(graph) {
  const nodes = graph.nodes.filter((n) => !n.missing);
  const byId = graph.byId;
  const site = nodes.find((n) => n.types.includes("WebSite"));
  const org = nodes.find((n) => n.types.includes("Organization"));
  const product = nodes.find((n) => n.types.includes("Product"));
  const event = nodes.find((n) => n.types.includes("Event"));
  const article = nodes.find((n) => n.types.some((t) => ["BlogPosting", "NewsArticle", "Article", "TechArticle"].includes(t)));
  const profile = nodes.find((n) => n.types.includes("ProfilePage"));
  const breadcrumb = nodes.find((n) => n.types.includes("BreadcrumbList"));

  const siteName = site?.raw?.name ?? org?.raw?.name ?? "example.com";
  let trail = "https://example.com";
  if (breadcrumb?.raw?.itemListElement) {
    const items = asArray(breadcrumb.raw.itemListElement)
      .map((x) => resolveValue(x, byId))
      .filter(isPlainObject)
      .map((x) => x.name)
      .filter(Boolean);
    if (items.length) trail = items.join(" › ");
  } else if (article?.raw?.url || product?.raw?.url || event?.raw?.url || profile?.raw?.url) {
    trail = article?.raw?.url ?? product?.raw?.url ?? event?.raw?.url ?? profile?.raw?.url;
  }

  if (product) {
    const r = product.raw;
    const offer = asArray(r.offers).map((x) => resolveValue(x, byId)).find(isPlainObject);
    const rating = asArray(r.aggregateRating).map((x) => resolveValue(x, byId)).find(isPlainObject);
    const avail = typeof offer?.availability === "string"
      ? offer.availability.replace(/^https?:\/\/schema\.org\//, "").replace(/([a-z])([A-Z])/g, "$1 $2")
      : null;
    return {
      kind: "Product",
      siteName,
      trail,
      title: r.name ?? "Untitled Product",
      description: r.description ?? "",
      meta: [
        rating?.ratingValue ? `${rating.ratingValue} ★ (${rating.ratingCount ?? rating.reviewCount ?? 0} reviews)` : null,
        offer?.price !== undefined ? `${offer.priceCurrency ?? ""} ${offer.price}`.trim() : null,
        avail,
      ].filter(Boolean),
    };
  }

  if (event) {
    const r = event.raw;
    const loc = asArray(r.location).map((x) => resolveValue(x, byId)).find(isPlainObject);
    const offer = asArray(r.offers).map((x) => resolveValue(x, byId)).find(isPlainObject);
    return {
      kind: "Event",
      siteName,
      trail,
      title: r.name ?? "Untitled Event",
      description: r.description ?? "",
      meta: [
        r.startDate ? String(r.startDate).slice(0, 10) : null,
        loc?.name ?? null,
        offer?.price !== undefined ? `From ${offer.priceCurrency ?? ""} ${offer.price}`.trim() : null,
      ].filter(Boolean),
    };
  }

  if (article) {
    const r = article.raw;
    const firstAuthor = asArray(r.author).map((x) => resolveValue(x, byId)).find(Boolean);
    const authorName = typeof firstAuthor === "string" ? firstAuthor : firstAuthor?.name ?? null;
    return {
      kind: getTypes(r)[0] ?? "Article",
      siteName,
      trail,
      title: r.headline ?? r.name ?? "Untitled Article",
      description: r.description ?? "",
      meta: [
        r.datePublished ? String(r.datePublished).slice(0, 10) : null,
        authorName ? `By ${authorName}` : null,
      ].filter(Boolean),
    };
  }

  if (profile) {
    const r = profile.raw;
    const me = asArray(r.mainEntity).map((x) => resolveValue(x, byId)).find(isPlainObject);
    return {
      kind: "ProfilePage",
      siteName,
      trail,
      title: r.name ?? me?.name ?? "Profile",
      description: me?.description ?? me?.jobTitle ?? "",
      meta: [me?.name, me?.jobTitle].filter(Boolean),
    };
  }

  const first = nodes[0];
  return {
    kind: first?.primaryType ?? "Page",
    siteName,
    trail,
    title: first?.label ?? "No structured data",
    description: first?.raw?.description ?? "",
    meta: [],
  };
}

// ---------------------------------------------------------------------------
// Shareable URL hash encoding (preset shortcut or deflated base64url payload)
// ---------------------------------------------------------------------------

function toBase64Url(bytes) {
  let bin = "";
  for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
  return btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function fromBase64Url(str) {
  const padded = str.replace(/-/g, "+").replace(/_/g, "/") + "===".slice((str.length + 3) % 4);
  const bin = atob(padded);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

export async function encodeShareHash(state) {
  if (state.presetId) {
    return `#v=1&p=${encodeURIComponent(state.presetId)}${state.merchant ? "&m=1" : ""}`;
  }
  const payload = JSON.stringify({ t: state.text, m: state.merchant ? 1 : 0 });
  const bytes = new TextEncoder().encode(payload);

  if (typeof CompressionStream === "function") {
    const cs = new CompressionStream("deflate-raw");
    const writer = cs.writable.getWriter();
    writer.write(bytes);
    writer.close();
    const compressed = new Uint8Array(await new Response(cs.readable).arrayBuffer());
    const encoded = `#v=1&z=${toBase64Url(compressed)}`;
    if (encoded.length <= MAX_SHARE_HASH_CHARS) return encoded;
    return null;
  }

  const encoded = `#v=1&d=${toBase64Url(bytes)}`;
  return encoded.length <= MAX_SHARE_HASH_CHARS ? encoded : null;
}

export async function decodeShareHash(hash) {
  if (!hash || !hash.startsWith("#")) return null;
  const params = new URLSearchParams(hash.slice(1));
  if (params.get("v") !== "1") return null;

  const p = params.get("p");
  if (p) return { presetId: p, merchant: params.get("m") === "1" };

  const z = params.get("z");
  if (z && typeof DecompressionStream === "function") {
    try {
      const bytes = fromBase64Url(z);
      const ds = new DecompressionStream("deflate-raw");
      const writer = ds.writable.getWriter();
      writer.write(bytes);
      writer.close();
      const text = new TextDecoder().decode(await new Response(ds.readable).arrayBuffer());
      const parsed = JSON.parse(text);
      if (typeof parsed.t === "string") return { text: parsed.t, merchant: parsed.m === 1 };
    } catch {
      return null;
    }
  }

  const d = params.get("d");
  if (d) {
    try {
      const text = new TextDecoder().decode(fromBase64Url(d));
      const parsed = JSON.parse(text);
      if (typeof parsed.t === "string") return { text: parsed.t, merchant: parsed.m === 1 };
    } catch {
      return null;
    }
  }

  return null;
}
