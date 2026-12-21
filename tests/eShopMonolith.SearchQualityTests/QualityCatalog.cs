namespace eShopMonolith.SearchQualityTests;

/// <summary>
/// The dev shop's catalog, written as <c>ProductSearchText</c> writes a product ("Name. Category: X. Description"),
/// embedded once per run. Changing it changes the measurements: keep it in step with the shop.
/// </summary>
internal static class QualityCatalog
{
    public static readonly IReadOnlyList<(string Name, string Text)> Products =
    [
        Product("Byzantine Art", "Books", "An overview of Byzantine painting, mosaics and architecture, paperback, 280 pages."),
        Product("History of Ohrid", "Books", "Illustrated history of Ohrid from antiquity to the present, hardcover, 320 pages."),
        Product("Iconography Handbook", "Books", "Practical guide to icon painting: boards, gesso, gilding and egg tempera, step by step."),
        Product("Introduction to Philosophy", "Books", "A clear introduction to the main questions and thinkers of Western philosophy, paperback."),
        Product("Macedonian Frescoes", "Books", "Photo album of medieval frescoes from Macedonian churches and monasteries, hardcover."),
        Product("Christ Pantocrator Icon", "Icons", "Christ Pantocrator after the Byzantine model, egg tempera and gold leaf on wood, 35 x 45 cm."),
        Product("St. Clement of Ohrid Icon", "Icons", "St. Clement of Ohrid holding a scroll, egg tempera on wood, 20 x 25 cm."),
        Product("St. George Icon", "Icons", "St. George slaying the dragon, egg tempera on wood, 25 x 30 cm."),
        Product("St. Nicholas Icon", "Icons", "St. Nicholas the Wonderworker, egg tempera on wood, 20 x 25 cm."),
        Product("Virgin Hodegetria Icon", "Icons", "The Mother of God pointing to Christ, egg tempera and gold leaf on linden wood, 30 x 40 cm."),
        Product("Beeswax Candle", "Souvenirs", "Hand-rolled candle of pure beeswax, about 8 hours burning time."),
        Product("Carved Wooden Box", "Souvenirs", "Walnut box with hand-carved ornament in the Ohrid woodcarving tradition, 20 x 12 cm."),
        Product("Ceramic Plate", "Souvenirs", "Hand-painted decorative ceramic plate with a traditional motif, 25 cm."),
        Product("Ohrid Pearl Necklace", "Souvenirs", "Necklace with traditional Ohrid pearls, handmade, silver clasp."),
        Product("St. John at Kaneo Magnet", "Souvenirs", "Fridge magnet with the Church of St. John at Kaneo above Lake Ohrid."),
        Product("Floral Stained Glass Panel", "Stained Glass", "Hanging panel with a floral motif, copper-foil technique, 30 x 30 cm."),
        Product("Stained Glass Cross", "Stained Glass", "Byzantine-style cross in red, blue and gold glass, Tiffany technique, 25 x 35 cm."),
        Product("Stained Glass Pendant", "Stained Glass", "Small sun catcher pendant in coloured glass with a hanging chain, 10 cm."),
        Product("Stained Glass Window Panel", "Stained Glass", "Made-to-measure window panel in lead came, geometric design, about 50 x 80 cm."),
        Product("Tiffany-Style Lamp", "Stained Glass", "Table lamp with a handmade stained glass shade, 40 cm high."),
    ];

    private static (string Name, string Text) Product(string name, string category, string description) =>
        (name, $"{name}. Category: {category}. {description}");
}
