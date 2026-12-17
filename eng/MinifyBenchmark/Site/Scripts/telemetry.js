/**
 * Prism privacy-friendly telemetry.
 *
 * Collects page timing, Core Web Vitals, uncaught errors and a handful of
 * interaction events. There are no cookies and no personal data: a random
 * per-tab session id is the only identifier. Events are batched in memory
 * and, when an endpoint is configured through
 * `<meta name="prism:telemetry" content="https://...">`, delivered with
 * `navigator.sendBeacon`. Without an endpoint (as in this sample site) the
 * batches stay in sessionStorage so nothing leaves the browser.
 */
(function (window, document) {
  'use strict';

  var Prism = window.Prism;
  var dom = Prism.dom;

  var MAX_QUEUE = 50;
  var FLUSH_INTERVAL = 10000;
  var STORAGE_KEY = 'prism:telemetry';

  var queue = [];
  var sessionId = createSessionId();
  var vitals = { lcp: 0, cls: 0, fid: 0, inp: 0 };
  var endpoint = null;
  var timer = null;

  /**
   * Creates a random identifier for this tab session.
   * @returns {string}
   */
  function createSessionId() {
    var chars = 'abcdefghijklmnopqrstuvwxyz0123456789';
    var id = '';
    var i;
    if (window.crypto && window.crypto.getRandomValues) {
      var bytes = new Uint8Array(12);
      window.crypto.getRandomValues(bytes);
      for (i = 0; i < bytes.length; i++) {
        id += chars.charAt(bytes[i] % chars.length);
      }
      return id;
    }
    for (i = 0; i < 12; i++) {
      id += chars.charAt(Math.floor(Math.random() * chars.length));
    }
    return id;
  }

  /** Rounds to one decimal place so payloads stay small. */
  function round(value) {
    return Math.round(value * 10) / 10;
  }

  /**
   * Adds an event to the queue and flushes when the queue is full.
   * @param {string} name Event name.
   * @param {Object} [data] Extra, non-personal properties.
   */
  function track(name, data) {
    queue.push({
      name: name,
      data: data || {},
      path: window.location.pathname,
      session: sessionId,
      at: Math.round(performance.now())
    });
    if (queue.length >= MAX_QUEUE) {
      flush();
    }
  }

  /**
   * Delivers or persists the queued events. Called on a timer and when the
   * page is hidden, which is the last reliable moment to send data.
   */
  function flush() {
    if (!queue.length) {
      return;
    }
    var batch = queue.splice(0, queue.length);
    var payload = JSON.stringify({ session: sessionId, events: batch });

    if (endpoint && navigator.sendBeacon) {
      navigator.sendBeacon(endpoint, payload);
      return;
    }
    try {
      var stored = JSON.parse(window.sessionStorage.getItem(STORAGE_KEY) || '[]');
      stored = stored.concat(batch).slice(-200);
      window.sessionStorage.setItem(STORAGE_KEY, JSON.stringify(stored));
    } catch (error) {
      /* Storage unavailable: dropping a batch is acceptable for telemetry. */
    }
  }

  /* ------------------------------------------------------------------ *
   * Observers
   * ------------------------------------------------------------------ */

  /**
   * Starts a PerformanceObserver for one entry type, ignoring browsers that
   * do not support it.
   */
  function observe(type, callback, extra) {
    if (!('PerformanceObserver' in window)) {
      return;
    }
    try {
      var options = { type: type, buffered: true };
      var key;
      for (key in extra) {
        if (Object.prototype.hasOwnProperty.call(extra, key)) {
          options[key] = extra[key];
        }
      }
      new PerformanceObserver(function (list) {
        list.getEntries().forEach(callback);
      }).observe(options);
    } catch (error) {
      /* Entry type not supported in this browser. */
    }
  }

  function observeVitals() {
    observe('largest-contentful-paint', function (entry) {
      vitals.lcp = round(entry.renderTime || entry.loadTime || entry.startTime);
    });

    observe('layout-shift', function (entry) {
      if (!entry.hadRecentInput) {
        vitals.cls = round((vitals.cls + entry.value) * 1000) / 1000;
      }
    });

    observe('first-input', function (entry) {
      vitals.fid = round(entry.processingStart - entry.startTime);
    });

    observe('event', function (entry) {
      if (entry.interactionId && entry.duration > vitals.inp) {
        vitals.inp = round(entry.duration);
      }
    }, { durationThreshold: 40 });
  }

  /** Records navigation timing once the load event has fully finished. */
  function recordNavigation() {
    var entries = performance.getEntriesByType ? performance.getEntriesByType('navigation') : [];
    var nav = entries[0];
    if (!nav) {
      return;
    }
    var paint = {};
    (performance.getEntriesByType('paint') || []).forEach(function (entry) {
      paint[entry.name] = round(entry.startTime);
    });
    track('page_view', {
      ttfb: round(nav.responseStart - nav.requestStart),
      dcl: round(nav.domContentLoadedEventEnd),
      load: round(nav.loadEventEnd),
      fcp: paint['first-contentful-paint'] || 0,
      transfer: nav.transferSize || 0,
      type: nav.type,
      theme: Prism.theme ? Prism.theme.get() : 'unknown',
      viewport: window.innerWidth + 'x' + window.innerHeight
    });
  }

  /** Counts resources by initiator type so regressions are easy to spot. */
  function recordResources() {
    var counts = {};
    var bytes = 0;
    (performance.getEntriesByType('resource') || []).forEach(function (entry) {
      counts[entry.initiatorType] = (counts[entry.initiatorType] || 0) + 1;
      bytes += entry.transferSize || 0;
    });
    track('resources', { counts: counts, bytes: bytes });
  }

  /* ------------------------------------------------------------------ *
   * Errors and interactions
   * ------------------------------------------------------------------ */

  function observeErrors() {
    var seen = {};

    function report(kind, message, source, line) {
      var key = kind + ':' + message + ':' + line;
      if (seen[key]) {
        return;
      }
      seen[key] = true;
      track('error', {
        kind: kind,
        message: String(message).slice(0, 200),
        source: source ? String(source).split('/').pop() : '',
        line: line || 0
      });
    }

    dom.on(window, 'error', function (event) {
      report('error', event.message, event.filename, event.lineno);
    });
    dom.on(window, 'unhandledrejection', function (event) {
      var reason = event.reason;
      report('promise', reason && reason.message ? reason.message : reason, '', 0);
    });
  }

  function observeInteractions() {
    /* One delegated listener instead of one per element. */
    dom.on(document, 'click', function (event) {
      var node = event.target.closest ? event.target.closest('a, button') : null;
      if (!node) {
        return;
      }
      var label = (node.getAttribute('aria-label') || node.textContent || '').replace(/\s+/g, ' ').trim();
      var href = node.getAttribute('href');
      track('click', {
        tag: node.tagName.toLowerCase(),
        label: label.slice(0, 60),
        external: !!(href && /^https?:\/\//.test(href) && href.indexOf(window.location.host) === -1)
      });
    }, true);

    Prism.events.on('theme:change', function (detail) {
      track('theme_change', detail);
    });
    Prism.events.on('tabs:change', function (detail) {
      track('tab_change', detail);
    });
    Prism.events.on('accordion:toggle', function (detail) {
      track('faq_toggle', detail);
    });
    Prism.events.on('billing:change', function (detail) {
      track('billing_change', detail);
    });
    Prism.events.on('search:results', function (detail) {
      track('search', { length: detail.query.length, count: detail.count });
    });
  }

  /** Tracks how far down the page people read, in 25 percent steps. */
  function observeScrollDepth() {
    var reached = 0;
    var onScroll = dom.debounce(function () {
      var doc = document.documentElement;
      var scrollable = doc.scrollHeight - window.innerHeight;
      if (scrollable <= 0) {
        return;
      }
      var depth = Math.floor((window.pageYOffset / scrollable) * 4) * 25;
      if (depth > reached) {
        reached = depth;
        track('scroll_depth', { percent: depth });
      }
    }, 150);
    dom.on(window, 'scroll', onScroll, { passive: true });
  }

  /* ------------------------------------------------------------------ *
   * Lifecycle
   * ------------------------------------------------------------------ */

  function init() {
    var meta = dom.qs('meta[name="prism:telemetry"]');
    endpoint = meta ? meta.getAttribute('content') : null;

    /* Respect Do Not Track and Global Privacy Control. */
    if (navigator.doNotTrack === '1' || navigator.globalPrivacyControl === true) {
      Prism.telemetry = { enabled: false, track: function () {}, vitals: vitals };
      return;
    }

    observeVitals();
    observeErrors();
    observeInteractions();
    observeScrollDepth();

    window.addEventListener('load', function () {
      /* Wait one task so loadEventEnd is populated. */
      window.setTimeout(function () {
        recordNavigation();
        recordResources();
      }, 0);
    });

    dom.on(document, 'visibilitychange', function () {
      if (document.visibilityState === 'hidden') {
        track('vitals', vitals);
        flush();
      }
    });
    dom.on(window, 'pagehide', flush);

    timer = window.setInterval(flush, FLUSH_INTERVAL);
  }

  Prism.telemetry = {
    enabled: true,
    track: track,
    flush: flush,
    vitals: vitals,
    stop: function () {
      window.clearInterval(timer);
      flush();
    }
  };

  init();
})(window, document);
