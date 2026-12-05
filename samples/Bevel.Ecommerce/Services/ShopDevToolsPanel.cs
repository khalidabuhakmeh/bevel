using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Ecommerce.Services;

/// <summary>
///     A custom Bevel dev-tools panel (Development only): every product, its price in cents, its availability, and
///     whether the data would pass the cart's rules. Bevel's own panels (Build, Data, Routes...) appear beside it.
/// </summary>
#region dev-panel
public sealed class ShopDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "shop.catalog";
    public string Title => "Catalog";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Products
            .Select(p => (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Mono(p.Sku),
                DevToolsCell.Plain(p.Title),
                DevToolsCell.Plain(Money.Format(p.PriceCents)),
                DevToolsCell.Badge(p.Available ? "in stock" : "sold out",
                    p.Available ? DevToolsTone.Success : DevToolsTone.Warning)
            ])
            .ToList();
        var table = new DevToolsTableBlock(["SKU", "Product", "Price", "Availability"], rows, "Products (from Markdown)");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Products.Count} products, {data.Products.Count(p => !p.Available)} sold out", table));
    }
}
#endregion dev-panel
