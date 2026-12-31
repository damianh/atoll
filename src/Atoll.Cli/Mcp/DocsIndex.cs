using System.Text.RegularExpressions;

namespace Atoll.Cli.Mcp;

/// <summary>
/// A searchable index of the Atoll documentation pages embedded in the CLI, so agents can look up APIs offline and
/// for the exact version of Atoll they are using.
/// </summary>
public sealed partial class DocsIndex
{
    private const string ResourcePrefix = "Atoll.Cli.Docs.";
    private const string SiteUrl = "https://damianh.github.io/atoll/";

    private DocsIndex(IReadOnlyList<DocPage> pages) => Pages = pages;

    /// <summary>Gets the indexed pages, ordered by slug.</summary>
    public IReadOnlyList<DocPage> Pages { get; }

    /// <summary>Gets the index of the documentation embedded in this assembly.</summary>
    public static DocsIndex Embedded { get; } = LoadEmbedded();

    /// <summary>
    /// Creates an index from raw Markdown pages.
    /// </summary>
    /// <param name="pages">Pairs of slug (e.g. <c>lagoon/llms-txt</c>) and Markdown content including frontmatter.</param>
    /// <returns>The index.</returns>
    public static DocsIndex Create(IEnumerable<(string Slug, string Markdown)> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return new DocsIndex(pages.Select(p => DocPage.Parse(p.Slug, p.Markdown)).OrderBy(p => p.Slug, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// Finds a page by slug or URL (case-insensitive; a leading or trailing <c>/</c> and a <c>.md</c> suffix are ignored).
    /// </summary>
    /// <param name="slug">The page slug, e.g. <c>content-collections</c>.</param>
    /// <returns>The page, or <c>null</c>.</returns>
    public DocPage? Find(string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);
        var normalized = slug.Trim();
        if (normalized.StartsWith(SiteUrl, StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[SiteUrl.Length..];
        }

        var hash = normalized.IndexOf('#');
        if (hash >= 0)
        {
            normalized = normalized[..hash];
        }

        normalized = normalized.Trim('/');
        if (normalized.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[..^3];
        }

        return Pages.FirstOrDefault(p => string.Equals(p.Slug, normalized, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Searches the documentation. Each section (a page split at its <c>##</c> headings) is scored by how many query
    /// terms it contains, with matches in titles and headings weighted higher.
    /// </summary>
    /// <param name="query">The search terms.</param>
    /// <param name="limit">The maximum number of results.</param>
    /// <returns>The best-matching sections, best first.</returns>
    public IReadOnlyList<DocSearchResult> Search(string query, int limit = 8)
    {
        ArgumentNullException.ThrowIfNull(query);
        var terms = WordRegex().Matches(query.ToLowerInvariant()).Select(m => m.Value).Where(t => t.Length > 1).Distinct().ToList();
        if (terms.Count == 0)
        {
            return [];
        }

        var results = new List<DocSearchResult>();
        foreach (var page in Pages)
        {
            var title = page.Title.ToLowerInvariant();
            foreach (var section in page.Sections)
            {
                var body = section.Text.ToLowerInvariant();
                var heading = (section.Heading ?? "").ToLowerInvariant();
                double score = 0;
                var matched = 0;
                foreach (var term in terms)
                {
                    var occurrences = CountOccurrences(body, term);
                    var inHeading = heading.Contains(term, StringComparison.Ordinal);
                    var inTitle = title.Contains(term, StringComparison.Ordinal);
                    if (occurrences == 0 && !inHeading && !inTitle)
                    {
                        continue;
                    }

                    matched++;
                    score += Math.Min(occurrences, 5) + (inHeading ? 4 : 0) + (inTitle ? 3 : 0);
                }

                if (matched == 0)
                {
                    continue;
                }

                // Sections matching every term rank above sections matching only some.
                score *= (double)matched / terms.Count;
                results.Add(new DocSearchResult(
                    page.Slug,
                    page.Title,
                    section.Heading,
                    page.Url + (section.Anchor is null ? "" : "#" + section.Anchor),
                    Snippet(section.Text, terms),
                    Math.Round(score, 2)));
            }
        }

        return results
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Slug, StringComparer.Ordinal)
            .Take(Math.Max(1, limit))
            .ToList();
    }

    private static int CountOccurrences(string text, string term)
    {
        var count = 0;
        for (var index = text.IndexOf(term, StringComparison.Ordinal);
             index >= 0;
             index = text.IndexOf(term, index + term.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string Snippet(string text, IReadOnlyList<string> terms)
    {
        var flat = WhitespaceRegex().Replace(text, " ").Trim();
        var index = terms
            .Select(t => flat.IndexOf(t, StringComparison.OrdinalIgnoreCase))
            .Where(i => i >= 0)
            .DefaultIfEmpty(0)
            .Min();
        var start = Math.Max(0, index - 80);
        var length = Math.Min(280, flat.Length - start);
        return (start > 0 ? "…" : "") + flat.Substring(start, length) + (start + length < flat.Length ? "…" : "");
    }

    private static DocsIndex LoadEmbedded()
    {
        var assembly = typeof(DocsIndex).Assembly;
        var pages = new List<(string, string)>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            var slug = name[ResourcePrefix.Length..^".md".Length].Replace('\\', '/');
            pages.Add((slug, reader.ReadToEnd()));
        }

        return Create(pages);
    }

    [GeneratedRegex(@"[\p{L}\p{N}_]+")]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}

/// <summary>A documentation page.</summary>
public sealed partial class DocPage
{
    private DocPage(string slug, string title, string description, string markdown, IReadOnlyList<DocSection> sections)
    {
        Slug = slug;
        Title = title;
        Description = description;
        Markdown = markdown;
        Sections = sections;
    }

    /// <summary>Gets the slug, e.g. <c>content-collections</c> or <c>lagoon/llms-txt</c>.</summary>
    public string Slug { get; }

    /// <summary>Gets the page title.</summary>
    public string Title { get; }

    /// <summary>Gets the page description.</summary>
    public string Description { get; }

    /// <summary>Gets the page Markdown without frontmatter.</summary>
    public string Markdown { get; }

    /// <summary>Gets the published URL of the page.</summary>
    public string Url => "https://damianh.github.io/atoll/" + Slug + "/";

    internal IReadOnlyList<DocSection> Sections { get; }

    internal static DocPage Parse(string slug, string content)
    {
        var normalized = content.Replace("\r\n", "\n");
        var title = slug;
        var description = "";
        var body = normalized;
        var frontmatter = FrontmatterRegex().Match(normalized);
        if (frontmatter.Success)
        {
            body = normalized[frontmatter.Length..];
            foreach (var line in frontmatter.Groups[1].Value.Split('\n'))
            {
                var colon = line.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                var key = line[..colon].Trim();
                var value = line[(colon + 1)..].Trim().Trim('"', '\'');
                if (key == "title")
                {
                    title = value;
                }
                else if (key == "description")
                {
                    description = value;
                }
            }
        }

        body = body.Trim();
        var sections = new List<DocSection>();
        string? heading = null;
        var current = new List<string>();
        var inFence = false;
        foreach (var line in body.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
            }

            if (!inFence && line.StartsWith("## ", StringComparison.Ordinal))
            {
                sections.Add(new DocSection(heading, string.Join('\n', current)));
                heading = line[3..].Trim();
                current = [];
                continue;
            }

            current.Add(line);
        }

        sections.Add(new DocSection(heading, string.Join('\n', current)));
        return new DocPage(
            slug,
            title,
            description,
            body,
            sections.Where(s => s.Heading is not null || s.Text.Trim().Length > 0).ToList());
    }

    [GeneratedRegex(@"\A---\n(.*?)\n---\n", RegexOptions.Singleline)]
    private static partial Regex FrontmatterRegex();
}

/// <summary>A section of a documentation page, split at <c>##</c> headings.</summary>
/// <param name="Heading">The heading, or <c>null</c> for the introduction.</param>
/// <param name="Text">The section text.</param>
internal sealed partial record DocSection(string? Heading, string Text)
{
    /// <summary>Gets the heading anchor (slugified heading), or <c>null</c>.</summary>
    public string? Anchor => Heading is null
        ? null
        : AnchorRegex().Replace(Heading.ToLowerInvariant().Replace("`", ""), "-").Trim('-');

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex AnchorRegex();
}

/// <summary>A documentation search hit.</summary>
/// <param name="Slug">The page slug (pass to <c>get_doc</c>).</param>
/// <param name="Title">The page title.</param>
/// <param name="Section">The matching section heading, or <c>null</c> for the page introduction.</param>
/// <param name="Url">The published URL of the section.</param>
/// <param name="Snippet">Text around the first match.</param>
/// <param name="Score">The relevance score.</param>
public sealed record DocSearchResult(string Slug, string Title, string? Section, string Url, string Snippet, double Score);
