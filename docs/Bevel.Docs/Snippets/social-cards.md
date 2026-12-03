<!-- Shared pieces for the Bevel.SocialCards docs. Included with: <<< @/docs/Bevel.Docs/Snippets/social-cards.md#plain-css render -->

<!-- #region plain-css -->
> [!IMPORTANT]
> **Why plain CSS, not `.razor.css`.** A scoped `.razor.css` file is compiled into your app's `{App}.styles.css` bundle and only applies through generated `b-xxxx` attributes when a page links that bundle. A card is a standalone HTML document drawn by the engine, and it never loads the bundle, so scoped CSS leaves the card unstyled. Use a plain `.css` file and register it with `Stylesheets`. The builder writes one for you.
<!-- #endregion plain-css -->
