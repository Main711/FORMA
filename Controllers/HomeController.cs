using Forma.Web.Application;
using Forma.Web.Infrastructure;
using Forma.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace Forma.Web.Controllers;

public sealed class HomeController(StoreService store, IQueryHandler<ProductListQuery, IReadOnlyList<ProductDto>> products) : Controller
{
    public IActionResult Index() => View(products.Handle(new(null, null), new RequestContext(store.State, null, "home")));
}
