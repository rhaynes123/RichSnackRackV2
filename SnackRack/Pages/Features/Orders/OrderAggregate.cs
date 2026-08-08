using SnackRack.Pages.Features.Orders.Events;

namespace SnackRack.Pages.Features.Orders;

public record OrderItemState(Guid ProductId, string ProductName, decimal Price, int Quantity);

public class OrderAggregate
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<OrderItemState> Items { get; set; } = new();

    public void Apply(OrderCreated e)
    {
        Id = e.OrderId;
        CustomerId = e.CustomerId;
        CreatedAt = e.CreatedAt;
    }

    public void Apply(ItemAddedToOrder e)
    {
        var existingIndex = Items.FindIndex(i => i.ProductId == e.ProductId);
        if (existingIndex >= 0)
        {
            var existing = Items[existingIndex];
            Items[existingIndex] = existing with { Quantity = existing.Quantity + e.Quantity };
            return;
        }

        Items.Add(new OrderItemState(e.ProductId, e.ProductName, e.Price, e.Quantity));
    }
}
