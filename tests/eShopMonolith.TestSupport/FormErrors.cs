using System.Net;
using System.Text.RegularExpressions;

namespace eShopMonolith.TestSupport;

/// <summary>Reads the errors a form page shows, so a test can tell which field an error went to.</summary>
public static partial class FormErrors
{
    /// <summary>The message next to <paramref name="field"/>; empty when the field shows none.</summary>
    public static string Of(string html, string field)
    {
        var match = Regex.Match(
            html, $"""<span[^>]*data-valmsg-for="{Regex.Escape(field)}"[^>]*>([^<]*)</span>""", RegexOptions.None, TimeSpan.FromSeconds(1));
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : string.Empty;
    }

    /// <summary>The messages at the top of the form (the validation summary).</summary>
    public static IReadOnlyList<string> AtTheTop(string html)
    {
        var summary = SummaryRegex().Match(html);
        return summary.Success
            ? [.. ItemRegex().Matches(summary.Groups[1].Value).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value))]
            : [];
    }

    [GeneratedRegex("""<div[^>]*validation-summary-errors[^>]*>(.*?)</div>""", RegexOptions.Singleline)]
    private static partial Regex SummaryRegex();

    [GeneratedRegex("<li>(.*?)</li>", RegexOptions.Singleline)]
    private static partial Regex ItemRegex();
}
