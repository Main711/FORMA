using Forma.Web.Infrastructure;
using Forma.Web.Models;

namespace Forma.Web.Application;

public interface ICommandHandler<in TCommand, TResult> { TResult Handle(TCommand command, RequestContext context); }
public interface IQueryHandler<in TQuery, TResult> { TResult Handle(TQuery query, RequestContext context); }
public sealed record RequestContext(StoreState State, UserAccount? User, string SessionKey);

public sealed record CreateOrderCommand(string Name, string Phone, string Address, string Payment, string Comment);
public sealed record UpdateProductCommand(string ProductId, Dictionary<string, object?> Patch);
public sealed record ProductListQuery(string? Search, string? Category);
public sealed record OrderDetailsQuery(string OrderId);

public sealed class StoreService(JsonStore jsonStore)
{
    public StoreState State => jsonStore.Load();
    public void Save() => jsonStore.Save(State);
    public T Atomic<T>(Func<T> action) => jsonStore.Atomic(State, action);
    public static ProductDto ToDto(Product p) => new(p.Id, p.Name, p.Brand, p.Category, p.Price, p.CurrentPrice, p.Stock, p.Image, p.Color, p.Rating, p.ReviewCount, p.Description, p.Specs, false, p.LikedBy, p.Reviews, p.ProductType);
    public static OrderDto ToDto(Order o) => new(o.Id, o.UserId, o.CustomerName, o.Phone, o.Address, o.Payment, o.Comment, o.Status, o.Items, o.Total, o.CreatedAt);
}

public sealed class CreateOrderHandler(StoreService store) : ICommandHandler<CreateOrderCommand, OrderDto>
{
    public OrderDto Handle(CreateOrderCommand command, RequestContext context)
    {
        if (string.IsNullOrWhiteSpace(command.Name) || command.Phone.Count(char.IsDigit) < 10 || command.Address.Trim().Length < 8) throw new InvalidOperationException("Заполните имя, телефон и адрес доставки");
        var key = context.User?.Id ?? context.SessionKey;
        var cart = context.State.Carts.GetValueOrDefault(key) ?? [];
        if (cart.Count == 0) throw new InvalidOperationException("Корзина пуста");
        return store.Atomic(() =>
        {
            var lines = new List<OrderLine>();
            foreach (var line in cart)
            {
                var product = context.State.Products.FirstOrDefault(p => p.Id == line.ProductId) ?? throw new InvalidOperationException("Товар не найден");
                if (product.Stock < line.Quantity) throw new InvalidOperationException($"Недостаточно товара «{product.Name}»");
                lines.Add(new OrderLine { ProductId = product.Id, Name = product.Name, Image = product.Image, Quantity = line.Quantity, UnitPrice = product.CurrentPrice });
            }
            var order = new Order { UserId = context.User?.Id, CustomerName = command.Name.Trim(), Phone = command.Phone.Trim(), Address = command.Address.Trim(), Payment = command.Payment == "cash" ? "cash" : "card", Comment = command.Comment.Trim(), Items = lines, Total = lines.Sum(x => x.UnitPrice * x.Quantity) };
            foreach (var line in cart) context.State.Products.First(p => p.Id == line.ProductId).Stock -= line.Quantity;
            context.State.Orders.Insert(0, order);
            context.State.Carts[key] = [];
            if (context.User is not null) context.State.Notifications.Insert(0, new Notification { UserId = context.User.Id, Title = "Заказ принят", Text = $"Заказ {order.Id} передан в обработку", OrderId = order.Id });
            return StoreService.ToDto(order);
        });
    }
}

public sealed class UpdateProductHandler(StoreService store) : ICommandHandler<UpdateProductCommand, ProductDto>
{
    public ProductDto Handle(UpdateProductCommand command, RequestContext context)
    {
        if (context.User?.Role != "admin") throw new UnauthorizedAccessException("Недостаточно прав");
        return store.Atomic(() =>
        {
            var product = context.State.Products.FirstOrDefault(p => p.Id == command.ProductId) ?? throw new KeyNotFoundException("Товар не найден");
            var previousStock = product.Stock;
            if (command.Patch.TryGetValue("price", out var price) && price is not null) product.Price = Convert.ToInt32(price);
            if (command.Patch.TryGetValue("stock", out var stock) && stock is not null) product.Stock = Convert.ToInt32(stock);
            if (command.Patch.TryGetValue("name", out var name) && name is string n) product.Name = n.Trim();
            if (product.Stock > 0 && previousStock == 0)
            {
                foreach (var entry in context.State.Waitlist.Where(item => item.ProductId == product.Id).ToList())
                {
                    if (entry.UserId is { } userId) context.State.Notifications.Insert(0, new Notification { UserId = userId, Title = "Товар снова в наличии", Text = $"«{product.Name}» снова доступен", OrderId = null });
                    context.State.Waitlist.Remove(entry);
                }
            }
            return StoreService.ToDto(product);
        });
    }
}

public sealed class ProductListQueryHandler : IQueryHandler<ProductListQuery, IReadOnlyList<ProductDto>>
{
    public IReadOnlyList<ProductDto> Handle(ProductListQuery query, RequestContext context)
    {
        var search = query.Search?.Trim() ?? "";
        return context.State.Products.Where(p => (string.IsNullOrEmpty(query.Category) || p.Category == query.Category) && (string.IsNullOrEmpty(search) || new[] { p.Name, p.Brand, p.Category, p.Color, p.Description }.Concat(p.Specs.SelectMany(spec => new[] { spec.Key, spec.Value })).Any(value => value?.Contains(search, StringComparison.CurrentCultureIgnoreCase) == true))).Select(StoreService.ToDto).ToList();
    }
}

public sealed class OrderDetailsQueryHandler : IQueryHandler<OrderDetailsQuery, OrderDto>
{
    public OrderDto Handle(OrderDetailsQuery query, RequestContext context)
    {
        var order = context.State.Orders.FirstOrDefault(x => x.Id == query.OrderId) ?? throw new KeyNotFoundException("Заказ не найден");
        if ((context.User is null || order.UserId != context.User.Id) && context.User?.Role is not ("admin" or "moderator")) throw new UnauthorizedAccessException("Недостаточно прав");
        return StoreService.ToDto(order);
    }
}
