namespace SnackRack.Services;

public record EmbeddingSuccess(float[] Vector);

public record EmbeddingFailure(string Reason);

public union EmbeddingResult(EmbeddingSuccess, EmbeddingFailure);
