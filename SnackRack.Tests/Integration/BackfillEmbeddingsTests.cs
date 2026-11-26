using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SnackRack.Pages.Features.Admin;
using SnackRack.Pages.Features.Products;
using SnackRack.Services;

namespace SnackRack.Tests.Integration;

/// <summary>
/// Pins BackfillEmbeddings page-model behavior before the IEmbeddingGenerator refactor.
/// Covers: OnGet count, OnPost happy path, OnPost partial-failure counting, OnPost
/// skips inactive products. The embedding service is mocked; the database is real.
///
/// The shared Testcontainers fixture already has many seeded products without
/// embeddings, so OnPost will process every one of them in addition to the ones a
/// test adds. Tests therefore stub a universal Success default for IEmbeddingService
/// and verify observable effects per product id, not by counting against zero.
/// </summary>
[Collection("Database")]
public class BackfillEmbeddingsTests(TestDatabaseFixture fixture)
{
    private readonly TestDatabaseFixture _fixture = fixture;

    // Use a rarely-populated hot dimension so these embeddings don't collide
    // with MenuSearchTests (which uses dims 0 and 1) in the shared Testcontainers DB.
    private const int StockHotDimension = 500;

    private static Mock<IEmbeddingService> BuildPermissiveMock()
    {
        var vec = new float[768];
        vec[StockHotDimension] = 1.0f;
        var mock = new Mock<IEmbeddingService>();
        mock.Setup(s => s.GetEmbeddingAsync(It.IsAny<string>()))
            .ReturnsAsync(Result<float[]>.Success(vec));
        return mock;
    }

    private static BackfillEmbeddings BuildPage(BackfillEmbeddings page)
    {
        page.TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>());
        return page;
    }

    [Fact]
    public async Task OnGet_SetsProductsWithoutEmbedding_CountMatchesDatabase()
    {
        var withoutEmbedding = new Product
        {
            Id = Guid.CreateVersion7(),
            Name = $"NoEmbedding_{Guid.NewGuid()}",
            Description = $"Needs_{Guid.NewGuid()}",
            Price = 1.00m,
            IsActive = true
        };
        _fixture.DbContext.Products.Add(withoutEmbedding);
        await _fixture.DbContext.SaveChangesAsync();
        _fixture.DbContext.ChangeTracker.Clear();

        var page = BuildPage(new BackfillEmbeddings(
            _fixture.DbContext,
            Mock.Of<IEmbeddingService>(),
            NullLogger<BackfillEmbeddings>.Instance));

        await page.OnGet();

        var actualCount = await _fixture.DbContext.Products.CountAsync(p => p.DescriptionEmbedding == null);
        Assert.Equal(actualCount, page.ProductsWithoutEmbedding);
        Assert.True(page.ProductsWithoutEmbedding >= 1);
    }

    [Fact]
    public async Task OnPost_HappyPath_PopulatesEmbeddingForTestProduct()
    {
        var product = new Product
        {
            Id = Guid.CreateVersion7(),
            Name = $"Backfill_{Guid.NewGuid()}",
            Description = $"Backfill_DESC_{Guid.NewGuid()}",
            Price = 1.00m,
            IsActive = true
        };
        _fixture.DbContext.Products.Add(product);
        await _fixture.DbContext.SaveChangesAsync();
        _fixture.DbContext.ChangeTracker.Clear();

        var page = BuildPage(new BackfillEmbeddings(
            _fixture.DbContext,
            BuildPermissiveMock().Object,
            NullLogger<BackfillEmbeddings>.Instance));

        await page.OnPost();

        var reloaded = await _fixture.DbContext.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id);
        Assert.NotNull(reloaded.DescriptionEmbedding);
        Assert.True(page.ProcessedCount >= 1);
        Assert.Equal(0, page.FailedCount);
    }

    [Fact]
    public async Task OnPost_PartialFailure_SetsWarningMessageAndLeavesFailedProductUnembedded()
    {
        var successProduct = new Product
        {
            Id = Guid.CreateVersion7(),
            Name = $"OK_{Guid.NewGuid()}",
            Description = $"OK_DESC_{Guid.NewGuid()}",
            Price = 1.00m,
            IsActive = true
        };
        var failProduct = new Product
        {
            Id = Guid.CreateVersion7(),
            Name = $"FAIL_{Guid.NewGuid()}",
            Description = $"FAIL_DESC_{Guid.NewGuid()}",
            Price = 1.00m,
            IsActive = true
        };
        _fixture.DbContext.Products.AddRange(successProduct, failProduct);
        await _fixture.DbContext.SaveChangesAsync();
        _fixture.DbContext.ChangeTracker.Clear();

        var mock = BuildPermissiveMock();
        mock.Setup(s => s.GetEmbeddingAsync(failProduct.Description))
            .ReturnsAsync(Result<float[]>.Failure("Ollama returned 503"));

        var page = BuildPage(new BackfillEmbeddings(
            _fixture.DbContext,
            mock.Object,
            NullLogger<BackfillEmbeddings>.Instance));

        await page.OnPost();

        Assert.True(page.FailedCount >= 1);
        Assert.NotNull(page.TempData["WarningMessage"]);
        Assert.Contains("could not be embedded", page.TempData["WarningMessage"]!.ToString()!);

        var ok = await _fixture.DbContext.Products.AsNoTracking().SingleAsync(p => p.Id == successProduct.Id);
        var fail = await _fixture.DbContext.Products.AsNoTracking().SingleAsync(p => p.Id == failProduct.Id);
        Assert.NotNull(ok.DescriptionEmbedding);
        Assert.Null(fail.DescriptionEmbedding);
    }

    [Fact]
    public async Task OnPost_InactiveProduct_IsNotProcessed()
    {
        var inactive = new Product
        {
            Id = Guid.CreateVersion7(),
            Name = $"Inactive_{Guid.NewGuid()}",
            Description = $"Inactive_DESC_{Guid.NewGuid()}",
            Price = 1.00m,
            IsActive = false
        };
        _fixture.DbContext.Products.Add(inactive);
        await _fixture.DbContext.SaveChangesAsync();
        _fixture.DbContext.ChangeTracker.Clear();

        var mock = BuildPermissiveMock();

        var page = BuildPage(new BackfillEmbeddings(
            _fixture.DbContext,
            mock.Object,
            NullLogger<BackfillEmbeddings>.Instance));

        await page.OnPost();

        mock.Verify(s => s.GetEmbeddingAsync(inactive.Description), Times.Never);
        var reloaded = await _fixture.DbContext.Products.AsNoTracking().SingleAsync(p => p.Id == inactive.Id);
        Assert.Null(reloaded.DescriptionEmbedding);
    }
}
