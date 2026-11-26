namespace SnackRack.Services;

public interface IEmbeddingService
{
    Task<EmbeddingResult> GetEmbeddingAsync(string text);
}
