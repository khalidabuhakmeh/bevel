/**
 * Prism site search.
 *
 * A small client-side search over a static page index. The dialog opens from
 * any `[data-search-open]` button or with Cmd/Ctrl+K and "/", ranks results
 * with a weighted token match, highlights matches and supports full keyboard
 * navigation (arrows, Enter, Escape) with focus trapping.
 */
(function (window, document) {
  'use strict';

  var Prism = window.Prism;
  var dom = Prism.dom;
  var qs = dom.qs;
  var qsa = dom.qsa;
  var on = dom.on;
  var el = dom.el;

  /**
   * Static search index. In a real deployment this would be generated at
   * build time; here it describes the sections and guides of the sample site.
   */
  var INDEX = [
    { title: 'Getting started with Prism', url: '/guides/#getting-started', tags: 'install cli quickstart setup', body: 'Install the Prism CLI, authenticate and deploy your first service in under five minutes.' },
    { title: 'Deploy from Git', url: '/guides/#deploy-from-git', tags: 'git deploy ci push', body: 'Connect a repository and every push builds, tests and ships a preview environment automatically.' },
    { title: 'Edge functions', url: '/#features', tags: 'edge functions serverless runtime', body: 'Run TypeScript, Rust or WebAssembly at more than 300 locations with cold starts under five milliseconds.' },
    { title: 'Managed Postgres', url: '/#features', tags: 'database postgres sql branching', body: 'Serverless Postgres with instant branching, point in time recovery and connection pooling built in.' },
    { title: 'Observability', url: '/guides/#observability', tags: 'logs metrics traces opentelemetry', body: 'Logs, metrics and distributed traces in one place with OpenTelemetry-native ingestion.' },
    { title: 'Custom domains and TLS', url: '/guides/#custom-domains', tags: 'domain dns certificate tls https', body: 'Add a domain, point a CNAME and Prism provisions and renews certificates automatically.' },
    { title: 'Environment variables and secrets', url: '/guides/#secrets', tags: 'env secrets config vault', body: 'Encrypted secrets are scoped per environment and injected at runtime, never baked into images.' },
    { title: 'Preview environments', url: '/guides/#previews', tags: 'preview pull request review', body: 'Every pull request gets an isolated URL with its own database branch and seeded data.' },
    { title: 'Roles and permissions', url: '/guides/#access-control', tags: 'rbac sso saml permissions team', body: 'Fine-grained roles, SAML single sign-on and audit logs for teams that need governance.' },
    { title: 'Pricing and plans', url: '/pricing/', tags: 'price cost billing plan free pro enterprise', body: 'Compare the Hobby, Team and Enterprise plans and see what is included in each tier.' },
    { title: 'Benchmarks', url: '/#benchmarks', tags: 'performance latency throughput speed', body: 'How Prism compares with other platforms for cold start time, p99 latency and build duration.' },
    { title: 'Frequently asked questions', url: '/#faq', tags: 'faq help support questions', body: 'Answers about migrations, data residency, uptime guarantees and support response times.' },
    { title: 'Migrating from another platform', url: '/guides/#migration', tags: 'migrate import move', body: 'Step-by-step checklists for moving workloads from containers, serverless or static hosts.' },
    { title: 'Status and uptime', url: '/#benchmarks', tags: 'status uptime sla incident', body: 'Prism publishes a 99.99 percent uptime SLA for Team and Enterprise plans.' }
  ];

  var dialog = null;
  var input = null;
  var list = null;
  var lastFocus = null;
  var results = [];
  var activeIndex = -1;

  /**
   * Lower-cases text and splits it into searchable tokens.
   * @param {string} text Raw text.
   * @returns {string[]}
   */
  function tokenize(text) {
    return String(text || '')
      .toLowerCase()
      .replace(/[^a-z0-9\s-]/g, ' ')
      .split(/\s+/)
      .filter(function (token) {
        return token.length > 0;
      });
  }

  /**
   * Scores one index entry against the query tokens. Title hits weigh most,
   * then tags, then body text. Every token must match somewhere.
   * @returns {number} Score, or 0 when the entry does not match.
   */
  function score(entry, tokens) {
    var title = entry.title.toLowerCase();
    var tags = entry.tags.toLowerCase();
    var body = entry.body.toLowerCase();
    var total = 0;
    var i;
    var token;
    var hit;

    for (i = 0; i < tokens.length; i++) {
      token = tokens[i];
      hit = 0;
      if (title.indexOf(token) === 0) {
        hit += 12;
      } else if (title.indexOf(token) !== -1) {
        hit += 8;
      }
      if (tags.indexOf(token) !== -1) {
        hit += 5;
      }
      if (body.indexOf(token) !== -1) {
        hit += 2;
      }
      if (hit === 0) {
        return 0;
      }
      total += hit;
    }
    return total;
  }

  /**
   * Runs a query and returns up to `limit` ranked entries.
   * @param {string} query User input.
   * @param {number} [limit] Maximum number of results.
   * @returns {Object[]}
   */
  function search(query, limit) {
    var tokens = tokenize(query);
    if (!tokens.length) {
      return INDEX.slice(0, 6);
    }
    return INDEX
      .map(function (entry) {
        return { entry: entry, score: score(entry, tokens) };
      })
      .filter(function (item) {
        return item.score > 0;
      })
      .sort(function (a, b) {
        return b.score - a.score || a.entry.title.localeCompare(b.entry.title);
      })
      .slice(0, limit || 8)
      .map(function (item) {
        return item.entry;
      });
  }

  /**
   * Escapes a string for use inside a regular expression.
   */
  function escapeRegExp(value) {
    return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  }

  /**
   * Builds a DOM fragment for `text` with every query token wrapped in <mark>.
   * Uses DOM nodes rather than innerHTML so user input is never interpreted.
   */
  function highlight(text, tokens) {
    var fragment = document.createDocumentFragment();
    if (!tokens.length) {
      fragment.appendChild(document.createTextNode(text));
      return fragment;
    }
    var pattern = new RegExp('(' + tokens.map(escapeRegExp).join('|') + ')', 'ig');
    text.split(pattern).forEach(function (part, index) {
      if (index % 2 === 1) {
        fragment.appendChild(el('mark', { text: part }));
      } else if (part) {
        fragment.appendChild(document.createTextNode(part));
      }
    });
    return fragment;
  }

  /** Marks one result as the active descendant for keyboard users. */
  function setActive(index) {
    var links = qsa('a', list);
    if (!links.length) {
      activeIndex = -1;
      input.removeAttribute('aria-activedescendant');
      return;
    }
    activeIndex = (index + links.length) % links.length;
    links.forEach(function (link, i) {
      link.setAttribute('aria-selected', String(i === activeIndex));
    });
    input.setAttribute('aria-activedescendant', links[activeIndex].id);
    links[activeIndex].scrollIntoView({ block: 'nearest' });
  }

  /** Renders the current result set into the list. */
  function render(query) {
    var tokens = tokenize(query);
    results = search(query);
    list.textContent = '';

    if (!results.length) {
      list.appendChild(el('li', { 'class': 'search-results__empty', text: 'No results for "' + query + '"' }));
      setActive(-1);
      return;
    }

    results.forEach(function (entry, index) {
      var title = el('span', { 'class': 'search-results__title' });
      var excerpt = el('span', { 'class': 'search-results__excerpt' });
      title.appendChild(highlight(entry.title, tokens));
      excerpt.appendChild(highlight(entry.body, tokens));

      var link = el('a', { href: entry.url, id: 'search-result-' + index, role: 'option' }, [title, excerpt]);
      list.appendChild(el('li', { 'class': 'search-results__item', role: 'presentation' }, [link]));
    });
    setActive(0);
    Prism.events.emit('search:results', { query: query, count: results.length });
  }

  /** Keeps Tab focus inside the dialog while it is open. */
  function trapFocus(event) {
    if (event.key !== 'Tab') {
      return;
    }
    var focusable = qsa('input, a[href], button', dialog).filter(function (node) {
      return !node.disabled && node.offsetParent !== null;
    });
    if (!focusable.length) {
      return;
    }
    var first = focusable[0];
    var last = focusable[focusable.length - 1];
    if (event.shiftKey && document.activeElement === first) {
      last.focus();
      event.preventDefault();
    } else if (!event.shiftKey && document.activeElement === last) {
      first.focus();
      event.preventDefault();
    }
  }

  /** Handles arrow, Enter and Escape keys while the dialog is open. */
  function onDialogKeydown(event) {
    switch (event.key) {
      case 'Escape':
        event.preventDefault();
        close();
        break;
      case 'ArrowDown':
        event.preventDefault();
        setActive(activeIndex + 1);
        break;
      case 'ArrowUp':
        event.preventDefault();
        setActive(activeIndex - 1);
        break;
      case 'Enter':
        if (activeIndex > -1) {
          event.preventDefault();
          qsa('a', list)[activeIndex].click();
        }
        break;
      default:
        trapFocus(event);
    }
  }

  /** Builds the dialog markup once, on first use. */
  function build() {
    input = el('input', {
      type: 'search',
      'class': 'search-dialog__input',
      placeholder: 'Search guides, features and pricing',
      'aria-label': 'Search the site',
      role: 'combobox',
      'aria-expanded': 'true',
      'aria-controls': 'search-results',
      autocomplete: 'off',
      spellcheck: 'false'
    });
    list = el('ul', { 'class': 'search-results', id: 'search-results', role: 'listbox', 'aria-label': 'Search results' });

    var icon = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    icon.setAttribute('viewBox', '0 0 24 24');
    icon.setAttribute('fill', 'none');
    icon.setAttribute('stroke', 'currentColor');
    icon.setAttribute('stroke-width', '2');
    icon.setAttribute('aria-hidden', 'true');
    icon.innerHTML = '<circle cx="11" cy="11" r="7"></circle><path d="m20 20-3.5-3.5"></path>';

    var footer = el('div', { 'class': 'search-dialog__footer' }, [
      el('span', { text: 'Enter to open' }),
      el('span', { text: 'Arrow keys to navigate' }),
      el('span', { text: 'Esc to close' })
    ]);
    var panel = el('div', { 'class': 'search-dialog__panel' }, [
      el('div', { 'class': 'search-dialog__field' }, [icon, input]),
      list,
      footer
    ]);

    dialog = el('div', { 'class': 'search-dialog', role: 'dialog', 'aria-modal': 'true', 'aria-label': 'Site search', hidden: '' }, [panel]);
    document.body.appendChild(dialog);

    on(input, 'input', dom.debounce(function () {
      render(input.value);
    }, 60));
    on(dialog, 'keydown', onDialogKeydown);
    on(dialog, 'mousedown', function (event) {
      if (event.target === dialog) {
        close();
      }
    });
    on(list, 'click', function (event) {
      if (event.target.closest && event.target.closest('a')) {
        close();
      }
    });
  }

  /** Opens the dialog and focuses the input. */
  function open() {
    if (!dialog) {
      build();
    }
    lastFocus = document.activeElement;
    dialog.hidden = false;
    document.documentElement.style.overflow = 'hidden';
    input.value = '';
    render('');
    input.focus();
    Prism.events.emit('search:open');
  }

  /** Closes the dialog and restores focus to where the user was. */
  function close() {
    if (!dialog || dialog.hidden) {
      return;
    }
    dialog.hidden = true;
    document.documentElement.style.overflow = '';
    if (lastFocus && lastFocus.focus) {
      lastFocus.focus();
    }
    Prism.events.emit('search:close');
  }

  function init() {
    qsa('[data-search-open]').forEach(function (button) {
      on(button, 'click', open);
    });

    on(document, 'keydown', function (event) {
      var target = event.target;
      var tag = target && target.tagName ? target.tagName.toLowerCase() : '';
      var typing = tag === 'input' || tag === 'textarea' || tag === 'select';
      var isShortcut = (event.key === 'k' || event.key === 'K') && (event.metaKey || event.ctrlKey);
      if (isShortcut || (event.key === '/' && !typing)) {
        event.preventDefault();
        if (dialog && !dialog.hidden) {
          close();
        } else {
          open();
        }
      }
    });
  }

  Prism.search = { open: open, close: close, query: search, tokenize: tokenize };

  dom.ready(init);
})(window, document);
