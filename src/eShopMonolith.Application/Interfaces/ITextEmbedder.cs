namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Turns texts into vectors (embeddings): texts with a similar meaning get vectors with a small cosine distance.
/// The model behind it is configuration; without one search by meaning is off.
/// </summary>
public interface ITextEmbedder
{
    /// <summary><c>false</c> when no model is configured: nothing may call <see cref="EmbedAsync"/>.</summary>
    bool IsEnabled { get; }

    /// <summary>One vector per text, in the same order. Throws when the model cannot be reached.</summary>
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default);
}
