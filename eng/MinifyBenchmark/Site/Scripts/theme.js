/**
 * Prism core + theme module.
 *
 * Defines the shared `window.Prism` namespace (DOM helpers, a tiny event bus,
 * safe storage) and implements the light / dark / system theme switcher.
 * This file must load first: every other module reads from `Prism`.
 */
(function (window, document) {
  'use strict';

  var Prism = window.Prism = window.Prism || {};

  /* ------------------------------------------------------------------ *
   * DOM helpers
   * ------------------------------------------------------------------ */

  /**
   * Finds the first element matching a selector.
   * @param {string} selector CSS selector.
   * @param {ParentNode} [root] Search root, defaults to the document.
   * @returns {Element|null}
   */
  function qs(selector, root) {
    return (root || document).querySelector(selector);
  }

  /**
   * Finds all elements matching a selector and returns a real array.
   * @param {string} selector CSS selector.
   * @param {ParentNode} [root] Search root, defaults to the document.
   * @returns {Element[]}
   */
  function qsa(selector, root) {
    return Array.prototype.slice.call((root || document).querySelectorAll(selector));
  }

  /**
   * Adds an event listener and returns a function that removes it again.
   * @param {EventTarget} target Element, document or window.
   * @param {string} type Event name.
   * @param {Function} handler Listener.
   * @param {Object|boolean} [options] addEventListener options.
   * @returns {Function} Unsubscribe function.
   */
  function on(target, type, handler, options) {
    target.addEventListener(type, handler, options || false);
    return function off() {
      target.removeEventListener(type, handler, options || false);
    };
  }

  /**
   * Runs a callback once the DOM is parsed (immediately if it already is).
   * @param {Function} callback Function to run.
   */
  function ready(callback) {
    if (document.readyState === 'loading') {
      document.addEventListener('DOMContentLoaded', callback);
    } else {
      callback();
    }
  }

  /**
   * Creates an element with attributes and children in one call.
   * @param {string} tag Tag name.
   * @param {Object} [attrs] Attributes; `text` sets textContent, `class` sets className.
   * @param {Array} [children] Child nodes or strings.
   * @returns {HTMLElement}
   */
  function el(tag, attrs, children) {
    var node = document.createElement(tag);
    var key;
    attrs = attrs || {};
    for (key in attrs) {
      if (!Object.prototype.hasOwnProperty.call(attrs, key)) {
        continue;
      }
      if (key === 'text') {
        node.textContent = attrs[key];
      } else if (key === 'class') {
        node.className = attrs[key];
      } else {
        node.setAttribute(key, attrs[key]);
      }
    }
    (children || []).forEach(function (child) {
      node.appendChild(typeof child === 'string' ? document.createTextNode(child) : child);
    });
    return node;
  }

  /**
   * Debounces a function so it only runs after `wait` ms without new calls.
   * @param {Function} fn Function to debounce.
   * @param {number} wait Delay in milliseconds.
   * @returns {Function}
   */
  function debounce(fn, wait) {
    var timer = null;
    return function debounced() {
      var context = this;
      var args = arguments;
      window.clearTimeout(timer);
      timer = window.setTimeout(function () {
        fn.apply(context, args);
      }, wait);
    };
  }

  /* ------------------------------------------------------------------ *
   * Storage that never throws (private mode, blocked cookies...)
   * ------------------------------------------------------------------ */

  var storage = {
    get: function (key, fallback) {
      try {
        var value = window.localStorage.getItem(key);
        return value === null ? fallback : value;
      } catch (error) {
        return fallback;
      }
    },
    set: function (key, value) {
      try {
        window.localStorage.setItem(key, value);
        return true;
      } catch (error) {
        return false;
      }
    },
    remove: function (key) {
      try {
        window.localStorage.removeItem(key);
      } catch (error) {
        /* Nothing useful to do: the preference simply is not persisted. */
      }
    }
  };

  /* ------------------------------------------------------------------ *
   * Event bus: modules talk to each other without importing each other
   * ------------------------------------------------------------------ */

  var listeners = {};

  var events = {
    /**
     * Subscribes to a named event.
     * @returns {Function} Unsubscribe function.
     */
    on: function (name, handler) {
      (listeners[name] = listeners[name] || []).push(handler);
      return function off() {
        var list = listeners[name] || [];
        var index = list.indexOf(handler);
        if (index !== -1) {
          list.splice(index, 1);
        }
      };
    },
    /** Publishes an event to every subscriber, isolating handler failures. */
    emit: function (name, payload) {
      (listeners[name] || []).slice().forEach(function (handler) {
        try {
          handler(payload);
        } catch (error) {
          window.setTimeout(function () {
            throw error;
          }, 0);
        }
      });
    }
  };

  Prism.dom = { qs: qs, qsa: qsa, on: on, ready: ready, el: el, debounce: debounce };
  Prism.storage = storage;
  Prism.events = events;

  /* ------------------------------------------------------------------ *
   * Theme switcher
   * ------------------------------------------------------------------ */

  var STORAGE_KEY = 'theme';
  var THEMES = ['light', 'dark'];
  var root = document.documentElement;
  var media = window.matchMedia ? window.matchMedia('(prefers-color-scheme: dark)') : null;

  /**
   * The theme the user explicitly picked, or null when following the OS.
   * @returns {string|null}
   */
  function getStoredTheme() {
    var stored = storage.get(STORAGE_KEY, null);
    return THEMES.indexOf(stored) === -1 ? null : stored;
  }

  /**
   * The theme currently on screen, regardless of how it was chosen.
   * @returns {string} 'light' or 'dark'
   */
  function getEffectiveTheme() {
    var explicit = root.getAttribute('data-theme');
    if (THEMES.indexOf(explicit) !== -1) {
      return explicit;
    }
    return media && media.matches ? 'dark' : 'light';
  }

  /**
   * Applies a theme to the document and keeps the toggle buttons in sync.
   * @param {string|null} theme 'light', 'dark' or null to follow the OS.
   * @param {boolean} [persist] Whether to remember the choice.
   */
  function applyTheme(theme, persist) {
    if (theme === null) {
      root.removeAttribute('data-theme');
      if (persist) {
        storage.remove(STORAGE_KEY);
      }
    } else {
      root.setAttribute('data-theme', theme);
      if (persist) {
        storage.set(STORAGE_KEY, theme);
      }
    }
    syncToggles();
    events.emit('theme:change', { theme: getEffectiveTheme(), explicit: theme !== null });
  }

  /** Updates aria attributes and labels on every theme toggle button. */
  function syncToggles() {
    var effective = getEffectiveTheme();
    var next = effective === 'dark' ? 'light' : 'dark';
    qsa('[data-theme-toggle]').forEach(function (button) {
      button.setAttribute('aria-pressed', String(effective === 'dark'));
      button.setAttribute('aria-label', 'Switch to ' + next + ' theme');
      button.setAttribute('title', 'Switch to ' + next + ' theme');
    });
  }

  /** Flips between light and dark and remembers the choice. */
  function toggleTheme() {
    applyTheme(getEffectiveTheme() === 'dark' ? 'light' : 'dark', true);
  }

  /**
   * Briefly disables transitions while the theme changes so every surface
   * flips at the same moment instead of fading at different speeds.
   */
  function withoutTransitions(callback) {
    var style = el('style', { text: '*,*::before,*::after{transition:none!important}' });
    document.head.appendChild(style);
    callback();
    /* Force a style recalculation before the override is removed. */
    window.getComputedStyle(document.body).opacity;
    window.setTimeout(function () {
      document.head.removeChild(style);
    }, 0);
  }

  function initTheme() {
    var stored = getStoredTheme();
    if (stored) {
      root.setAttribute('data-theme', stored);
    }
    syncToggles();

    qsa('[data-theme-toggle]').forEach(function (button) {
      on(button, 'click', function () {
        withoutTransitions(toggleTheme);
      });
    });

    /* Follow OS changes live while the user has not made an explicit choice. */
    if (media) {
      var handleChange = function () {
        if (!getStoredTheme()) {
          withoutTransitions(function () {
            applyTheme(null, false);
          });
        }
      };
      if (media.addEventListener) {
        media.addEventListener('change', handleChange);
      } else if (media.addListener) {
        media.addListener(handleChange);
      }
    }

    /* Keep several open tabs consistent. */
    on(window, 'storage', function (event) {
      if (event.key === STORAGE_KEY) {
        applyTheme(getStoredTheme(), false);
      }
    });

    /* Keyboard shortcut: press "t" outside of form fields. */
    on(document, 'keydown', function (event) {
      var target = event.target;
      var tag = target && target.tagName ? target.tagName.toLowerCase() : '';
      var typing = tag === 'input' || tag === 'textarea' || tag === 'select' || (target && target.isContentEditable);
      if (typing || event.metaKey || event.ctrlKey || event.altKey) {
        return;
      }
      if (event.key === 't' || event.key === 'T') {
        withoutTransitions(toggleTheme);
      }
    });
  }

  Prism.theme = {
    get: getEffectiveTheme,
    set: function (theme) {
      applyTheme(THEMES.indexOf(theme) === -1 ? null : theme, true);
    },
    toggle: toggleTheme
  };

  ready(initTheme);
})(window, document);
