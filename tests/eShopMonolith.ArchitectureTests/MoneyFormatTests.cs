using System.Text.RegularExpressions;
using static eShopMonolith.ArchitectureTests.Layers;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// Every amount goes through <c>ShopCurrency.Format</c>. A page that formats a number by itself ("N2") would show a
/// price without its currency, and nobody would notice.
/// </summary>
public sealed partial class MoneyFormatTests
{
    private static readonly string Source = Path.Combine(DocumentationPathTests.Root, "src");

    [Fact]
    public void Amounts_are_formatted_only_by_ShopCurrency()
    {
        var files = Directory.EnumerateFiles(Source, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".cshtml", StringComparison.Ordinal))
            .Where(f => !Path.GetRelativePath(Source, f).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(f => Path.GetFileName(f) != "ShopCurrency.cs")
            .ToList();
        Assert.NotEmpty(files);

        var offenders =
            from file in files
            from line in File.ReadLines(file).Select((text, i) => (Text: text, Number: i + 1))
            where MoneyFormat().IsMatch(line.Text)
            select $"{Path.GetRelativePath(Source, file)}:{line.Number}";

        AssertNone(offenders, "Show an amount with ShopCurrency.Format(...), so it always has its currency.");
    }

    [GeneratedRegex("""[":][NC]2["}]""")]
    private static partial Regex MoneyFormat();
}
