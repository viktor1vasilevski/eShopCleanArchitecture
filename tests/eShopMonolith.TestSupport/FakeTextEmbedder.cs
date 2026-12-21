using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using eShopMonolith.Application.Interfaces;

namespace eShopMonolith.TestSupport;

/// <summary>
/// A deterministic stand-in for the embedding model, so the search by meaning runs through real SQL without network or
/// cost. Words of one "concept" (warm clothes, the kitchen, the garden) point in the same direction, so "warm" finds a
/// wool jacket. A text with none of these words gets a direction of its own, far from every other text.
/// </summary>
public sealed partial class FakeTextEmbedder : ITextEmbedder
{
    public const int Dimensions = 1536;

    private static readonly Dictionary<string, int> ConceptOf = new(StringComparer.OrdinalIgnoreCase)
    {
        ["warm"] = 0, ["winter"] = 0, ["wool"] = 0, ["jacket"] = 0, ["coat"] = 0, ["scarf"] = 0,
        ["топла"] = 0, ["јакна"] = 0,
        ["kitchen"] = 1, ["cook"] = 1, ["cooking"] = 1, ["pan"] = 1, ["knife"] = 1, ["chef"] = 1,
        ["garden"] = 2, ["plant"] = 2, ["seeds"] = 2, ["flower"] = 2,
    };

    private readonly ConcurrentDictionary<string, bool> _failFor = new();

    public bool IsEnabled => true;

    /// <summary>Embedding exactly this text throws, as an unreachable model would. Use a unique text per test.</summary>
    public void FailFor(string text) => _failFor[text] = true;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        if (texts.Any(_failFor.ContainsKey))
            throw new HttpRequestException("The fake model is unreachable for this text.");

        return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Embed).ToList());
    }

    public static float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        var known = false;
        foreach (var word in Words().Split(text))
        {
            if (ConceptOf.TryGetValue(word, out var axis))
            {
                vector[axis] += 1;
                known = true;
            }
        }

        if (!known)
        {
            // Random directions in 1536 dimensions are almost at right angles: cosine distance close to 1.
            var random = new Random(StableHash(text));
            for (var i = ConceptOf.Values.Max() + 1; i < Dimensions; i++)
                vector[i] = (float)(random.NextDouble() * 2 - 1);
        }

        var length = MathF.Sqrt(vector.Sum(x => x * x));
        return vector.Select(x => x / length).ToArray();
    }

    /// <summary>FNV-1a: <c>string.GetHashCode</c> differs per process.</summary>
    private static int StableHash(string text)
    {
        var hash = 2166136261;
        foreach (var c in text)
            hash = (hash ^ c) * 16777619;
        return (int)hash;
    }

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex Words();
}
