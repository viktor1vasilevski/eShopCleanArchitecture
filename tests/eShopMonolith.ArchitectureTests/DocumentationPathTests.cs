using System.Text.RegularExpressions;

namespace eShopMonolith.ArchitectureTests;

/// <summary>
/// The docs – above all <c>docs/study-guide.md</c> – send the reader to files in the repository. A renamed or deleted
/// file must not leave a dead link behind, so every link and every path the docs name must exist.
/// <para>
/// Checked: <c>README.md</c>, <c>CLAUDE.md</c> and <c>docs/**/*.md</c>. Not checked: the phase plans in
/// <c>docs/prompts/</c> (a record of their time – they name files as they were then), links to the web, anchors
/// (<c>#…</c>), links that leave this repository (eShopAzure) and paths in build output (<c>bin/</c>, <c>obj/</c>).
/// </para>
/// </summary>
public sealed partial class DocumentationPathTests
{
    internal static readonly string Root = FindRepositoryRoot();

    [Fact]
    public void There_are_documents_to_check()
    {
        Assert.Contains(Documents(), d => d.EndsWith("study-guide.md", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_relative_link_in_the_docs_points_to_an_existing_file_or_folder()
    {
        var offenders =
            from document in Documents()
            from line in Lines(document)
            from Match link in MarkdownLink().Matches(line.Text)
            let target = link.Groups["target"].Value.Split('#')[0]
            where target.Length > 0 && !target.Contains("://", StringComparison.Ordinal) && !target.StartsWith("mailto:", StringComparison.Ordinal)
            let full = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(document)!, Uri.UnescapeDataString(target)))
            where full.StartsWith(Root, StringComparison.OrdinalIgnoreCase) && !Exists(full)
            select $"{Relative(document)}:{line.Number}: {target}";

        Layers.AssertNone(offenders, "A link in the docs points to nothing (renamed or deleted?):");
    }

    [Fact]
    public void Every_repository_path_named_in_the_docs_exists()
    {
        var offenders =
            from document in Documents()
            from line in Lines(document)
            from Match path in RepositoryPath().Matches(line.Text)
            let value = path.Value.TrimEnd('.')
            where !IsBuildOutput(value) && !Exists(Path.Combine(Root, value))
            select $"{Relative(document)}:{line.Number}: {value}";

        Layers.AssertNone(offenders, "A path named in the docs does not exist (renamed or deleted?):");
    }

    private static IEnumerable<string> Documents()
    {
        var prompts = Path.Combine(Root, "docs", "prompts") + Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Where(p => !p.StartsWith(prompts, StringComparison.OrdinalIgnoreCase))
            .Append(Path.Combine(Root, "README.md"))
            .Append(Path.Combine(Root, "CLAUDE.md"))
            .Order(StringComparer.Ordinal);
    }

    private static IEnumerable<(string Text, int Number)> Lines(string document) =>
        File.ReadAllLines(document).Select((text, index) => (text, index + 1));

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    // bin/ and obj/ are made by a build and depend on its configuration: a path there (e.g. the Playwright script of
    // the browser tests) existed after a local Debug build and not on the agent, which builds Release.
    private static bool IsBuildOutput(string path) =>
        path.Contains("/bin/", StringComparison.Ordinal) || path.Contains("/obj/", StringComparison.Ordinal);

    private static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static string FindRepositoryRoot()
    {
        // Walk up from the test's bin folder to the folder with the solution file.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "eShopMonolith.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("The repository root (eShopMonolith.slnx) was not found.");
    }

    /// <summary><c>[text](target)</c> – the target up to a space (a title) or the closing bracket.</summary>
    [GeneratedRegex(@"\]\((?<target>[^)\s]+)")]
    private static partial Regex MarkdownLink();

    /// <summary>
    /// A path from the repository root such as <c>src/eShopMonolith.Web/Program.cs</c>. Not when it is part of a longer
    /// path (<c>../src/…</c> is a link, checked above) or of a word.
    /// </summary>
    [GeneratedRegex(@"(?<![\w./-])(?:src|tests|infra|scripts)/[\w./-]*")]
    private static partial Regex RepositoryPath();
}
