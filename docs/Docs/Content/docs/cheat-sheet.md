---
title: Cheat Sheet
description: Every Atoll attribute, base class, interface and CLI command on one page.
order: 20
section: Reference
---

# Cheat Sheet

A one-page reference of Atoll's public surface — handy for humans and for AI coding agents. Every docs page is also
available as raw Markdown by appending `.md` to its URL, and the whole site is indexed in [`llms.txt`](https://damianh.github.io/atoll/llms.txt).

## Attributes

| Attribute | Namespace | Applies to | Purpose |
|---|---|---|---|
| `[PageRoute("/path")]` | `Atoll.Routing` | page / endpoint | URL pattern. `[param]` = dynamic segment, `[...param]` = catch-all |
| `[Layout(typeof(T))]` | `Atoll.Components` | page / layout | Wrap the component in layout `T` (layouts can nest) |
| `[Parameter]`, `[Parameter(Required = true)]` | `Atoll.Components` | property | Declare a component prop; route params and service props (e.g. `Query`) bind by name |
| `[ClientLoad]` | `Atoll.Islands` | island | Hydrate immediately on page load |
| `[ClientIdle]` | `Atoll.Islands` | island | Hydrate when the browser is idle |
| `[ClientVisible]`, `[ClientVisible(RootMargin = "200px")]` | `Atoll.Islands` | island | Hydrate when scrolled into view |
| `[ClientMedia("(max-width: 768px)")]` | `Atoll.Islands` | island | Hydrate when the media query matches |
| `[Styles("css")]` | `Atoll.Css` | component | Component-scoped CSS (`:where(.atoll-HASH)`) |
| `[GlobalStyle]` | `Atoll.Css` | component with `[Styles]` | Emit that component's CSS unscoped |

An island must have **exactly one** client directive.

## Base classes

| Type | Use for |
|---|---|
| `AtollComponent` | Every component, layout and page. Override `RenderCoreAsync(RenderContext)` |
| `VanillaJsIsland` | Island whose JS module exports `default function init(element, props, slots, metadata)`. Override `ClientModuleUrl` |
| `WebComponentIsland` | Island rendered as a custom element. Override `TagName` and `ClientModuleUrl` |
| `AtollSlice` / `AtollSlice<TModel>` | Razor (`.cshtml`) template for a component |
| `AtollLayoutSlice` / `AtollLayoutSlice<TModel>` | Razor template for a layout (`RenderBodyAsync()`) |
| `AtollPageSlice` / `AtollPageSlice<TModel>` | Razor-authored page |
| `AtollIslandSlice` / `AtollIslandSlice<TModel>` | Razor-authored island |

## Interfaces

| Interface | Implement to… |
|---|---|
| `IAtollPage` | Make a component routable (requires `[PageRoute]`) |
| `IStaticPathsProvider` | Enumerate concrete paths of a dynamic route for `atoll build` (`GetStaticPathsAsync`) |
| `IPageStatusCodeProvider` | Return a non-200 status (`ResponseStatusCode`) |
| `IAtollEndpoint` | Return JSON/text/redirects instead of HTML (`GetAsync`, `PostAsync`, …) |
| `IContentConfiguration` | Declare content collections (`Configure()` → `CollectionConfig`) |
| `IIslandAssetProvider` | Ship island JS from a library package |

## Rendering API (inside `RenderCoreAsync`)

| Member | Description |
|---|---|
| `WriteHtml(string)` | Write trusted HTML **without** escaping |
| `WriteText(string)` | Write text, HTML-escaped |
| `HtmlEncoder.Encode(string)` | Escape a value for use inside `WriteHtml($"...")` |
| `await RenderSlotAsync()` / `RenderSlotAsync("name")` | Render the default / a named slot |
| `await RenderAsync(fragment)` | Render a `RenderFragment` |
| `ComponentRenderer.ToFragment<T>(props)` | Create a fragment for child component `T` with a props dictionary |

## Content collections

| Member | Description |
|---|---|
| `new CollectionConfig("Content").AddCollection(ContentCollection.Define<TSchema>("blog"))` | Declare `Content/blog/*.md` with frontmatter schema `TSchema` |
| `.FromDirectory("../path")`, `.WithPrefix("/guides")` | Custom source directory / URL prefix |
| `Query.GetCollection<T>("blog", e => !e.Data.Draft)` | All entries, optionally filtered |
| `Query.GetEntry<T>("blog", slug)` | One entry by slug (or `null`) |
| `Query.Render(entry)` | `RenderedContent` with `.Html` and `.Headings` |
| `Query.GetCollectionPrefix("blog")` | URL prefix for building links |

Frontmatter keys are the camelCase names of schema properties; `[Required]` (DataAnnotations) properties must be set.

## Endpoint responses

`AtollResponse.Json(data[, status])`, `.Text(content)`, `.Html(content)`, `.Redirect(url)`, `.NotFound()`.
Unimplemented HTTP methods return `405` automatically.

## Hosting

```csharp
builder.Services.AddAtoll(options => options.Assemblies.Add(typeof(Program).Assembly));
app.UseAtoll();
```

## CLI (`dotnet tool install -g Atoll.Cli`)

| Command | Description |
|---|---|
| `atoll new <name> [-t empty\|starter\|blog\|portfolio]` | Scaffold a project |
| `atoll dev [--port N] [--write-dist]` | Dev server with live reload |
| `atoll build [--no-cache] [--json]` | Static build to `outDir` |
| `atoll check [--json]` | Validate config, content and routes without writing output |
| `atoll preview [--port N]` | Serve the built site |
| `atoll export -f pdf\|pptx\|odp` | Export a Swell slide deck |
| `atoll agent init [--force]` | Write `AGENTS.md` and the Atoll agent skill into the project |
| `atoll mcp` | Run the Model Context Protocol server over stdio (see [AI Agents](./ai-agents)) |

All commands accept `--root <dir>`. See [CLI output & exit codes](./cli) and [Error codes](./error-codes).

## `atoll.json`

`site`, `base`, `outDir`, `srcDir`, `publicDir`, `server.{host,port}`,
`build.{minify,fingerprint,clean,concurrency,cache}` — see [Configuration](./configuration).
