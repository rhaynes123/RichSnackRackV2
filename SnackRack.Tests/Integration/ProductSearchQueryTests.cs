using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SnackRack.Pages.Features.Products;
using SnackRack.Services;

namespace SnackRack.Tests.Integration;

/// <summary>
/// Pins the ProductSearchQuery contract that MenuSearchTests does not cover:
/// what happens when LIKE finds nothing *and* the embedding service reports a failure
/// (Ollama down, 5xx, malformed response). The contract is: return an empty product
/// list plus the "Semantic search is unavailable" message, and log a SearchLog row
/// of type SemanticUnavailable. This test will be rewritten against the union once
/// the Result refactor lands, but the observable behavior must not change.
/// </summary>
[Collection("Database")]
public class ProductSearchQueryTests(TestDatabaseFixture fixture)
{
    private readonly TestDatabaseFixture _fixture = fixture;

    [Fact]
    public async Task Search_SemanticUnavailable_ReturnsEmptyListWithErrorMessage()
    {
        var product = new Product
        {
            Id = Guid.CreateVersion7(),
            Name = $"NOMATCH_{Guid.NewGuid()}",
            Description = $"NOMATCH_DESC_{Guid.NewGuid()}",
            Price = 2.49m,
            IsActive = true
        };
        _fixture.DbContext.Products.Add(product);
        await _fixture.DbContext.SaveChangesAsync();
        _fixture.DbContext.ChangeTracker.Clear();

        var searchTerm = $"UNAVAILABLE_QUERY_{Guid.NewGuid()}";
        var mockEmbeddings = new Mock<IEmbeddingService>();
        mockEmbeddings
            .Setup(s => s.GetEmbeddingAsync(searchTerm))
            .ReturnsAsync(Result<float[]>.Failure("Ollama returned 503"));

        var query = new ProductSearchQuery(
            _fixture.DbContext,
            mockEmbeddings.Object,
            NullLogger<ProductSearchQuery>.Instance);

        var result = await query.ExecuteAsync(searchTerm, userId: null);

        Assert.Empty(result.Products);
        Assert.Equal("Semantic search is unavailable. Showing no results for your query.", result.ErrorMessage);

        var logged = await _fixture.DbContext.SearchLogs
            .Where(l => l.SearchTerm == searchTerm)
            .SingleAsync();
        Assert.Equal(SearchType.SemanticUnavailable, logged.SearchType);
        Assert.Equal(0, logged.LikeResultCount);
        Assert.Equal(0, logged.SemanticResultCount);
    }
}
