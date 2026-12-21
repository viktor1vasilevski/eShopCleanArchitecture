namespace eShopMonolith.SearchQualityTests;

/// <summary>
/// A small shop, written as <c>ProductSearchText</c> writes a product ("Name. Category: X. Description"), embedded once
/// per run. Changing it changes the measurements: keep it stable.
/// </summary>
internal static class QualityCatalog
{
    public static readonly IReadOnlyList<(string Name, string Text)> Products =
    [
        Product("Wool winter jacket", "Clothing", "Thick wool jacket with a hood, lined for cold days."),
        Product("Knitted scarf", "Clothing", "Soft merino scarf, long enough to wrap twice."),
        Product("Cotton T-shirt", "Clothing", "Light short-sleeved shirt for summer."),
        Product("Rain boots", "Shoes", "Waterproof rubber boots for wet weather."),
        Product("Running shoes", "Shoes", "Light, cushioned shoes for jogging and the gym."),
        Product("Cast iron frying pan", "Kitchen", "A 28 cm pan that keeps the heat evenly, for steaks and pancakes."),
        Product("Chef's knife", "Kitchen", "A 20 cm stainless steel knife for vegetables and meat."),
        Product("Electric kettle", "Kitchen", "Boils 1.7 litres of water in three minutes."),
        Product("Espresso machine", "Kitchen", "Makes espresso and cappuccino, with a milk frother."),
        Product("Tomato seeds", "Garden", "Seeds for cherry tomatoes; sow indoors in March."),
        Product("Garden hose", "Garden", "A 25 m flexible hose with a spray nozzle."),
        Product("Pruning shears", "Garden", "Sharp secateurs for roses and small branches."),
        Product("Desk lamp", "Home", "LED lamp with an adjustable arm and warm light."),
        Product("Scented candle", "Home", "Vanilla candle that burns for 40 hours."),
        Product("Wireless headphones", "Electronics", "Noise-cancelling over-ear headphones, 30 hours of battery."),
        Product("Phone charger", "Electronics", "A 30 W USB-C fast charger."),
        Product("Yoga mat", "Sports", "Non-slip 6 mm mat for yoga and stretching."),
        Product("Camping tent", "Sports", "A tent for two people that sets up in five minutes."),
        Product("Children's picture book", "Books", "Illustrated bedtime stories for ages 3 to 6."),
        Product("Balkan cookbook", "Books", "120 recipes from North Macedonia, Serbia and Greece."),
    ];

    private static (string Name, string Text) Product(string name, string category, string description) =>
        (name, $"{name}. Category: {category}. {description}");
}
