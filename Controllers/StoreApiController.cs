using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Forma.Web.Application;
using Forma.Web.Infrastructure;
using Forma.Web.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace Forma.Web.Controllers;

[ApiController]
[AutoValidateAntiforgeryToken]
[Route("api")]
public sealed class StoreApiController(
    StoreService store,
    IAntiforgery antiforgery,
    ICommandHandler<CreateOrderCommand, OrderDto> createOrder,
    IQueryHandler<ProductListQuery, IReadOnlyList<ProductDto>> productList,
    IQueryHandler<OrderDetailsQuery, OrderDto> orderDetails,
    ICommandHandler<UpdateProductCommand, ProductDto> updateProduct) : ControllerBase
{
    private RequestContext Context => new(store.State, CurrentUser(), SessionKey);
    private string SessionKey
    {
        get
        {
            if (HttpContext.Session.GetString("guest_session") is null) HttpContext.Session.SetString("guest_session", "1");
            return HttpContext.Session.Id;
        }
    }
    private UserAccount? CurrentUser() => HttpContext.Session.GetString("user_id") is { } id ? store.State.Users.FirstOrDefault(u => u.Id == id) : null;

    [HttpGet("state")]
    public object State()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        var user = CurrentUser();
        var cart = store.State.Carts.GetValueOrDefault(user?.Id ?? SessionKey) ?? [];
        return new
        {
            csrf = tokens.RequestToken,
            user = Public(user),
            products = productList.Handle(new(null, null), Context).Select(p => p with { Liked = user is not null && store.State.Products.First(x => x.Id == p.Id).LikedBy.Contains(user.Id), LikedBy = store.State.Products.First(x => x.Id == p.Id).LikedBy }).ToList(),
            categories = store.State.Products.Select(p => p.Category).Distinct().ToList(),
            cart = cart.Select(x =>
            {
                var product = store.State.Products.First(p => p.Id == x.ProductId);
                var dto = StoreService.ToDto(product);
                return new CartItemDto(dto.Id, dto.Name, dto.Brand, dto.Category, dto.Price, dto.CurrentPrice, dto.Stock, dto.Image, dto.Color, dto.Rating, dto.ReviewCount, dto.Description, dto.Specs, x.Quantity, dto.Liked, dto.LikedBy);
            }).ToList(),
            orders = store.State.Orders.Where(o => user is not null && (user.Role is "admin" or "moderator" || o.UserId == user.Id)).Select(StoreService.ToDto).ToList(),
            users = user?.Role == "admin" ? store.State.Users.Select(Public).ToList() : new List<object?>(),
            notifications = user is null ? new List<Notification>() : store.State.Notifications.Where(n => n.UserId == user.Id).Take(30).ToList(),
            messages = new List<ChatMessage>(),
            waitlist = user is null ? new List<string>() : store.State.Waitlist.Where(w => w.UserId == user.Id).Select(w => w.ProductId).ToList()
        };
    }

    [HttpPost("auth/login")]
    public IActionResult Login(LoginRequest request)
    {
        var user = store.State.Users.FirstOrDefault(x => x.Email == request.Email.Trim().ToLowerInvariant() && Passwords.Verify(request.Password, x.PasswordHash));
        if (user is null) return Unauthorized(new { error = "Проверьте почту и пароль" });
        var guestKey = SessionKey;
        store.Atomic(() =>
        {
            var guestCart = store.State.Carts.GetValueOrDefault(guestKey) ?? [];
            var accountCart = store.State.Carts.GetValueOrDefault(user.Id) ?? (store.State.Carts[user.Id] = []);
            foreach (var guestLine in guestCart)
            {
                var existing = accountCart.FirstOrDefault(x => x.ProductId == guestLine.ProductId);
                if (existing is null) accountCart.Add(new CartLine { ProductId = guestLine.ProductId, Quantity = guestLine.Quantity });
                else existing.Quantity = Math.Min(store.State.Products.First(p => p.Id == existing.ProductId).Stock, existing.Quantity + guestLine.Quantity);
            }
            store.State.Carts.Remove(guestKey);
            if (Passwords.NeedsUpgrade(user.PasswordHash)) user.PasswordHash = Passwords.Hash(request.Password);
            return true;
        });
        HttpContext.Session.SetString("user_id", user.Id);
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { user = Public(user), csrf = tokens.RequestToken });
    }

    [HttpPost("auth/register")]
    public IActionResult Register(RegisterRequest request)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (store.State.Users.Any(x => x.Email == request.Email.ToLowerInvariant())) return Conflict(new { error = "Аккаунт с такой почтой уже существует" });
        var user = new UserAccount { Name = request.Name.Trim(), Email = request.Email.ToLowerInvariant(), Phone = request.Phone.Trim(), PasswordHash = Passwords.Hash(request.Password) };
        store.Atomic(() => { store.State.Users.Add(user); return true; });
        HttpContext.Session.SetString("user_id", user.Id);
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Created("api/store/auth/login", new { user = Public(user), csrf = tokens.RequestToken });
    }

    [HttpPost("auth/logout")]
    public IActionResult Logout() { HttpContext.Session.Clear(); var tokens = antiforgery.GetAndStoreTokens(HttpContext); return Ok(new { ok = true, csrf = tokens.RequestToken }); }

    [HttpPost("auth/forgot")]
    public IActionResult Forgot(PasswordForgotRequest request)
    {
        var user = store.State.Users.FirstOrDefault(item => item.Email == request.Email.Trim().ToLowerInvariant());
        if (user is null) return Ok(new { message = "Если аккаунт существует, код восстановления создан." });
        var code = Random.Shared.Next(100000, 999999).ToString();
        store.Atomic(() =>
        {
            store.State.PasswordResets.RemoveAll(item => item.Email == user.Email && !item.Used);
            store.State.PasswordResets.Add(new PasswordResetRequest { UserId = user.Id, Email = user.Email, CodeHash = Passwords.Hash(code), ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10) });
            return true;
        });
        return Ok(new { message = "Код восстановления создан.", recoveryCode = code });
    }

    [HttpPost("auth/reset")]
    public IActionResult Reset(PasswordResetRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Code) || request.Password.Length < 8) return BadRequest(new { error = "Проверьте почту, код и пароль" });
        var reset = store.State.PasswordResets.LastOrDefault(item => item.Email == request.Email.Trim().ToLowerInvariant() && !item.Used && item.ExpiresAt > DateTimeOffset.UtcNow);
        if (reset is null || !Passwords.Verify(request.Code.Trim(), reset.CodeHash)) return BadRequest(new { error = "Код недействителен или просрочен" });
        store.Atomic(() => { store.State.Users.First(item => item.Id == reset.UserId).PasswordHash = Passwords.Hash(request.Password); reset.Used = true; return true; });
        return Ok(new { ok = true });
    }

    [HttpGet("chat")]
    public IActionResult Chat([FromQuery] string room = "general")
    {
        var user = CurrentUser();
        if (user is null) return Unauthorized(new { error = "Войдите в аккаунт" });
        if (room != "general" && !room.StartsWith("order:", StringComparison.Ordinal)) return BadRequest(new { error = "Недопустимая комната" });
        if (room.StartsWith("order:", StringComparison.Ordinal))
        {
            var orderId = room[6..];
            var order = store.State.Orders.FirstOrDefault(item => item.Id == orderId);
            if (order is null || (order.UserId != user.Id && user.Role != "admin")) return StatusCode(StatusCodes.Status403Forbidden);
        }
        return Ok(store.State.Messages.Where(m => m.RoomId == room).TakeLast(100).ToList());
    }

    [HttpPost("chat")]
    public IActionResult AddChat(ChatRequest request)
    {
        var user = CurrentUser();
        if (user is null) return Unauthorized(new { error = "Войдите в аккаунт" });
        if (request.RoomId != "general" && !request.RoomId.StartsWith("order:", StringComparison.Ordinal)) return BadRequest(new { error = "Недопустимая комната" });
        if (request.RoomId.StartsWith("order:", StringComparison.Ordinal))
        {
            var order = store.State.Orders.FirstOrDefault(item => item.Id == request.RoomId[6..]);
            if (order is null || (order.UserId != user.Id && user.Role != "admin")) return StatusCode(StatusCodes.Status403Forbidden);
        }
        if (string.IsNullOrWhiteSpace(request.Text)) return BadRequest(new { error = "Напишите сообщение" });
        var message = new ChatMessage { RoomId = request.RoomId?.Trim() is { Length: > 0 } room ? room : "general", UserId = user.Id, Name = user.Name, Role = user.Role, Text = request.Text.Trim() };
        store.Atomic(() => { store.State.Messages.Add(message); return true; });
        return Created("api/store/chat", new { message });
    }

    [HttpPatch("notifications/{id}")]
    public IActionResult ReadNotification(string id)
    {
        var user = CurrentUser();
        var notification = store.State.Notifications.FirstOrDefault(n => n.Id == id && n.UserId == user?.Id);
        if (notification is null) return NotFound();
        store.Atomic(() => { notification.Read = true; return true; });
        return Ok(new { ok = true });
    }
    [HttpGet("products")]
    public object Products([FromQuery] string? search, [FromQuery] string? category)
    {
        var user = CurrentUser();
        return productList.Handle(new(search, category), Context).Select(p => p with { Liked = user is not null && store.State.Products.First(x => x.Id == p.Id).LikedBy.Contains(user.Id), LikedBy = store.State.Products.First(x => x.Id == p.Id).LikedBy }).ToList();
    }

    [HttpPost("cart")]
    public IActionResult AddCart(AddCartRequest request)
    {
        var product = store.State.Products.FirstOrDefault(p => p.Id == request.ProductId);
        if (product is null || request.Quantity < 1 || request.Quantity > product.Stock) return Conflict(new { error = "Товар закончился или указанное количество недоступно" });
        var key = CurrentUser()?.Id ?? SessionKey;
        store.Atomic(() =>
        {
            var cart = store.State.Carts.GetValueOrDefault(key) ?? (store.State.Carts[key] = []);
            var line = cart.FirstOrDefault(x => x.ProductId == product.Id);
            if (line is null) cart.Add(new() { ProductId = product.Id, Quantity = request.Quantity });
            else line.Quantity = Math.Min(product.Stock, line.Quantity + request.Quantity);
            return true;
        });
        return Ok(new { ok = true });
    }

    [HttpPatch("cart/{id}")]
    public IActionResult UpdateCart(string id, UpdateCartRequest request)
    {
        var key = CurrentUser()?.Id ?? SessionKey;
        var outcome = store.Atomic(() =>
        {
            var cart = store.State.Carts.GetValueOrDefault(key);
            var line = cart?.FirstOrDefault(x => x.ProductId == id);
            if (line is null) return "missing";
            if (request.Quantity <= 0)
            {
                cart!.Remove(line);
                return "ok";
            }
            var product = store.State.Products.FirstOrDefault(x => x.Id == id);
            if (product is null || request.Quantity > product.Stock) return "outofstock";
            line.Quantity = request.Quantity;
            return "ok";
        });
        return outcome switch
        {
            "missing" => NotFound(new { error = "Товар отсутствует в корзине" }),
            "outofstock" => Conflict(new { error = "Недостаточно товара на складе" }),
            _ => Ok(new { ok = true })
        };
    }

    [HttpPost("orders")]
    public IActionResult CreateOrder(CreateOrderRequest request)
    {
        try { return Created("api/store/orders", new { order = createOrder.Handle(new(request.Name, request.Phone, request.Address, request.Payment, request.Comment), Context) }); }
        catch (Exception ex) when (ex is InvalidOperationException) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("orders/{id}")]
    public IActionResult Order(string id) { try { return Ok(orderDetails.Handle(new(id), Context)); } catch (UnauthorizedAccessException) { return StatusCode(StatusCodes.Status403Forbidden); } catch (KeyNotFoundException ex) { return NotFound(new { error = ex.Message }); } }

    [HttpPatch("orders/{id}")]
    public IActionResult UpdateOrder(string id, [FromBody] UpdateOrderRequest request)
    {
        if (CurrentUser()?.Role != "admin") return StatusCode(StatusCodes.Status403Forbidden, new { error = "Недостаточно прав" });
        string[] statuses = ["Принят", "Собирается", "Передан курьеру", "Доставлен", "Отменён"];
        if (request.Status is not null && !statuses.Contains(request.Status)) return BadRequest(new { error = "Выберите допустимый статус заказа" });
        var address = request.Address?.Trim();
        if (address is not null && (address.Length < 8 || address.Length > 240)) return BadRequest(new { error = "Адрес должен содержать от 8 до 240 символов" });
        if (!store.State.Orders.Any(o => o.Id == id)) return NotFound(new { error = "Заказ не найден" });
        var result = store.Atomic(() =>
        {
            var order = store.State.Orders.First(o => o.Id == id);
            if (request.Status is not null && request.Status != order.Status)
            {
                order.Status = request.Status;
                if (order.UserId is not null) store.State.Notifications.Insert(0, new Notification { UserId = order.UserId, Title = "Статус заказа изменён", Text = $"{order.Id}: {order.Status}", OrderId = order.Id });
            }
            if (address is not null) order.Address = address;
            return StoreService.ToDto(order);
        });
        return Ok(new { order = result });
    }

    [HttpDelete("orders/{id}")]
    public IActionResult DeleteOrder(string id)
    {
        if (CurrentUser()?.Role != "admin") return StatusCode(StatusCodes.Status403Forbidden, new { error = "Недостаточно прав" });
        if (!store.State.Orders.Any(o => o.Id == id)) return NotFound(new { error = "Заказ не найден" });
        store.Atomic(() => { store.State.Orders.RemoveAll(o => o.Id == id); return true; });
        return Ok(new { ok = true });
    }

    [HttpPost("reviews")]
    public IActionResult Review(ReviewRequest request)
    {
        var user = CurrentUser(); if (user is null) return Unauthorized(new { error = "Войдите в аккаунт" });
        var product = store.State.Products.FirstOrDefault(p => p.Id == request.ProductId); if (product is null) return NotFound();
        store.Atomic(() =>
        {
            var previousCount = product.ReviewCount;
            product.Reviews.Insert(0, new Review { Author = user.Name, Rating = request.Rating, Text = request.Text.Trim(), Date = DateTime.Now.ToString("d MMMM", System.Globalization.CultureInfo.CurrentCulture) });
            product.ReviewCount = previousCount + 1;
            product.Rating = Math.Round(((product.Rating * previousCount) + request.Rating) / product.ReviewCount, 1, MidpointRounding.AwayFromZero);
            return true;
        });
        return Created("api/store/reviews", new { ok = true });
    }

    [HttpPost("reviews/{id}/reply")]
    public IActionResult ReplyToReview(string id, ReviewReplyRequest request)
    {
        if (CurrentUser()?.Role is not ("moderator" or "admin")) return StatusCode(StatusCodes.Status403Forbidden, new { error = "Недостаточно прав" });
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var product = store.State.Products.FirstOrDefault(p => p.Reviews.Any(review => review.Id == id));
        var review = product?.Reviews.First(review => review.Id == id);
        if (review is null) return NotFound(new { error = "Отзыв не найден" });
        store.Atomic(() => { review.Reply = request.Reply.Trim(); return true; });
        return Ok(new { ok = true });
    }

    [HttpPost("products/{id}/like")]
    public IActionResult Like(string id) => ToggleProduct(id, false);

    [HttpPost("products/{id}/save")]
    public IActionResult SaveProduct(string id) => ToggleProduct(id, true);

    [HttpPost("products/{id}/waitlist")]
    public IActionResult Waitlist(string id, Dictionary<string, string> body)
    {
        var product = store.State.Products.FirstOrDefault(p => p.Id == id); if (product is null) return NotFound();
        if (!body.TryGetValue("email", out var email) || !new EmailAddressAttribute().IsValid(email)) return BadRequest(new { error = "Укажите электронную почту" });
        if (store.State.Waitlist.Any(entry => entry.ProductId == id && entry.Email.Equals(email.Trim(), StringComparison.OrdinalIgnoreCase))) return Conflict(new { error = "Вы уже подписаны на поступление этого товара" });
        store.Atomic(() => { store.State.Waitlist.Add(new WaitlistEntry { ProductId = id, Email = email.Trim(), UserId = CurrentUser()?.Id }); return true; });
        return Created("/api/products/" + id + "/waitlist", new { ok = true });
    }

    private IActionResult ToggleProduct(string id, bool save)
    {
        var user = CurrentUser(); if (user is null) return Unauthorized(new { error = "Войдите в аккаунт" });
        var product = store.State.Products.FirstOrDefault(p => p.Id == id); if (product is null) return NotFound();
        store.Atomic(() =>
        {
            var list = save ? user.SavedProductIds : product.LikedBy;
            var value = save ? id : user.Id;
            if (list.Contains(value)) list.Remove(value); else list.Add(value);
            return true;
        });
        return Ok(new { ok = true });
    }

    [HttpGet("users")]
    public IActionResult Users() => CurrentUser()?.Role == "admin" ? Ok(store.State.Users.Select(Public)) : StatusCode(StatusCodes.Status403Forbidden);

    [HttpPatch("users/{id}/role")]
    public IActionResult Role(string id, Dictionary<string, string> body)
    {
        if (CurrentUser()?.Role != "admin") return StatusCode(StatusCodes.Status403Forbidden);
        if (!body.TryGetValue("role", out var role) || !new[] { "customer", "moderator", "admin" }.Contains(role)) return BadRequest();
        var user = store.State.Users.FirstOrDefault(u => u.Id == id); if (user is null) return NotFound();
        if (user.Role == "admin" && role != "admin" && store.State.Users.Count(u => u.Role == "admin") <= 1) return BadRequest(new { error = "Нельзя снять роль последнего администратора" });
        store.Atomic(() => { user.Role = role; return true; });
        return Ok(new { user = Public(user) });
    }

    [HttpPost("admin/products/{id}")]
    public IActionResult UpdateProduct(string id, Dictionary<string, JsonElement> body)
    {
        if (CurrentUser()?.Role != "admin") return StatusCode(StatusCodes.Status403Forbidden);
        var patch = body.ToDictionary(x => x.Key, x => (object?)JsonToValue(x.Value));
        try { return Ok(new { product = updateProduct.Handle(new(id, patch), Context) }); }
        catch (Exception ex) { return BadRequest(new { error = ex.Message }); }
    }

    private static object? JsonToValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt32(out var integer) => integer,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };

    private static object? Public(UserAccount? user) => user is null ? null : new { user.Id, user.Name, user.Email, user.Phone, user.Role, user.SavedProductIds };
}

