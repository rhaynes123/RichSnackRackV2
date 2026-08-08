namespace SnackRack.Pages.Features.Orders.Events;

public record OrderCreated(Guid OrderId, Guid CustomerId, DateTimeOffset CreatedAt);

public record ItemAddedToOrder(Guid OrderId, Guid ProductId,string ProductName, decimal Price, int Quantity, DateTimeOffset CreatedAt);