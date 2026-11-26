using Microsoft.Extensions.AI;

namespace SnackRack.Services;

public class OllamaEmbeddingService(
    IEmbeddingGenerator<string, Embedding<float>> generator,
    ILogger<OllamaEmbeddingService> logger) : IEmbeddingService
{
    public async Task<EmbeddingResult> GetEmbeddingAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new EmbeddingFailure("Cannot generate an embedding for null or empty text.");

        try
        {
            var vector = await generator.GenerateVectorAsync(text);
            return new EmbeddingSuccess(vector.ToArray());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Embedding generation failed for text '{Text}'.", text);
            return new EmbeddingFailure($"Embedding generation failed: {ex.Message}");
        }
    }
}
