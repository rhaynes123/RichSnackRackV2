using System.Security.Claims;
using HotChocolate;
using HotChocolate.Authorization;
using HotChocolate.Data;
using HotChocolate.Types;
using Microsoft.EntityFrameworkCore;
using SnackRack.Data;
using SnackRack.Pages.Features.Products;

namespace SnackRack.GraphQL;

/// <summary>
/// Root GraphQL Query type. Resolvers stay thin — they delegate to
/// existing commands/queries under SnackRack.Pages.Features.* and
/// SnackRack.Services.*.
/// </summary>
public class Query
{
    public string Hello() => "Hello from SnackRack GraphQL.";

    /// <summary>Paged, filterable, sortable list of active products.</summary>
    [UsePaging]
    [UseProjection]
    [UseFiltering]
    [UseSorting]
    public IQueryable<Product> GetProducts([Service] ApplicationDbContext db) =>
        db.Products.Where(p => p.IsActive == true);

    /// <summary>Single product by id. Returns null if not found.</summary>
    public Task<Product?> GetProductByIdAsync(Guid id, [Service] ApplicationDbContext db, CancellationToken ct) =>
        db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>Paged reviews for a given product. Each row carries the product nav and a safe authorDisplayName.</summary>
    [UsePaging]
    public IQueryable<Review> GetReviewsForProduct(Guid productId, [Service] ApplicationDbContext db) =>
        db.Reviews
            .Include(r => r.User)
            .Include(r => r.Product)
            .Where(r => r.Product.Id == productId);

    /// <summary>Returns the current user's id and display name. Smoke-tests GraphQL authorization + ClaimsPrincipal injection.</summary>
    [Authorize]
    public MeResult Me(ClaimsPrincipal user) =>
        new(
            user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
            user.Identity?.Name ?? "unknown");
}

public record MeResult(string UserId, string DisplayName);
