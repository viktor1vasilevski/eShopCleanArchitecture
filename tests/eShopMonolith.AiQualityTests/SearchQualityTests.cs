using Xunit.Abstractions;

namespace eShopMonolith.AiQualityTests;

/// <summary>
/// Each question must find its product among the first three and within <c>SemanticSearch:MaxDistance</c>; a question
/// the shop has no answer to must find nothing. The distances are printed, so a new threshold can be read off them.
/// </summary>
public sealed class SearchQualityTests(ITestOutputHelper output)
{
    private const int Top = 3;

    public static TheoryData<string, string> Questions => new()
    {
        { "something related to Ohrid", "History of Ohrid" },
        { "a souvenir from Lake Ohrid", "St. John at Kaneo Magnet" },
        { "jewellery", "Ohrid Pearl Necklace" },
        { "a saint fighting a dragon", "St. George Icon" },
        { "Mother of God", "Virgin Hodegetria Icon" },
        { "an icon of Jesus", "Christ Pantocrator Icon" },
        { "the saint who brings presents to children", "St. Nicholas Icon" },
        { "how to paint an icon", "Iconography Handbook" },
        { "learn gilding with gold leaf", "Iconography Handbook" },
        { "a book about old church paintings", "Macedonian Frescoes" },
        { "Plato and Aristotle", "Introduction to Philosophy" },
        { "a lamp for the living room", "Tiffany-Style Lamp" },
        { "a candle for church", "Beeswax Candle" },
        { "coloured glass for my window", "Stained Glass Window Panel" },
        { "something that sparkles in the sun", "Stained Glass Pendant" },
        { "a plate to hang on the wall", "Ceramic Plate" },
        { "a box to keep jewellery in", "Carved Wooden Box" },
        { "a book about mosaics", "Byzantine Art" },
    };

    /// <summary>A broad question: every product listed must be within the limit, wherever it ranks.</summary>
    public static TheoryData<string, string> BroadQuestions => new()
    {
        { "give me something realted to Ohrid", "History of Ohrid" },
        { "give me something realted to Ohrid", "Ohrid Pearl Necklace" },
        { "give me something realted to Ohrid", "St. John at Kaneo Magnet" },
        { "give me something realted to Ohrid", "Carved Wooden Box" },
        { "give me something realted to Ohrid", "St. Clement of Ohrid Icon" },
        { "подарок од Охрид", "Ohrid Pearl Necklace" },
        { "an orthodox icon", "St. Nicholas Icon" },
        { "an orthodox icon", "Virgin Hodegetria Icon" },
        { "stained glass", "Tiffany-Style Lamp" },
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
    [MemberData(nameof(BroadQuestions))]
    public async Task A_broad_question_finds_every_related_product(string question, string expected)
    {
        var ranked = await RankAsync(question);

        var distance = ranked.Single(r => r.Name == expected).Distance;
        Assert.True(distance <= RealModel.Options.MaxDistance,
            $"\"{expected}\" is at {distance:0.000}, above the limit {RealModel.Options.MaxDistance:0.000}.");
    }

    [RealModelTheory]
    [InlineData("car tyres")]
    [InlineData("a flight to Paris")]
    [InlineData("running shoes")]
    [InlineData("a phone charger")]
    public async Task A_question_the_shop_cannot_answer_finds_nothing(string question)
    {
        var ranked = await RankAsync(question);

        Assert.DoesNotContain(ranked, r => r.Distance <= RealModel.Options.MaxDistance);
    }

    private async Task<List<(string Name, double Distance)>> RankAsync(string question)
    {
        var products = await QualityVectors.ForAsync(QualityCatalog.Products);
        var query = (await RealModel.Embedder.Value.EmbedAsync([question]))[0];

        var ranked = QualityCatalog.Products
            .Select((p, i) => (p.Name, Distance: QualityVectors.CosineDistance(query, products[i])))
            .OrderBy(r => r.Distance)
            .ToList();

        output.WriteLine($"\"{question}\" (limit {RealModel.Options.MaxDistance:0.000}):");
        foreach (var (name, distance) in ranked.Take(5))
            output.WriteLine($"  {distance:0.000}  {name}");

        return ranked;
    }
}
