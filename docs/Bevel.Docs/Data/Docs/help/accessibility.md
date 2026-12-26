---
title: Accessibility statement
description: Accessibility standards, testing practices, keyboard navigation support, and how to report barriers on getbevel.dev.
order: 99
nav: false
---

Bevel aims to make its documentation accessible and easy to read for everyone.

## Conformance target

This site targets conformance with the Web Content Accessibility Guidelines (WCAG) 2.2 Level AA.

## Accessibility features

Pages across `getbevel.dev` include the following built-in support:

- **Semantic structure:** Landmark regions (`header`, `nav`, `main`, and `footer`), a single main heading per page, and logical heading order.
- **Keyboard navigation:** A skip-to-content link at the top of every page, keyboard-operable navigation menus, tabs, search, and visible focus indicators.
- **Visual design:** High-contrast Light and Dark themes targeting at least a 4.5:1 text contrast ratio, plus support for your operating system's `prefers-reduced-motion` setting.
- **Alternative text:** Descriptive `alt` attributes on documentation screenshots and diagrams, and empty `alt` text on decorative icons.

## Testing

Every change to the documentation site runs automated axe-core accessibility checks in Playwright Chromium across both Light and Dark color schemes (`Bevel.Docs.UiTests`). Interactive tools such as the Social Card Builder also include dedicated screen-reader and keyboard testing.

## Reporting issues

If you run into an accessibility barrier on `getbevel.dev`, please [open an issue on GitHub](https://github.com/khalidabuhakmeh/bevel/issues/new). Include the page URL, the browser you are using, and any assistive technology involved so the problem can be reproduced and fixed.
