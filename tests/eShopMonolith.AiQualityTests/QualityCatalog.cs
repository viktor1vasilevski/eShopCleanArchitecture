namespace eShopMonolith.AiQualityTests;

/// <summary>
/// The dev shop's catalog with its prices; <see cref="QualityProduct.Text"/> is written as <c>ProductSearchText</c>
/// writes a product ("Name. Category: X. Description"). Changing it changes the measurements: keep it in step with
/// the shop.
/// </summary>
internal static class QualityCatalog
{
    public static readonly IReadOnlyList<QualityProduct> Products =
    [
        Product("Byzantine Art", "Books", 30.00m, "An overview of Byzantine painting, mosaics and architecture, paperback, 280 pages."),
        Product("History of Ohrid", "Books", 35.00m, "Illustrated history of Ohrid from antiquity to the present, hardcover, 320 pages."),
        Product("Iconography Handbook", "Books", 40.00m, "Practical guide to icon painting: boards, gesso, gilding and egg tempera, step by step."),
        Product("Introduction to Philosophy", "Books", 22.00m, "A clear introduction to the main questions and thinkers of Western philosophy, paperback."),
        Product("Macedonian Frescoes", "Books", 45.00m, "Photo album of medieval frescoes from Macedonian churches and monasteries, hardcover."),
        Product("Christ Pantocrator Icon", "Icons", 320.00m, "Christ Pantocrator after the Byzantine model, egg tempera and gold leaf on wood, 35 x 45 cm."),
        Product("St. Clement of Ohrid Icon", "Icons", 190.00m, "St. Clement of Ohrid holding a scroll, egg tempera on wood, 20 x 25 cm."),
        Product("St. George Icon", "Icons", 220.00m, "St. George slaying the dragon, egg tempera on wood, 25 x 30 cm."),
        Product("St. Nicholas Icon", "Icons", 180.00m, "St. Nicholas the Wonderworker, egg tempera on wood, 20 x 25 cm."),
        Product("Virgin Hodegetria Icon", "Icons", 280.00m, "The Mother of God pointing to Christ, egg tempera and gold leaf on linden wood, 30 x 40 cm."),
        Product("Beeswax Candle", "Souvenirs", 6.00m, "Hand-rolled candle of pure beeswax, about 8 hours burning time."),
        Product("Carved Wooden Box", "Souvenirs", 55.00m, "Walnut box with hand-carved ornament in the Ohrid woodcarving tradition, 20 x 12 cm."),
        Product("Ceramic Plate", "Souvenirs", 28.00m, "Hand-painted decorative ceramic plate with a traditional motif, 25 cm."),
        Product("Ohrid Pearl Necklace", "Souvenirs", 85.00m, "Necklace with traditional Ohrid pearls, handmade, silver clasp."),
        Product("St. John at Kaneo Magnet", "Souvenirs", 4.50m, "Fridge magnet with the Church of St. John at Kaneo above Lake Ohrid."),
        Product("Floral Stained Glass Panel", "Stained Glass", 120.00m, "Hanging panel with a floral motif, copper-foil technique, 30 x 30 cm."),
        Product("Stained Glass Cross", "Stained Glass", 95.00m, "Byzantine-style cross in red, blue and gold glass, Tiffany technique, 25 x 35 cm."),
        Product("Stained Glass Pendant", "Stained Glass", 25.00m, "Small sun catcher pendant in coloured glass with a hanging chain, 10 cm."),
        Product("Stained Glass Window Panel", "Stained Glass", 350.00m, "Made-to-measure window panel in lead came, geometric design, about 50 x 80 cm."),
        Product("Tiffany-Style Lamp", "Stained Glass", 240.00m, "Table lamp with a handmade stained glass shade, 40 cm high."),
    ];

    public static QualityProduct Named(string name) => Products.Single(p => p.Name == name);

    private static QualityProduct Product(string name, string category, decimal price, string description) =>
        new(QualityIds.For(name), name, category, price, description);
}

internal sealed record QualityProduct(Guid Id, string Name, string Category, decimal Price, string Description)
{
    public string Text => $"{Name}. Category: {Category}. {Description}";
}
