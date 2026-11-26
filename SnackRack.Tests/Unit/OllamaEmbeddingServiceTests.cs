using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using SnackRack.Services;

namespace SnackRack.Tests.Unit;

/// <summary>
/// After the swap to OllamaSharp's IEmbeddingGenerator, OllamaEmbeddingService is a
/// thin adapter: it guards null/empty input, delegates to IEmbeddingGenerator, and
/// maps exceptions to EmbeddingFailure. URL routing and HTTP status-code handling
/// are now OllamaSharp's responsibility and are not re-tested here.
/// </summary>
public class OllamaEmbeddingServiceTests
{
    private static OllamaEmbeddingService BuildSut(IEmbeddingGenerator<string, Embedding<float>> generator) =>
        new(generator, NullLogger<OllamaEmbeddingService>.Instance);

    [Fact]
    public async Task GetEmbeddingAsync_ReturnsSuccess_WhenGeneratorYieldsVector()
    {
        var expected = new float[] { 0.1f, 0.2f, 0.3f };
        var sut = BuildSut(new FakeGenerator(_ => Task.FromResult(MakeEmbeddings(expected))));

        var result = await sut.GetEmbeddingAsync("salty snacks");

        var success = Assert.IsType<EmbeddingSuccess>(result.Value);
        Assert.Equal(expected, success.Vector);
    }

    [Fact]
    public async Task GetEmbeddingAsync_PreservesDimensionCount()
    {
        var floats = Enumerable.Range(0, 768).Select(i => (float)i / 768).ToArray();
        var sut = BuildSut(new FakeGenerator(_ => Task.FromResult(MakeEmbeddings(floats))));

        var result = await sut.GetEmbeddingAsync("test");

        var success = Assert.IsType<EmbeddingSuccess>(result.Value);
        Assert.Equal(768, success.Vector.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetEmbeddingAsync_ReturnsFailure_WhenTextIsNullOrWhitespace(string? text)
    {
        var called = false;
        var sut = BuildSut(new FakeGenerator(_ => { called = true; return Task.FromResult(MakeEmbeddings([])); }));

        var result = await sut.GetEmbeddingAsync(text!);

        var failure = Assert.IsType<EmbeddingFailure>(result.Value);
        Assert.NotEmpty(failure.Reason);
        Assert.False(called, "The generator must not be invoked for null/empty/whitespace input.");
    }

    [Fact]
    public async Task GetEmbeddingAsync_ReturnsFailure_WhenGeneratorThrows()
    {
        var sut = BuildSut(new FakeGenerator(_ => throw new HttpRequestException("Ollama is down")));

        var result = await sut.GetEmbeddingAsync("test");

        var failure = Assert.IsType<EmbeddingFailure>(result.Value);
        Assert.Contains("Ollama is down", failure.Reason);
    }

    private static GeneratedEmbeddings<Embedding<float>> MakeEmbeddings(float[] vector) =>
        [new Embedding<float>(vector)];

    private sealed class FakeGenerator(Func<IEnumerable<string>, Task<GeneratedEmbeddings<Embedding<float>>>> onGenerate)
        : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null,
            CancellationToken cancellationToken = default) => onGenerate(values);

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
