using System.Diagnostics;
using System.Text;
using Atoll.Build.Content.Collections;

namespace Atoll.Lagoon.LlmsTxt;

/// <summary>
/// Generates <c>llms.txt</c> and <c>llms-full.txt</c> files from content collections following
/// the <see href="https://llmstxt.org/">llms.txt specification</see>.
/// Follows the caller-orchestrated post-processing pattern used by <c>LagoonSearchIndexGenerator</c>
/// and <c>LagoonRedirectGenerator</c> — call this after <c>StaticSiteGenerator.GenerateAsync</c>.
/// </summary>
/// <remarks>
/// <para>
/// The generated <c>llms.txt</c> file is a concise markdown index of all documentation pages,
/// structured with an H1 title, optional blockquote summary, and H2-grouped link lists.
/// AI agents can fetch this single file to understand the available documentation.
/// </para>
/// <para>
/// When documents provide <see cref="LlmsTxtDocumentInput.MarkdownBody"/>, an additional
/// <c>llms-full.txt</c> file is generated with the full content of every page inlined —
/// suitable for ingestion into an LLM context window.
/// </para>
/// Usage:
/// <code>
/// var generator = new LlmsTxtGenerator(outputDirectory);
/// var result = await generator.GenerateAsync(query, config);
/// Console.WriteLine($"  LLMs:    {result.DocumentCount} documents exported");
/// </code>
/// </remarks>
public sealed class LlmsTxtGenerator
{
    private readonly string _outputDirectory;

    /// <summary>
    /// Initializes a new instance of <see cref="LlmsTxtGenerator"/>.
    /// </summary>
    /// <param name="outputDirectory">The SSG output directory where <c>llms.txt</c> will be written.</param>
    public LlmsTxtGenerator(string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(outputDirectory);
        _outputDirectory = outputDirectory;
    }

    /// <summary>
    /// Gets or sets the site base path (e.g. <c>/docs</c>) prefixed to every link in <c>llms.txt</c>,
    /// so links resolve when the site is hosted under a sub-path. Defaults to an empty string (root).
    /// </summary>
    public string BasePath { get; init; } = "";

    /// <summary>
    /// Gets or sets whether a raw Markdown copy of each document that has a
    /// <see cref="LlmsTxtDocumentInput.MarkdownBody"/> is written next to its HTML page
    /// (<c>/guide/</c> → <c>/guide.md</c>), following the llms.txt convention of serving clean Markdown at the
    /// page URL with <c>.md</c> appended. When enabled, <c>llms.txt</c> links point at these Markdown files.
    /// Defaults to <c>true</c>.
    /// </summary>
    public bool WriteMarkdownPages { get; init; } = true;

    /// <summary>
    /// Generates <c>llms.txt</c> (and optionally <c>llms-full.txt</c>) from documents provided
    /// by the <paramref name="configuration"/> and writes them to the output directory.
    /// </summary>
    /// <param name="query">The content collection query for accessing content entries.</param>
    /// <param name="configuration">The LLM export configuration that provides site info and documents.</param>
    /// <param name="cancellationToken">A token to cancel the generation operation.</param>
    /// <returns>A <see cref="LlmsTxtGenerationResult"/> with stats about the generated files.</returns>
    public async Task<LlmsTxtGenerationResult> GenerateAsync(
        CollectionQuery query,
        ILlmsTxtConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(configuration);

        var sw = Stopwatch.StartNew();

        var siteInfo = configuration.GetSiteInfo();
        var documents = configuration.GetDocuments(query).ToList();

        return await WriteAsync(siteInfo, documents, sw, cancellationToken);
    }

    /// <summary>
    /// Generates <c>llms.txt</c> (and optionally <c>llms-full.txt</c>) from an explicit list
    /// of documents with the given site info.
    /// </summary>
    /// <param name="siteInfo">The site title and optional description.</param>
    /// <param name="documents">The documents to include in the output.</param>
    /// <param name="cancellationToken">A token to cancel the generation operation.</param>
    /// <returns>A <see cref="LlmsTxtGenerationResult"/> with stats about the generated files.</returns>
    public async Task<LlmsTxtGenerationResult> GenerateAsync(
        LlmsTxtSiteInfo siteInfo,
        IEnumerable<LlmsTxtDocumentInput> documents,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(siteInfo);
        ArgumentNullException.ThrowIfNull(documents);

        var sw = Stopwatch.StartNew();

        return await WriteAsync(siteInfo, documents.ToList(), sw, cancellationToken);
    }

    private async Task<LlmsTxtGenerationResult> WriteAsync(
        LlmsTxtSiteInfo siteInfo,
        IReadOnlyList<LlmsTxtDocumentInput> documents,
        Stopwatch sw,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_outputDirectory);

