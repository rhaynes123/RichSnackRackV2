using Marten;
using Microsoft.EntityFrameworkCore;
using SnackRack.Pages.Features.Customers;
using SnackRack.Pages.Features.Orders;
using SnackRack.Pages.Features.Orders.Events;
using SnackRack.Pages.Features.Products;

namespace SnackRack.Tests.Integration;

[Collection("Database")]
public class OrderEventStreamTests(TestDatabaseFixture fixture)
{
    private readonly TestDatabaseFixture _fixture = fixture;

    [Fact]
    public async Task Appending_events_builds_aggregate_state()
    {
        await using var session = _fixture.DocumentStore.LightweightSession();
        var orderId = Guid.CreateVersion7();
        var customer = await SeedCustomerAsync();
        var product = await SeedProductAsync("Chips");

        session.Events.StartStream<OrderAggregate>(orderId,
            new OrderCreated(orderId, customer.Id, DateTimeOffset.UtcNow),
            new ItemAddedToOrder(orderId, product.Id, product.Name, product.Price, 1, DateTimeOffset.UtcNow));
        await session.SaveChangesAsync();

        var agg = await session.Events.AggregateStreamAsync<OrderAggregate>(orderId);
        Assert.NotNull(agg);
        Assert.Equal(orderId, agg!.Id);
        Assert.Equal(customer.Id, agg.CustomerId);
        Assert.Single(agg.Items);
        Assert.Equal(1, agg.Items[0].Quantity);
    }

    [Fact]
    public async Task Projection_populates_ef_read_model()
    {
        var orderId = Guid.CreateVersion7();
        var customer = await SeedCustomerAsync();
        var product = await SeedProductAsync("Pretzel");

        await using (var session = _fixture.DocumentStore.LightweightSession())
        {
            session.Events.StartStream<OrderAggregate>(orderId,
                new OrderCreated(orderId, customer.Id, DateTimeOffset.UtcNow),
                new ItemAddedToOrder(orderId, product.Id, product.Name, product.Price, 1, DateTimeOffset.UtcNow));
            await session.SaveChangesAsync();
        }

        _fixture.DbContext.ChangeTracker.Clear();
        var row = await EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
            EntityFrameworkQueryableExtensions.AsNoTracking(
                EntityFrameworkQueryableExtensions.Include(_fixture.DbContext.Orders, o => o.OrderItems)),
            o => o.Id == orderId);
        Assert.NotNull(row);
        Assert.Equal(OrderStatus.Pending, row!.Status);
        Assert.Single(row.OrderItems);
        Assert.Equal(product.Name, row.OrderItems.First().ProductName);
    }

    [Fact]
    public async Task Adding_same_product_twice_increments_quantity_in_read_model()
    {
        var orderId = Guid.CreateVersion7();
        var customer = await SeedCustomerAsync();
        var product = await SeedProductAsync("Cola");

        await using (var session = _fixture.DocumentStore.LightweightSession())
        {
            session.Events.StartStream<OrderAggregate>(orderId,
                new OrderCreated(orderId, customer.Id, DateTimeOffset.UtcNow),
                new ItemAddedToOrder(orderId, product.Id, product.Name, product.Price, 1, DateTimeOffset.UtcNow));
            await session.SaveChangesAsync();
        }

        await using (var session = _fixture.DocumentStore.LightweightSession())
        {
            session.Events.Append(orderId,
                new ItemAddedToOrder(orderId, product.Id, product.Name, product.Price, 1, DateTimeOffset.UtcNow));
            await session.SaveChangesAsync();
        }

        _fixture.DbContext.ChangeTracker.Clear();
        var row = await EntityFrameworkQueryableExtensions.FirstAsync(
            EntityFrameworkQueryableExtensions.AsNoTracking(
                EntityFrameworkQueryableExtensions.Include(_fixture.DbContext.Orders, o => o.OrderItems)),
            o => o.Id == orderId);
        Assert.Single(row.OrderItems);
        Assert.Equal(2, row.OrderItems.Single().Quantity);
    }

    private async Task<Customer> SeedCustomerAsync()
    {
        var customer = new Customer { Name = $"Test-{Guid.NewGuid()}" };
        _fixture.DbContext.Customers.Add(customer);
        await _fixture.DbContext.SaveChangesAsync();
        _fixture.DbContext.ChangeTracker.Clear();
        return customer;
    }

    private async Task<Product> SeedProductAsync(string namePrefix)
    {
        var product = new Product
        {
            Id = Guid.CreateVersion7(),
            Name = $"{namePrefix} {Guid.NewGuid()}",
            Description = $"{namePrefix} description",
            Price = 2.50m,
            IsActive = true
        };
        _fixture.DbContext.Products.Add(product);
        await _fixture.DbContext.SaveChangesAsync();
        _fixture.DbContext.ChangeTracker.Clear();
        return product;
    }
}
