using System.ComponentModel.DataAnnotations;

namespace Forma.Web.Models;

public sealed class StoreState
{
    public List<UserAccount> Users { get; set; } = [];
    public List<Product> Products { get; set; } = [];
    public List<Order> Orders { get; set; } = [];
    public Dictionary<string, List<CartLine>> Carts { get; set; } = [];
    public List<ChatMessage> Messages { get; set; } = [];
    public List<Notification> Notifications { get; set; } = [];
    public List<WaitlistEntry> Waitlist { get; set; } = [];
    public List<PasswordResetRequest> PasswordResets { get; set; } = [];
}

public sealed class UserAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "customer";
    public List<string> SavedProductIds { get; set; } = [];
}

public sealed class Product
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Brand { get; set; } = "";
    public string Category { get; set; } = "";
    public string ProductType { get; set; } = "";
    public int Price { get; set; }
    public int Stock { get; set; }
    public string Image { get; set; } = "";
    public string Color { get; set; } = "";
    public decimal Rating { get; set; }
    public int ReviewCount { get; set; }
    public string Description { get; set; } = "";
    public Dictionary<string, string> Specs { get; set; } = [];
    public List<string> LikedBy { get; set; } = [];
    public List<Review> Reviews { get; set; } = [];
    public int CurrentPrice => Stock > 0 && Stock < 3 ? (int)Math.Round(Price * .7, MidpointRounding.AwayFromZero) : Price;
}

public sealed class Review
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Author { get; set; } = "";
    public int Rating { get; set; }
    public string Text { get; set; } = "";
    public string Date { get; set; } = "";
    public string Reply { get; set; } = "";
}

public sealed class CartLine
{
    public string ProductId { get; set; } = "";
    public int Quantity { get; set; }
}

public sealed class Order
{
    public string Id { get; set; } = $"F-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():X}";
    public string? UserId { get; set; }
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string Payment { get; set; } = "card";
    public string Comment { get; set; } = "";
    public string Status { get; set; } = "Принят";
    public List<OrderLine> Items { get; set; } = [];
    public int Total { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OrderLine
{
    public string ProductId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Image { get; set; } = "";
    public int Quantity { get; set; }
    public int UnitPrice { get; set; }
}

public sealed class Notification
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string? OrderId { get; set; }
    public bool Read { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ChatMessage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string RoomId { get; set; } = "general";
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "customer";
    public string Text { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class WaitlistEntry
{
    public string ProductId { get; set; } = "";
    public string Email { get; set; } = "";
    public string? UserId { get; set; }
}

public sealed class PasswordResetRequest
{
    public string UserId { get; set; } = "";
    public string Email { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Used { get; set; }
}

public sealed record PasswordForgotRequest(string Email);
public sealed record PasswordResetRequestDto(string Email, string Code, string Password);

public sealed record ProductDto(string Id, string Name, string Brand, string Category, int Price, int CurrentPrice, int Stock, string Image, string Color, decimal Rating, int ReviewCount, string Description, Dictionary<string, string> Specs, bool Liked = false, List<string>? LikedBy = null, List<Review>? Reviews = null, string ProductType = "");
public sealed record OrderDto(string Id, string? UserId, string CustomerName, string Phone, string Address, string Payment, string Comment, string Status, List<OrderLine> Items, int Total, DateTimeOffset CreatedAt);
public sealed record CartItemDto(string Id, string Name, string Brand, string Category, int Price, int CurrentPrice, int Stock, string Image, string Color, decimal Rating, int ReviewCount, string Description, Dictionary<string, string> Specs, int Quantity, bool Liked = false, List<string>? LikedBy = null);

public sealed class LoginRequest
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}

public sealed class RegisterRequest
{
    [Required, MinLength(2)] public string Name { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, MinLength(8)] public string Password { get; set; } = "";
    public string Phone { get; set; } = "";
}

public sealed class CreateOrderRequest
{
    [Required, MinLength(2)] public string Name { get; set; } = "";
    [Required, Phone] public string Phone { get; set; } = "";
    [Required, MinLength(8)] public string Address { get; set; } = "";
    [Required] public string Payment { get; set; } = "card";
    public string Comment { get; set; } = "";
}

public sealed class UpdateOrderRequest { public string? Status { get; set; } public string? Address { get; set; } }
public sealed class AddCartRequest { [Required] public string ProductId { get; set; } = ""; public int Quantity { get; set; } = 1; }
public sealed class UpdateCartRequest { public int Quantity { get; set; } }
public sealed class ReviewRequest { [Required] public string ProductId { get; set; } = ""; [MinLength(5)] public string Text { get; set; } = ""; [Range(1, 5)] public int Rating { get; set; } = 5; }
public sealed class ReviewReplyRequest { [Required, MinLength(2), MaxLength(500)] public string Reply { get; set; } = ""; }
public sealed class ChatRequest { public string Text { get; set; } = ""; public string RoomId { get; set; } = "general"; }