        var markdownPageCount = 0;
        if (WriteMarkdownPages)
        {
            foreach (var doc in documents)
            {
                if (doc.MarkdownBody is null)
                {
                    continue;
                }

                var path = Path.Combine(_outputDirectory, GetMarkdownPagePath(doc.Href).TrimStart('/'));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, BuildMarkdownPage(doc), Utf8NoBom, cancellationToken);
                markdownPageCount++;
            }
        }

        var llmsTxtPath = Path.Combine(_outputDirectory, "llms.txt");
        var llmsTxtContent = BuildLlmsTxt(siteInfo, documents, BasePath, WriteMarkdownPages);
        await File.WriteAllTextAsync(llmsTxtPath, llmsTxtContent, Utf8NoBom, cancellationToken);

        string? llmsFullTxtPath = null;
        if (documents.Any(d => d.MarkdownBody is not null))
        {
            llmsFullTxtPath = Path.Combine(_outputDirectory, "llms-full.txt");
            var llmsFullContent = BuildLlmsFullTxt(siteInfo, documents);
            await File.WriteAllTextAsync(llmsFullTxtPath, llmsFullContent, Utf8NoBom, cancellationToken);
        }

        sw.Stop();
        return new LlmsTxtGenerationResult(documents.Count, llmsTxtPath, llmsFullTxtPath, sw.Elapsed)
        {
            MarkdownPageCount = markdownPageCount,
        };
    }

    /// <summary>
    /// Maps a page href to the site-relative path of its Markdown copy:
    /// <c>/guide/</c> → <c>/guide.md</c>, <c>/</c> → <c>/index.md</c>.
    /// </summary>
    internal static string GetMarkdownPagePath(string href)
    {
        var trimmed = href.Split('#', '?')[0].Trim('/');
        return "/" + (trimmed.Length == 0 ? "index" : trimmed) + ".md";
    }

    internal static string BuildMarkdownPage(LlmsTxtDocumentInput doc)
    {
        var sb = new StringBuilder();
        sb.Append("# ").AppendLine(doc.Title);
        if (!string.IsNullOrWhiteSpace(doc.Description))
        {
            sb.AppendLine();
            sb.Append("> ").AppendLine(doc.Description);
        }

        sb.AppendLine();
        sb.AppendLine(doc.MarkdownBody!.TrimEnd());
        return sb.ToString();
    }

    /// <summary>
    /// Builds the <c>llms.txt</c> index content following the llms.txt specification:
    /// H1 title, optional blockquote, H2-grouped link lists.
    /// </summary>
    internal static string BuildLlmsTxt(LlmsTxtSiteInfo siteInfo, IReadOnlyList<LlmsTxtDocumentInput> documents)
        => BuildLlmsTxt(siteInfo, documents, "", false);

    /// <summary>
    /// Builds the <c>llms.txt</c> index content, prefixing links with <paramref name="basePath"/> and
    /// linking to Markdown copies of pages when <paramref name="linkMarkdownPages"/> is set.
    /// </summary>
    internal static string BuildLlmsTxt(
        LlmsTxtSiteInfo siteInfo,
        IReadOnlyList<LlmsTxtDocumentInput> documents,
        string basePath,
        bool linkMarkdownPages)
    {
        var prefix = basePath.TrimEnd('/');
        var sb = new StringBuilder();

        // H1 title
        sb.Append("# ").AppendLine(siteInfo.Title);

        // Optional blockquote summary
        if (!string.IsNullOrWhiteSpace(siteInfo.Description))
        {
            sb.AppendLine();
            sb.Append("> ").AppendLine(siteInfo.Description);
        }

        // Group documents by section
        var grouped = GroupBySection(documents);

        foreach (var (section, docs) in grouped)
        {
            sb.AppendLine();
            sb.Append("## ").AppendLine(section);
            sb.AppendLine();

            foreach (var doc in docs)
            {
                                var href = linkMarkdownPages && doc.MarkdownBody is not null
                    ? GetMarkdownPagePath(doc.Href)
                    : doc.Href;
                if (href.StartsWith('/'))
                {
                    href = prefix + href;
                }

                sb.Append("- [").Append(doc.Title).Append("](").Append(href).Append(')');

                if (!string.IsNullOrWhiteSpace(doc.Description))
                {
                    sb.Append(": ").Append(doc.Description);
                }

                sb.AppendLine();
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Builds the <c>llms-full.txt</c> content: same header as <c>llms.txt</c> but with each
    /// document's full markdown body inlined below its heading.
    /// </summary>
    internal static string BuildLlmsFullTxt(LlmsTxtSiteInfo siteInfo, IReadOnlyList<LlmsTxtDocumentInput> documents)
    {
        var sb = new StringBuilder();

        // H1 title
        sb.Append("# ").AppendLine(siteInfo.Title);

        // Optional blockquote summary
        if (!string.IsNullOrWhiteSpace(siteInfo.Description))
        {
            sb.AppendLine();
            sb.Append("> ").AppendLine(siteInfo.Description);
        }

        // Each document as a section with its full content
        foreach (var doc in documents)
        {
            sb.AppendLine();
            sb.Append("## ").AppendLine(doc.Title);
            sb.AppendLine();

            if (!string.IsNullOrWhiteSpace(doc.Description))
            {
                sb.AppendLine(doc.Description);
                sb.AppendLine();
            }

            if (!string.IsNullOrWhiteSpace(doc.MarkdownBody))
            {
                sb.AppendLine(doc.MarkdownBody.TrimEnd());
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Groups documents by their <see cref="LlmsTxtDocumentInput.Section"/> property.
    /// Documents without a section are placed under a "Documentation" default group.
    /// </summary>
    internal static IReadOnlyList<(string Section, IReadOnlyList<LlmsTxtDocumentInput> Documents)> GroupBySection(
        IReadOnlyList<LlmsTxtDocumentInput> documents)
    {
        const string defaultSection = "Documentation";

        var groups = new List<(string Section, IReadOnlyList<LlmsTxtDocumentInput> Documents)>();
        var sectionOrder = new List<string>();
        var sectionMap = new Dictionary<string, List<LlmsTxtDocumentInput>>(StringComparer.Ordinal);

        foreach (var doc in documents)
        {
            var section = string.IsNullOrWhiteSpace(doc.Section) ? defaultSection : doc.Section;

            if (!sectionMap.TryGetValue(section, out var list))
            {
                list = [];
                sectionMap[section] = list;
                sectionOrder.Add(section);
            }

            list.Add(doc);
        }

        foreach (var section in sectionOrder)
        {
            groups.Add((section, sectionMap[section]));
        }

        return groups;
    }

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
}
