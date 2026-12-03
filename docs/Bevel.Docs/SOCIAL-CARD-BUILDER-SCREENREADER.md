# Social card builder: screen reader checklist

Automated tests (Playwright + axe, `tests/Bevel.Docs.UiTests`) cover roles, names, keyboard order and color contrast. They cannot tell you how the page sounds, so run this short checklist by hand before a release that changes the builder. Use VoiceOver (macOS, Safari) and NVDA (Windows, Firefox or Chrome).

Open `/extensions/bevel-socialcards/builder/`.

1. **Landmarks and headings.** The preview, "Card settings" and "Your code" regions are announced by name. The heading list reads sensibly.
2. **Sections.** Each settings section ("Style and background", "Font", "Colors", "Type", "Spacing and layout", "Text", "Template and mapping") is announced as a disclosure with its expanded or collapsed state. Space or Enter toggles it.
3. **Controls.** Every field announces its label. Hints (for example under "Template name") are read after the label. An invalid color or template name announces "invalid entry".
4. **Presets.** Activating "Arabic (right to left)" announces the status message ("Loaded the Arabic sample and switched the font…") without moving focus.
5. **Contrast readout.** Each badge reads the full sentence ("Title contrast: 17.9:1, passes (needs 4.5:1)"). A failing value says "fails", not only a color change.
6. **Preview.** The preview frame is skipped by Tab. The "Show safe areas" checkbox announces its state.
7. **Output tabs.** The tab list is announced as "Generated files". Arrow keys move between tabs and announce "Razor, tab, 1 of 7" (or similar). The panel content is reachable with Tab, and the code block is focusable for reading.
8. **Copy and Download.** Buttons announce the file ("Copy Program.cs"). After activating Copy the status region announces "Program.cs copied."
9. **Share link.** "Copy share link" announces "Share link copied."
10. **Reset all.** Announces "Reset to the defaults." and every control returns to its default.
11. **No JavaScript.** With scripting off, the fallback code blocks are readable and the copy buttons work.

Record the date, screen reader and browser versions, and any failure in the release notes issue.
