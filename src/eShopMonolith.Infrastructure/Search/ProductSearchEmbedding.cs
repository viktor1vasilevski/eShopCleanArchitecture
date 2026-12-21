using Microsoft.Data.SqlTypes;

namespace eShopMonolith.Infrastructure.Search;

/// <summary>
/// A product's vector for search by meaning: technical data of the search, like the audit trail, so it lives here and
/// not in Domain. Its own table, because the 6 KB are never needed when a product is loaded, and writing them in the
/// background must not change the product's row version (the admin would get a false concurrency conflict).
/// </summary>
internal sealed class ProductSearchEmbedding
{
    /// <summary>The <c>vector(1536)</c> column; the model is asked for exactly this many.</summary>
    public const int Dimensions = 1536;

    public Guid ProductId { get; private set; }

    public SqlVector<float> Vector { get; private set; }

    /// <summary>What <see cref="Vector"/> was made from; a different text today means it is stale.</summary>
    public string SourceText { get; private set; } = null!;

    public DateTime EmbeddedAtUtc { get; private set; }

    // For EF Core only.
    private ProductSearchEmbedding() { }

    public static ProductSearchEmbedding Create(Guid productId, string sourceText, float[] vector, DateTime utcNow)
    {
        var embedding = new ProductSearchEmbedding { ProductId = productId };
        embedding.Replace(sourceText, vector, utcNow);
        return embedding;
    }

    public void Replace(string sourceText, float[] vector, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceText);
        if (vector.Length != Dimensions)
            throw new ArgumentException($"A product vector has {Dimensions} numbers, not {vector.Length}.", nameof(vector));

        SourceText = sourceText;
        Vector = new SqlVector<float>(vector);
        EmbeddedAtUtc = utcNow;
    }
}
