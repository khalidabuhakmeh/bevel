/**
 * Prism UI components.
 *
 * Progressive enhancement for server-rendered markup. Every component is
 * opt-in through a data attribute and the page remains readable without
 * JavaScript:
 *
 *   [data-nav-toggle]   mobile navigation
 *   [data-tabs]         accessible tab list
 *   [data-accordion]    single-open disclosure group
 *   [data-copy]         copy-to-clipboard buttons
 *   [data-billing]      monthly / yearly price switch
 *   [data-reveal]       fade-in on scroll
 *   [data-signup]       newsletter form
 */
(function (window, document) {
  'use strict';

  var Prism = window.Prism;
  var dom = Prism.dom;
  var qs = dom.qs;
  var qsa = dom.qsa;
  var on = dom.on;
  var el = dom.el;

  /* ------------------------------------------------------------------ *
   * Toasts
   * ------------------------------------------------------------------ */

  var toastRegion = null;

  /**
   * Shows a short status message in the bottom-right corner.
   * @param {string} message Text to announce.
   * @param {number} [duration] Milliseconds before it disappears.
   */
  function toast(message, duration) {
    if (!toastRegion) {
      toastRegion = el('div', { 'class': 'toast-region', role: 'status', 'aria-live': 'polite' });
      document.body.appendChild(toastRegion);
    }
    var node = el('div', { 'class': 'toast', text: message });
    toastRegion.appendChild(node);
    window.setTimeout(function () {
      node.classList.add('is-leaving');
      window.setTimeout(function () {
        if (node.parentNode) {
          node.parentNode.removeChild(node);
        }
      }, 220);
    }, duration || 2600);
  }

  /* ------------------------------------------------------------------ *
   * Mobile navigation
   * ------------------------------------------------------------------ */

  function initNavigation() {
    var button = qs('[data-nav-toggle]');
    var nav = qs('#site-nav');
    if (!button || !nav) {
      return;
    }

    function setOpen(open) {
      nav.classList.toggle('is-open', open);
      button.setAttribute('aria-expanded', String(open));
      button.setAttribute('aria-label', open ? 'Close menu' : 'Open menu');
    }

    on(button, 'click', function () {
      setOpen(button.getAttribute('aria-expanded') !== 'true');
    });
    on(document, 'keydown', function (event) {
      if (event.key === 'Escape' && nav.classList.contains('is-open')) {
        setOpen(false);
        button.focus();
      }
    });
    on(nav, 'click', function (event) {
      if (event.target.closest && event.target.closest('a')) {
        setOpen(false);
      }
    });
    /* Reset when the layout switches back to the desktop navigation. */
    if (window.matchMedia) {
      var query = window.matchMedia('(min-width: 861px)');
      var reset = function (event) {
        if (event.matches) {
          setOpen(false);
        }
      };
      if (query.addEventListener) {
        query.addEventListener('change', reset);
      }
    }
  }

  /* ------------------------------------------------------------------ *
   * Tabs (WAI-ARIA tabs pattern with automatic activation)
   * ------------------------------------------------------------------ */

  function initTabs(root) {
    var tabs = qsa('[role="tab"]', root);
    var panels = qsa('[role="tabpanel"]', root);

    function select(tab, moveFocus) {
      tabs.forEach(function (other) {
        var selected = other === tab;
        other.setAttribute('aria-selected', String(selected));
        other.setAttribute('tabindex', selected ? '0' : '-1');
      });
      panels.forEach(function (panel) {
        panel.hidden = panel.id !== tab.getAttribute('aria-controls');
      });
      if (moveFocus) {
        tab.focus();
      }
      Prism.events.emit('tabs:change', { id: tab.id, label: tab.textContent.trim() });
    }

    tabs.forEach(function (tab, index) {
      on(tab, 'click', function () {
        select(tab, false);
      });
      on(tab, 'keydown', function (event) {
        var target = null;
        switch (event.key) {
          case 'ArrowRight':
            target = tabs[(index + 1) % tabs.length];
            break;
          case 'ArrowLeft':
            target = tabs[(index - 1 + tabs.length) % tabs.length];
            break;
          case 'Home':
            target = tabs[0];
            break;
          case 'End':
            target = tabs[tabs.length - 1];
            break;
        }
        if (target) {
          event.preventDefault();
          select(target, true);
        }
      });
    });
  }

  /* ------------------------------------------------------------------ *
   * Accordion
   * ------------------------------------------------------------------ */

  function initAccordion(root) {
    var triggers = qsa('.accordion__trigger', root);

    function setExpanded(trigger, expanded) {
      var panel = document.getElementById(trigger.getAttribute('aria-controls'));
      trigger.setAttribute('aria-expanded', String(expanded));
      if (panel) {
        panel.hidden = !expanded;
      }
    }

    triggers.forEach(function (trigger, index) {
      on(trigger, 'click', function () {
        var willOpen = trigger.getAttribute('aria-expanded') !== 'true';
        if (root.getAttribute('data-accordion') === 'single') {
          triggers.forEach(function (other) {
            setExpanded(other, false);
          });
        }
        setExpanded(trigger, willOpen);
        Prism.events.emit('accordion:toggle', { index: index, open: willOpen });
      });
      on(trigger, 'keydown', function (event) {
        var next = null;
        if (event.key === 'ArrowDown') {
          next = triggers[(index + 1) % triggers.length];
        } else if (event.key === 'ArrowUp') {
          next = triggers[(index - 1 + triggers.length) % triggers.length];
        }
        if (next) {
          event.preventDefault();
          next.focus();
        }
      });
    });
  }

  /* ------------------------------------------------------------------ *
   * Copy to clipboard
   * ------------------------------------------------------------------ */

  /**
   * Copies text using the async clipboard API, falling back to a hidden
   * textarea and execCommand for older browsers and insecure origins.
   * @returns {boolean} Whether the copy appears to have worked.
   */
  function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(text).catch(function () {
        legacyCopy(text);
      });
      return true;
    }
    return legacyCopy(text);
  }

  function legacyCopy(text) {
    var area = el('textarea', { 'class': 'visually-hidden', 'aria-hidden': 'true', readonly: '' });
    var ok = false;
    area.value = text;
    document.body.appendChild(area);
    area.select();
    try {
      ok = document.execCommand('copy');
    } catch (error) {
      ok = false;
    }
    document.body.removeChild(area);
    return ok;
  }

  function initCopyButtons() {
    qsa('[data-copy]').forEach(function (button) {
      on(button, 'click', function () {
        var source = document.getElementById(button.getAttribute('data-copy'));
        var label = qs('.copy-btn__label', button);
        if (!source) {
          return;
        }
        var ok = copyText(source.textContent.replace(/\s+$/, ''));
        button.classList.toggle('is-copied', ok);
        if (label) {
          label.textContent = ok ? 'Copied' : 'Press Ctrl+C';
        }
        toast(ok ? 'Code copied to clipboard' : 'Copy failed, select the code manually');
        window.setTimeout(function () {
          button.classList.remove('is-copied');
          if (label) {
            label.textContent = 'Copy';
          }
        }, 1800);
        Prism.events.emit('copy', { target: button.getAttribute('data-copy'), ok: ok });
      });
    });
  }

  /* ------------------------------------------------------------------ *
   * Billing toggle
   * ------------------------------------------------------------------ */

  function initBilling(root) {
    var options = qsa('[data-billing-option]', root);
    var amounts = qsa('[data-price-monthly]');

    function select(mode) {
      options.forEach(function (option) {
        option.setAttribute('aria-pressed', String(option.getAttribute('data-billing-option') === mode));
      });
      amounts.forEach(function (amount) {
        var monthly = Number(amount.getAttribute('data-price-monthly'));
        var yearly = Number(amount.getAttribute('data-price-yearly'));
        var value = mode === 'yearly' ? yearly : monthly;
        amount.textContent = '$' + value;
        var period = amount.parentNode ? qs('.price-card__period', amount.parentNode) : null;
        if (period && monthly > 0) {
          period.textContent = mode === 'yearly' ? 'per seat / month, billed yearly' : 'per seat / month';
        }
      });
      Prism.storage.set('billing', mode);
      Prism.events.emit('billing:change', { mode: mode });
    }

    options.forEach(function (option) {
      on(option, 'click', function () {
        select(option.getAttribute('data-billing-option'));
      });
    });

    var saved = Prism.storage.get('billing', 'monthly');
    if (saved === 'yearly') {
      select('yearly');
    }
  }

  /* ------------------------------------------------------------------ *
   * Reveal on scroll
   * ------------------------------------------------------------------ */

  function initReveal() {
    var items = qsa('[data-reveal]');
    if (!items.length) {
      return;
    }
    if (!('IntersectionObserver' in window)) {
      return;
    }
    document.documentElement.classList.add('js-ready');
    var observer = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (entry.isIntersecting) {
          entry.target.classList.add('is-visible');
          observer.unobserve(entry.target);
        }
      });
    }, { rootMargin: '0px 0px -8% 0px', threshold: 0.05 });
    items.forEach(function (item) {
      observer.observe(item);
    });
  }

  /* ------------------------------------------------------------------ *
   * Newsletter signup (client-side validation only for the sample site)
   * ------------------------------------------------------------------ */

  var EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/;

  function initSignup(form) {
    var field = qs('input[type="email"]', form);
    var message = qs('[data-signup-message]', form.parentNode);

    on(form, 'submit', function (event) {
      event.preventDefault();
      var value = field.value.trim();
      if (!EMAIL_PATTERN.test(value)) {
        field.setAttribute('aria-invalid', 'true');
        if (message) {
          message.textContent = 'Enter a valid email address.';
        }
        field.focus();
        return;
      }
      field.removeAttribute('aria-invalid');
      field.value = '';
      if (message) {
        message.textContent = 'Thanks! Check your inbox to confirm.';
      }
      toast('Subscribed ' + value);
      Prism.events.emit('signup', { domain: value.split('@')[1] });
    });
  }

  /* ------------------------------------------------------------------ *
   * Current section highlighting in the header navigation
   * ------------------------------------------------------------------ */

  function initCurrentLinks() {
    var path = window.location.pathname.replace(/index\.html$/, '');
    qsa('.site-nav__link').forEach(function (link) {
      var target = link.getAttribute('href');
      if (target && target.charAt(0) === '/' && target.indexOf('#') === -1 && target === path) {
        link.setAttribute('aria-current', 'page');
      }
    });
  }

  function init() {
    initNavigation();
    initCopyButtons();
    initCurrentLinks();
    qsa('[data-tabs]').forEach(initTabs);
    qsa('[data-accordion]').forEach(initAccordion);
    qsa('[data-billing]').forEach(initBilling);
    qsa('[data-signup]').forEach(initSignup);
    initReveal();
    document.documentElement.setAttribute('data-components', 'ready');
    Prism.events.emit('components:ready');
  }

  Prism.ui = { toast: toast, copy: copyText };

  dom.ready(init);
})(window, document);
