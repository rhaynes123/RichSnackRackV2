using JasperFx.Events;
using Marten;
using Marten.Events.Projections;
using Microsoft.EntityFrameworkCore;
using SnackRack.Data;
using SnackRack.Pages.Features.Orders.Events;

namespace SnackRack.Pages.Features.Orders;

// ponytail: read-model drift possible on partial failure — Marten commits its Postgres
//           transaction, then EF SaveChangesAsync runs on a *separate* Npgsql connection.
//           If EF fails after Marten commits, the read model is behind by one event.
//           Fix path: share Marten's DbTransaction via session.Connection + EF's
//           Database.UseTransaction(). Deferred; a projection rebuild reconciles it.
public class OrderReadModelProjection : IProjection
{
    private readonly ApplicationDbContext _db;

    public OrderReadModelProjection(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task ApplyAsync(
        IDocumentOperations operations,
        IReadOnlyList<IEvent> events,
        CancellationToken cancellation)
    {
        foreach (var evt in events)
        {
            switch (evt.Data)
            {
                case OrderCreated created:
                    await HandleOrderCreated(created, cancellation);
                    break;

                case ItemAddedToOrder added:
                    await HandleItemAdded(added, cancellation);
                    break;
            }
        }

        await _db.SaveChangesAsync(cancellation);
    }

    private async Task HandleOrderCreated(OrderCreated created, CancellationToken ct)
    {
        var customer = await _db.Customers.FindAsync(new object?[] { created.CustomerId }, ct)
            ?? throw new InvalidOperationException(
                $"Customer {created.CustomerId} not found when projecting OrderCreated for order {created.OrderId}.");

        _db.Orders.Add(new Order
        {
            Id = created.OrderId,
            Customer = customer,
            Status = OrderStatus.Pending,
            CreatedAt = created.CreatedAt,
        });
    }

    private async Task HandleItemAdded(ItemAddedToOrder added, CancellationToken ct)
    {
        // Prefer the tracked-but-unsaved Order (from a same-batch OrderCreated) before hitting the DB.
        var order = _db.Orders.Local.FirstOrDefault(o => o.Id == added.OrderId)
            ?? await EntityFrameworkQueryableExtensions.FirstAsync(
                EntityFrameworkQueryableExtensions.Include(_db.Orders, o => o.OrderItems),
                o => o.Id == added.OrderId,
                ct);

        var existing = order.OrderItems.FirstOrDefault(i => i.ProductId == added.ProductId);
        if (existing is null)
        {
            order.OrderItems.Add(new OrderItem
            {
                ProductId = added.ProductId,
                ProductName = added.ProductName,
                Price = added.Price,
                Quantity = added.Quantity,
            });
            return;
        }

        existing.Quantity += added.Quantity;
    }
}
