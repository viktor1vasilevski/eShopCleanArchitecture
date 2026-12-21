using eShopMonolith.Application.Interfaces;
using Xunit.Abstractions;

namespace eShopMonolith.SearchQualityTests;

/// <summary>
/// Each question must find its product among the first three and within <c>SemanticSearch:MaxDistance</c>; a question
/// the shop has no answer to must find nothing. The distances are printed, so a new threshold can be read off them.
/// </summary>
public sealed class SearchQualityTests(ITestOutputHelper output)
{
    private const int Top = 3;

    private static readonly Lazy<ITextEmbedder> Embedder = new(RealModel.CreateEmbedder);

    /// <summary>Once per run: 20 texts in one call.</summary>
    private static readonly Lazy<Task<IReadOnlyList<float[]>>> CatalogVectors =
        new(() => Embedder.Value.EmbedAsync(QualityCatalog.Products.Select(p => p.Text).ToList()));

    public static TheoryData<string, string> Questions => new()
    {
        { "something warm for winter", "Wool winter jacket" },
        { "something warm for winter", "Knitted scarf" },
        { "топла јакна", "Wool winter jacket" },
        { "a gift for someone who loves cooking", "Chef's knife" },
        { "coffee", "Espresso machine" },
        { "кафе", "Espresso machine" },
        { "music without the noise of the train", "Wireless headphones" },
        { "shoes for rainy weather", "Rain boots" },
        { "jogging", "Running shoes" },
        { "grow my own vegetables", "Tomato seeds" },
        { "water the plants", "Garden hose" },
        { "sleeping outdoors", "Camping tent" },
        { "bedtime reading for kids", "Children's picture book" },
        { "light for reading at the desk", "Desk lamp" },
        { "Macedonian recipes", "Balkan cookbook" },
        { "chager for my phone", "Phone charger" },
    };

    [RealModelTheory]
    [MemberData(nameof(Questions))]
    public async Task A_question_finds_its_product(string question, string expected)
    {
        var ranked = await RankAsync(question);

        var position = ranked.FindIndex(r => r.Name == expected);
        Assert.True(position is >= 0 and < Top, $"\"{expected}\" is number {position + 1}, not in the first {Top}.");
        Assert.True(ranked[position].Distance <= RealModel.Options.MaxDistance,
            $"\"{expected}\" is at {ranked[position].Distance:0.000}, above the limit {RealModel.Options.MaxDistance:0.000}.");
    }

    [RealModelTheory]
    [InlineData("car tyres")]
    [InlineData("a flight to Paris")]
    public async Task A_question_the_shop_cannot_answer_finds_nothing(string question)
    {
        var ranked = await RankAsync(question);

        Assert.DoesNotContain(ranked, r => r.Distance <= RealModel.Options.MaxDistance);
    }

    private async Task<List<(string Name, double Distance)>> RankAsync(string question)
    {
        var products = await CatalogVectors.Value;
        var query = (await Embedder.Value.EmbedAsync([question]))[0];

        var ranked = QualityCatalog.Products
            .Select((p, i) => (p.Name, Distance: CosineDistance(query, products[i])))
            .OrderBy(r => r.Distance)
            .ToList();

        output.WriteLine($"\"{question}\" (limit {RealModel.Options.MaxDistance:0.000}):");
        foreach (var (name, distance) in ranked.Take(5))
            output.WriteLine($"  {distance:0.000}  {name}");

        return ranked;
    }

    /// <summary>What SQL's <c>VECTOR_DISTANCE('cosine', …)</c> computes: 1 − cosine similarity.</summary>
    private static double CosineDistance(float[] a, float[] b)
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
