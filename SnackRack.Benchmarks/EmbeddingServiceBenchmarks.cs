using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using SnackRack.Services;

namespace SnackRack.Benchmarks;

[MemoryDiagnoser]
[SimpleJob]
public class EmbeddingServiceBenchmarks
{
    private OllamaEmbeddingService _service = null!;

    [GlobalSetup]
    public void Setup()
    {
        var vector = Enumerable.Range(0, 768).Select(i => (float)i / 768).ToArray();
        var generator = new FakeGenerator(vector);
        _service = new OllamaEmbeddingService(generator, NullLogger<OllamaEmbeddingService>.Instance);
    }

    [Benchmark]
    public Task<EmbeddingResult> GetEmbedding() => _service.GetEmbeddingAsync("chocolate chip cookie");

    private sealed class FakeGenerator(float[] vector) : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<GeneratedEmbeddings<Embedding<float>>>([new Embedding<float>(vector)]);

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
