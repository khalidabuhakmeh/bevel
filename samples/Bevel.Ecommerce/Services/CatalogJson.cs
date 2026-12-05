namespace Bevel.Ecommerce.Services;

/// <summary>
///     The one document the cart trusts for prices and availability. Built from the same <c>Product</c> Markdown that
///     renders the pages, so the cart can never disagree with the product page. The browser stores only SKU + quantity.
/// </summary>
public static class CatalogJson
{
    #region catalog-build
    public static object Build(ISiteData data, ISiteLinks links) => new
    {
        schema = 1,
        currency = CartRules.Currency,
        locale = CartRules.Locale,
        maxQuantity = CartRules.MaxQuantity,
        maxLines = CartRules.MaxLines,
        shipping = new
        {
            name = data.Shipping.Name,
            flatRateCents = data.Shipping.FlatRateCents,
            freeOverCents = data.Shipping.FreeOverCents,
            notice = data.Shipping.Notice
        },
        products = data.Products.Select(p => new
        {
            sku = p.Sku,
            slug = p.Slug,
            title = p.Title,
            priceCents = p.PriceCents,
            available = p.Available,
            category = p.Category.Title,
            size = p.Size,
            url = links.To(p)
        })
    };
    #endregion catalog-build
}
