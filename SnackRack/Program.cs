using JasperFx;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using OllamaSharp;
using SnackRack.Areas.Identity.Data;
using SnackRack.Data;
using SnackRack.GraphQL;
using SnackRack.Pages.Features.Orders;
using SnackRack.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ??
                       throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        o => o.UseVector()
    ));

builder.Services.AddMarten(opts =>
    {
        opts.Connection(connectionString);
        opts.AutoCreateSchemaObjects = builder.Environment.IsDevelopment()
            ? AutoCreate.CreateOrUpdate
            : AutoCreate.None;
    })
    .UseLightweightSessions()
    .AddProjectionWithServices<OrderReadModelProjection>(ProjectionLifecycle.Inline, ServiceLifetime.Scoped);

builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var baseUrl = config["Ollama:BaseUrl"] ?? "http://localhost:11434";
    return new OllamaApiClient(new Uri(baseUrl), "nomic-embed-text");
});
builder.Services.AddScoped<IEmbeddingService, OllamaEmbeddingService>();

builder.Services.AddScoped<SnackRack.Pages.Features.Products.ProductSearchQuery>();
builder.Services.AddScoped<SnackRack.Pages.Features.Orders.AddItemToOrderCommand>();
builder.Services.AddScoped<SnackRack.Pages.Features.Orders.SubmitOrderCommand>();
builder.Services.AddScoped<SnackRack.Pages.Features.Orders.CancelOrderCommand>();
builder.Services.AddScoped<SnackRack.Pages.Features.Orders.OrderHistoryQuery>();
builder.Services.AddHostedService<SnackRack.Pages.Features.Orders.ExpireStaleOrdersService>();



builder.Services.AddDatabaseDeveloperPageExceptionFilter();
//
// builder.Services.AddDefaultIdentity<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = true)
//     .AddEntityFrameworkStores<ApplicationDbContext>();
// The below line creates the pages
// dotnet aspnet-codegenerator identity \
// --files "Account.Login;Account.Register;Account.Logout"

builder.Services
    .AddDefaultIdentity<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;

        options.Password.RequireDigit = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddRazorPages();

builder.Services
    .AddGraphQLServer()
    .AddQueryType<Query>()
    .AddMutationType<SnackRack.GraphQL.Mutation>()
    .AddTypeExtension<SnackRack.GraphQL.ReviewMutation>()
    .AddAuthorization()
    .AddType<SnackRack.GraphQL.ProductType>()
    .AddType<SnackRack.GraphQL.ReviewType>()
    .AddType<SnackRack.GraphQL.CustomerType>()
    .AddType<SnackRack.GraphQL.OrderSubmitted>()
    .AddType<SnackRack.GraphQL.OrderCancelled>()
    .AddType<SnackRack.GraphQL.NeedsCustomerInfo>()
    .AddType<SnackRack.GraphQL.OrderNotFound>()
    .AddType<SnackRack.GraphQL.InvalidOrderStatus>()
    .AddType<SnackRack.GraphQL.OrderSubmitFailed>()
    .AddType<SnackRack.GraphQL.OrderCancelFailed>()
    .AddType<SnackRack.GraphQL.ProductsFound>()
    .AddType<SnackRack.GraphQL.SemanticUnavailable>()
    .AddType<SnackRack.GraphQL.ReviewCreated>()
    .AddType<SnackRack.GraphQL.ReviewProductNotFound>()
    .AddType<SnackRack.GraphQL.ReviewSaveFailed>()
    .AddErrorFilter(error =>
    {
        // ponytail: HC already logs unhandled resolver exceptions; this just scrubs connection-string fragments from the client-visible message.
        var scrubbed = System.Text.RegularExpressions.Regex.Replace(
            error.Message,
            "(Password|Host|Server|Username|User Id)=([^;\\s]+)",
            "$1=***",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return scrubbed == error.Message ? error : error.WithMessage(scrubbed);
    })
    .AddProjections()
    .AddFiltering()
    .AddSorting();

var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing"))
{
    using var serviceScope = app.Services.CreateScope();
    var context = serviceScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    context.Database.Migrate();

    var store = serviceScope.ServiceProvider.GetRequiredService<IDocumentStore>();
    await store.Storage.ApplyAllConfiguredChangesToDatabaseAsync();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthorization();
app.UseAuthentication();

app.MapStaticAssets();
app.MapRazorPages()
    .WithStaticAssets();

app.MapGraphQL();

app.Run();

public partial class Program { }