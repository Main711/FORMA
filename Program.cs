using System.Text.Json;
using Forma.Web.Application;
using Forma.Web.Infrastructure;
using Forma.Web.Models;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews().AddRazorRuntimeCompilation();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "forma_sid";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromDays(7);
});
builder.Services.AddAntiforgery(options => options.HeaderName = "x-csrf-token");
builder.Services.AddSingleton<JsonStore>();
builder.Services.AddSingleton<StoreService>();
builder.Services.AddSingleton<ICommandHandler<CreateOrderCommand, OrderDto>, CreateOrderHandler>();
builder.Services.AddSingleton<ICommandHandler<UpdateProductCommand, ProductDto>, UpdateProductHandler>();
builder.Services.AddSingleton<IQueryHandler<ProductListQuery, IReadOnlyList<ProductDto>>, ProductListQueryHandler>();
builder.Services.AddSingleton<IQueryHandler<OrderDetailsQuery, OrderDto>, OrderDetailsQueryHandler>();

var app = builder.Build();
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Home/Error");
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.Run();

public partial class Program { }
