using System.Text.RegularExpressions;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// The Content Security Policy (<c>SecurityHeaders</c>) allows only code and styles from our own files. A view that
/// breaks this does not fail on the server – the browser just silently ignores the script or style. This test makes it
/// fail loudly in the build instead: JavaScript goes to <c>wwwroot/js</c>, styles to <c>wwwroot/css</c>, confirm
/// dialogs use <c>data-confirm</c>.
/// </summary>
public sealed partial class RazorContentSecurityPolicyTests
{
    private static readonly string[] Views = FindViews();

    [Fact]
    public void There_are_views_to_check()
    {
        Assert.True(Views.Length > 50, $"Found only {Views.Length} views – is the path to the Web project right?");
    }

    [Fact]
    public void Views_have_no_inline_scripts()
    {
        AssertNoMatch(InlineScript(), "<script> without src (move the code to wwwroot/js)");
    }

    [Fact]
    public void Views_have_no_inline_event_handlers()
    {
        AssertNoMatch(EventHandlerAttribute(), "on…= attribute (use addEventListener in a .js file, or data-confirm)");
    }

    [Fact]
    public void Views_have_no_inline_styles()
    {
        AssertNoMatch(StyleAttributeOrBlock(), "style attribute or <style> block (use a CSS class)");
    }

    private static void AssertNoMatch(Regex pattern, string what)
    {
        var offenders =
            from path in Views
            let lines = File.ReadAllLines(path)
            from line in lines.Select((text, index) => (text, number: index + 1))
            where pattern.IsMatch(line.text)
            select $"{Path.GetFileName(path)}:{line.number}: {line.text.Trim()}";

        Layers.AssertNone(offenders, $"The Content Security Policy blocks inline code – found {what}:");
    }

    private static string[] FindViews()
    {
        // Walk up from the test's bin folder to the repository root (the folder with the solution file).
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "eShopMonolith.slnx")))
            directory = directory.Parent;

        if (directory is null)
            return [];

        var web = Path.Combine(directory.FullName, "src", "eShopMonolith.Web");
        return [.. Directory.EnumerateFiles(web, "*.cshtml", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))];
    }

    [GeneratedRegex(@"<script(?![^>]*\bsrc\s*=)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InlineScript();

    [GeneratedRegex(@"\son[a-z]+\s*=\s*[""']", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandlerAttribute();

    [GeneratedRegex(@"\sstyle\s*=|<style[\s>]", RegexOptions.IgnoreCase)]
    private static partial Regex StyleAttributeOrBlock();
}
