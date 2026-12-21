using System.Collections.Concurrent;

namespace eShopMonolith.AiQualityTests;

/// <summary>The catalog's vectors from the real model, made once per catalog and run.</summary>
internal static class QualityVectors
{
    private static readonly ConcurrentDictionary<IReadOnlyList<QualityProduct>, Lazy<Task<IReadOnlyList<float[]>>>> Cache = new();

    public static Task<IReadOnlyList<float[]>> ForAsync(IReadOnlyList<QualityProduct> catalog) =>
        Cache.GetOrAdd(catalog, c => new(() => RealModel.Embedder.Value.EmbedAsync(c.Select(p => p.Text).ToList()))).Value;

    /// <summary>What SQL's <c>VECTOR_DISTANCE('cosine', …)</c> computes: 1 − cosine similarity.</summary>
    public static double CosineDistance(float[] a, float[] b)
    {
        double dot = 0, lengthA = 0, lengthB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            lengthA += a[i] * a[i];
            lengthB += b[i] * b[i];
        }

        return 1 - dot / (Math.Sqrt(lengthA) * Math.Sqrt(lengthB));
    }
}
