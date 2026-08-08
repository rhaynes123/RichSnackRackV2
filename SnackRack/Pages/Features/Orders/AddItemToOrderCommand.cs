using Marten;
using Microsoft.EntityFrameworkCore;
using SnackRack.Data;
using SnackRack.Pages.Features.Customers;
using SnackRack.Pages.Features.Orders.Events;
using SnackRack.Pages.Features.Products;

namespace SnackRack.Pages.Features.Orders;

// ponytail: Submit/Cancel/ExpireStale still write to EF directly in slice 1;
//           their events land in Marten in slice 2.
public class AddItemToOrderCommand(
    ApplicationDbContext db,
    ILogger<AddItemToOrderCommand> logger,
    IDocumentSession session)
{
    public async Task<List<OrderItem>> ExecuteAsync(Guid orderId, Guid productId, Customer? customer)
    {
        var product = await GetProduct(productId);
        if (product is null)
        {
            logger.LogWarning("Product {ProductId} not found when adding to order {OrderId}.", productId, orderId);
            return [];
        }

        var streamState = await session.Events.FetchStreamStateAsync(orderId);
        var now = DateTimeOffset.UtcNow;

        if (streamState is null)
        {
            var orderCustomer = await EnsureCustomerAsync(customer);

            session.Events.StartStream<OrderAggregate>(
                orderId,
                new OrderCreated(orderId, orderCustomer.Id, now),
                new ItemAddedToOrder(orderId, product.Id, product.Name, product.Price, 1, now));
        }
        else
        {
            var existingOrder = await EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                EntityFrameworkQueryableExtensions.Include(
                    EntityFrameworkQueryableExtensions.AsNoTracking(db.Orders),
                    o => o.OrderItems),
                o => o.Id == orderId);

            if (existingOrder is { Status: OrderStatus.Submitted })
                return existingOrder.OrderItems.ToList();

            session.Events.Append(
                orderId,
                new ItemAddedToOrder(orderId, product.Id, product.Name, product.Price, 1, now));
        }

        await session.SaveChangesAsync();

        var refreshed = await EntityFrameworkQueryableExtensions.FirstAsync(
            EntityFrameworkQueryableExtensions.Include(
                EntityFrameworkQueryableExtensions.AsNoTracking(db.Orders),
                o => o.OrderItems),
            o => o.Id == orderId);
        return refreshed.OrderItems.ToList();
    }

    private async Task<Customer> EnsureCustomerAsync(Customer? customer)
    {
        var orderCustomer = customer ?? new Customer();
        if (await EntityFrameworkQueryableExtensions.AnyAsync(db.Customers, c => c.Id == orderCustomer.Id))
            return orderCustomer;

        db.Customers.Add(orderCustomer);
        await db.SaveChangesAsync();
        return orderCustomer;
    }

    private async Task<Product?> GetProduct(Guid id) =>
        await EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(db.Products, p => p.Id == id);
}
