using BevelSite.Pages;

var builder = WebApplication.CreateBuilder(args);

//#if (hasBasePath)
// Hosted under a sub-path: links and assets get this prefix.
builder.AddBevel(options => options.PathBase = "BEVEL_BASE_PATH");
//#else
builder.AddBevel();
//#endif

var app = builder.Build();

app.UseStaticFiles();

// One route, one Razor page. Add more with app.MapStatic<MyPage>("/my-page").
app.MapStatic<HomePage>("/");

app.Run();
