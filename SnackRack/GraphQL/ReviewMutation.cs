using System.Security.Claims;
using HotChocolate;
using HotChocolate.Authorization;
using HotChocolate.Types;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SnackRack.Data;
using SnackRack.Pages.Features.Products;

namespace SnackRack.GraphQL;

/// <summary>
/// Review creation extends the Mutation root. Logic stays inline for the POC —
/// if we extract a CreateReviewCommand later, both this resolver and the Razor
/// page (Reviews/Create.cshtml.cs) would switch to it.
/// </summary>
[ExtendObjectType(typeof(Mutation))]
public class ReviewMutation
{
    [Authorize]
    public async Task<ICreateReviewPayload> CreateReviewAsync(
        CreateReviewInput input,
        ClaimsPrincipal user,
        [Service] ApplicationDbContext db,
        [Service] UserManager<ApplicationUser> userManager,
        [Service] ILogger<ReviewMutation> logger,
        CancellationToken ct)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == input.ProductId, ct);
        if (product is null)
            return new ReviewProductNotFound();

        var currentUser = await userManager.GetUserAsync(user);
        if (currentUser is null)
            return new ReviewSaveFailed("Current user could not be resolved.");

        var newReview = new Review
        {
            Product = product,
            Title = input.Title,
            Comment = input.Comment,
            User = currentUser
        };
        await db.Reviews.AddAsync(newReview, ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to save review for product {ProductId}", input.ProductId);
            return new ReviewSaveFailed("An error occurred while saving your review. Please try again.");
        }

        return new ReviewCreated(newReview.Id);
    }
}

public record CreateReviewInput(Guid ProductId, string Title, string Comment);

[UnionType("CreateReviewPayload")]
public interface ICreateReviewPayload { }

public record ReviewCreated(Guid ReviewId) : ICreateReviewPayload;
public record ReviewProductNotFound(string Message = "Product not found.") : ICreateReviewPayload;
public record ReviewSaveFailed(string Reason) : ICreateReviewPayload;
