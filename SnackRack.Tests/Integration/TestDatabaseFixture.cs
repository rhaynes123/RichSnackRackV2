using JasperFx;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SnackRack.Data;
using SnackRack.Pages.Features.Orders;
using Testcontainers.PostgreSql;

namespace SnackRack.Tests.Integration;

/// <summary>
/// Spins up a pgvector PostgreSQL container, runs all EF Core migrations,
/// and exposes both an <see cref="ApplicationDbContext"/> and a Marten
/// <see cref="IDocumentStore"/> pointing at the same database.
/// Shared across the "Database" collection to keep container start-up cost low.
/// </summary>
public class TestDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    private ServiceProvider _services = null!;

    public ApplicationDbContext DbContext { get; private set; } = null!;
    public IDocumentStore DocumentStore => _services.GetRequiredService<IDocumentStore>();

    public IServiceScope CreateScope() => _services.CreateScope();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        var connectionString = _postgres.GetConnectionString();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(options =>
            options
                .UseNpgsql(connectionString, o => o.UseVector())
                .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

        services.AddMarten(opts =>
            {
                opts.Connection(connectionString);
                opts.AutoCreateSchemaObjects = AutoCreate.All;
            })
            .UseLightweightSessions()
            .AddProjectionWithServices<OrderReadModelProjection>(ProjectionLifecycle.Inline, ServiceLifetime.Scoped);

        _services = services.BuildServiceProvider();

        DbContext = _services.GetRequiredService<ApplicationDbContext>();
        await DbContext.Database.MigrateAsync();

        // Force Marten to create its own tables now, before the first test runs.
        await DocumentStore.Storage.ApplyAllConfiguredChangesToDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
