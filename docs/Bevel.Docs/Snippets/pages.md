<!-- Shared pieces for the Pages docs. Included with: <<< @/docs/Bevel.Docs/Snippets/pages.md#generic-in-attribute render -->

<!-- #region generic-in-attribute -->
> [!WARNING]
> A generic call in an HTML attribute needs parentheses, or Razor fails with CS8974. Write `href="@(Links.To<HomePage>())"`, not `href="@Links.To<HomePage>()"`. See <xref:pages/links#fix-error-cs8974>.
<!-- #endregion generic-in-attribute -->
