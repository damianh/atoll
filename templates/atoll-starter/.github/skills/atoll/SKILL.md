---
name: atoll
description: Build and modify websites with Atoll, the .NET-native Astro-inspired framework (C# components, pages, layouts, islands, content collections, static site generation). Use when adding or changing pages, layouts, components, islands, Markdown content, endpoints, or atoll.json in an Atoll project.
---

# Building with Atoll

Atoll renders HTML on the server from plain C# classes and ships **zero JavaScript by default**. Interactive parts
are opt-in "islands". Sites run under ASP.NET Core (`dotnet run` / `atoll dev`) and are pre-rendered to static files
(`atoll build`).

Docs: <https://damianh.github.io/atoll/> — machine-readable index at
<https://damianh.github.io/atoll/llms.txt>, everything in one file at `/atoll/llms-full.txt`, and every docs page as
raw Markdown by appending `.md` to its URL (e.g. `/atoll/islands.md`). The
[cheat sheet](https://damianh.github.io/atoll/cheat-sheet.md) lists every attribute, base class and CLI command.

## Workflow

1. Make the change (see recipes below).
2. Verify: `atoll check --json` — validates `atoll.json`, content frontmatter and routes without writing output.
3. Build: `atoll build --json` — exit code `0` means success; stdout is a JSON report with pages and `diagnostics`.
4. Preview interactively with `atoll dev` (live reload, default <http://localhost:4321>).

Install the CLI with `dotnet tool install -g Atoll.Cli`. Every diagnostic has a stable code (`ATOLLnnnn`), a fix
`hint` and a `helpUrl`. Compiler warnings `ATOLL0nnn` come from Atoll's Roslyn analyzers (shipped in the `Atoll`
package) — fix them rather than suppressing them.

## Project layout (convention)

```
MySite/
├── Pages/                      # routable pages: IAtollPage + [PageRoute]
├── Layouts/                    # HTML shells: render the page with RenderSlotAsync()
├── Components/                 # reusable AtollComponent classes
├── Islands/                    # interactive components: VanillaJsIsland + one client directive
├── Content/<collection>/*.md   # Markdown with YAML frontmatter
├── public/                     # copied verbatim to output (island JS, images, fonts)
├── ContentConfig.cs            # IContentConfiguration — declares collections
├── atoll.json                  # site config (JSON schema referenced via "$schema")
└── Program.cs                  # builder.Services.AddAtoll(...); app.UseAtoll();
```

Pages, layouts, components and content configuration are discovered by reflection from the project assembly — no
manual route registration is needed.

## Recipes

### Page

```csharp
using Atoll.Components;
using Atoll.Routing;

[Layout(typeof(MainLayout))]
[PageRoute("/about")]
public sealed class AboutPage : AtollComponent, IAtollPage
{
    protected override Task RenderCoreAsync(RenderContext context)
    {
        WriteHtml("<h1>About</h1>");
        return Task.CompletedTask;
    }
}
```

- A page **must** implement `IAtollPage` **and** have `[PageRoute]`.
- Dynamic segments: `[PageRoute("/blog/[slug]")]` plus `[Parameter] public string Slug { get; set; } = "";`.
  Catch-all segments use `[...slug]`.
- Dynamic pages must also implement `IStaticPathsProvider.GetStaticPathsAsync()` so `atoll build` can enumerate them.
- Return a non-200 status by implementing `IPageStatusCodeProvider`.

### Layout

```csharp
using Atoll.Components;

public sealed class MainLayout : AtollComponent
{
    [Parameter] public string Title { get; set; } = "My Site";

    protected override async Task RenderCoreAsync(RenderContext context)
    {
        WriteHtml("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\" /><title>");
        WriteText(Title);
        WriteHtml("</title></head><body><main>");
        await RenderSlotAsync();            // the page body goes here
        WriteHtml("</main></body></html>");
    }
}
```

Page parameters with matching names (e.g. `Title`) flow to the layout. Layouts nest via `[Layout]` on a layout.
Markup-heavy layouts/components may use Razor slices (`AtollLayoutSlice<TModel>` / `AtollSlice<TModel>`).

### Component and composition

```csharp
public sealed class Card : AtollComponent
{
    [Parameter(Required = true)] public string Title { get; set; } = "";

    protected override Task RenderCoreAsync(RenderContext context)
    {
        WriteHtml("<div class=\"card\"><h2>");
        WriteText(Title);
        WriteHtml("</h2></div>");
        return Task.CompletedTask;
    }
}

// Inside another component:
await RenderAsync(ComponentRenderer.ToFragment<Card>(new Dictionary<string, object?> { ["Title"] = "Hi" }));
```

### Island (client-side interactivity)

```csharp
using Atoll.Components;
using Atoll.Islands;

[ClientVisible]   // or [ClientLoad], [ClientIdle], [ClientMedia("(max-width: 768px)")]
public sealed class Counter : VanillaJsIsland
{
    public override string ClientModuleUrl => "/scripts/counter.js";   // file lives in public/scripts/

    protected override Task RenderCoreAsync(RenderContext context)
    {
        WriteHtml("<button type=\"button\">0</button>");
        return Task.CompletedTask;
    }
}
```

```js
// public/scripts/counter.js
export default function init(element, props, slots, metadata) {
  const b = element.querySelector("button");
  b.addEventListener("click", () => (b.textContent = String(Number(b.textContent) + 1)));
}
```

Use exactly **one** client directive per island. Prefer `[ClientVisible]` / `[ClientIdle]` over `[ClientLoad]`.

### Content collection

```csharp
using System.ComponentModel.DataAnnotations;
using Atoll.Build.Content.Collections;

public sealed class PostSchema
{
    [Required] public string Title { get; set; } = "";
    [Required] public DateTime PubDate { get; set; }
    public bool Draft { get; set; }
}

public sealed class ContentConfig : IContentConfiguration
{
    public CollectionConfig Configure() =>
        new CollectionConfig("Content").AddCollection(ContentCollection.Define<PostSchema>("blog"));
}
```

Pages receive the query by declaring `[Parameter(Required = true)] public CollectionQuery Query { get; set; } = null!;`

```csharp
var posts = Query.GetCollection<PostSchema>("blog", e => !e.Data.Draft);
var entry = Query.GetEntry<PostSchema>("blog", Slug);
var rendered = Query.Render(entry!);   // rendered.Html, rendered.Headings
```

Frontmatter keys are camelCase versions of schema properties (`pubDate:` → `PubDate`). `[Required]` properties must
be present — `atoll check` reports violations with the file path.

### Scoped CSS

`[Styles(".card { padding: 1rem }")]` on a component scopes CSS to it; add `[GlobalStyle]` next to `[Styles(...)]` to
emit that CSS unscoped (resets, base typography).

### API endpoint

```csharp
[PageRoute("/api/posts")]
public sealed class PostsEndpoint : IAtollEndpoint
{
    public Task<AtollResponse> GetAsync(EndpointContext context) =>
        Task.FromResult(AtollResponse.Json(new[] { new { Id = 1 } }));
}
```

## Rules that prevent most mistakes

- `WriteText` HTML-escapes; `WriteHtml` does **not**. Never pass content or user data to `WriteHtml` — use
  `WriteText`, or `HtmlEncoder.Encode(...)` inside an interpolated `WriteHtml`.
- Don't hand-write `<script>` tags for interactivity; create an island.
- Static files (island JS, images) belong in `public/`; reference them with root-relative URLs (`/scripts/x.js`).
- `atoll.json` keys: `site`, `base`, `outDir`, `srcDir`, `publicDir`, `server{host,port}`,
  `build{minify,fingerprint,clean,concurrency,cache}`. Keep the `"$schema"` line so editors and `atoll check`
  validate it.
- Optional packages: `Atoll.Lagoon` (docs theme), `Atoll.Reef` (blog theme), `Atoll.Swell` (slides),
  `Atoll.Mermaid`, `Atoll.DrawIo`, `Atoll.Charts`, `Atoll.Giscus`, `Atoll.Annotations`.

## Tooling for agents

| Command | Purpose |
|---|---|
| `atoll check [--json]` | Validate config, content and routes without writing output |
| `atoll build [--json]` | Static build; non-zero exit code on failure |
| `atoll mcp` | Model Context Protocol server (stdio): check, build, routes, collections, entries, render_page, search_docs/get_doc |
| `atoll agent init` | (Re)write this skill and an `AGENTS.md` into a project |
