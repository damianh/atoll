---
title: Error Codes
description: Reference for every ATOLL diagnostic code reported by the CLI and the Roslyn analyzers, with causes and fixes.
order: 22
section: Reference
---

# Error Codes

Every diagnostic Atoll reports has a stable `ATOLLnnnn` code. Codes are part of the public contract: CI scripts and AI
coding agents can match on them, and each diagnostic links back to its entry on this page (`helpUrl` in
[`--json` output](./cli)).

| Range | Area | Reported by |
|---|---|---|
| `ATOLL0xxx` | Source code mistakes | Roslyn analyzers (in your IDE and `dotnet build`) |
| `ATOLL1xxx` | Configuration and project loading | `atoll build`, `atoll check` |
| `ATOLL2xxx` | Routing | `atoll build`, `atoll check` |
| `ATOLL3xxx` | Content collections | `atoll build`, `atoll check` |
| `ATOLL4xxx` | Rendering | `atoll build` |
| `ATOLL5xxx` | Links | `atoll build` |
| `ATOLL6xxx` | Integrations | `atoll build` |

Compiler errors from your project (e.g. `CS0103`) are passed through with their original code, file and line.

Runtime exceptions thrown by Atoll (for example in `atoll dev` or an ASP.NET Core app) start with the same code and end
with the fix and a link to this page:

```text
ATOLL4003: Required parameter 'Title' was not provided for component 'Card'. Fix: Pass the parameter ... See https://damianh.github.io/atoll/error-codes/#atoll4003
```

## Analyzers

The analyzers ship inside the `Atoll` package. You don't need to install anything else. They report warnings (and
one suggestion), so they never break a build unless you enable `TreatWarningsAsErrors`. Configure their severity in
`.editorconfig` like any other analyzer, e.g. `dotnet_diagnostic.ATOLL0001.severity = warning`.

### ATOLL0001

**Page has no `[PageRoute]`** (suggestion). A type implements `IAtollPage` but has no `[PageRoute]`, so its URL is
inferred from its file name and changes if the file is renamed. Convention-based routing is supported, so this is
reported as a suggestion rather than a warning.

**Fix:** add `[PageRoute("/path")]`. The code fix inserts a kebab-case route derived from the type name.

### ATOLL0002

**`[PageRoute]` on a non-routable type.** `[PageRoute]` is only honoured on components (`AtollComponent`, Razor
slices) and endpoints (`IAtollEndpoint`). On any other type the attribute is ignored.

**Fix:** derive from `AtollComponent` and implement `IAtollPage` (for HTML pages), implement `IAtollEndpoint` (for
JSON/text endpoints), or remove the attribute.

### ATOLL0003

**Island has no client directive.** An island (`VanillaJsIsland`, `WebComponentIsland` or `AtollIslandSlice`) is not
annotated with a hydration directive, so it is rendered as static HTML and never hydrated.

**Fix:** add exactly one of `[ClientLoad]`, `[ClientIdle]`, `[ClientVisible]` or `[ClientMedia("...")]`.

### ATOLL0004

**Island has more than one client directive.** Only one directive is used at runtime and which one wins is undefined.

**Fix:** keep exactly one client directive.

### ATOLL0005

**Layout type is not a component.** The type passed to `[Layout(typeof(T))]` does not implement `IAtollComponent`, so
it fails at render time (see [ATOLL4004](#atoll4004)).

**Fix:** derive the layout from `AtollComponent` (or `AtollLayoutSlice`) and render the page with `RenderSlotAsync()`.

### ATOLL0006

**Possible unescaped output.** A `[Parameter]` property is passed to `WriteHtml(...)`, either directly or inside an
interpolated string. `WriteHtml` does not escape, so user or content data can inject markup (XSS).

**Fix:** use `WriteText(value)` for a plain value, or wrap the interpolation hole in `HtmlEncoder.Encode(value)`. Both
fixes are offered as code fixes. Suppress the warning if the parameter really contains trusted HTML.

## Configuration and project

### ATOLL1001

**`atoll.json` is not valid JSON.** The file could not be parsed. The diagnostic includes the line of the syntax
error.

**Fix:** correct the JSON syntax. Comments and trailing commas are allowed.

### ATOLL1002

**`atoll.json` does not match the schema.** An unknown key or a value of the wrong type was found (for example
`"base": "docs"` instead of `"/docs"`).

**Fix:** use only the documented keys (see [Configuration](./configuration)). Add
`"$schema": "https://raw.githubusercontent.com/damianh/atoll/main/schemas/atoll.schema.json"` to get validation and
completion in your editor.

### ATOLL1101

**No `.csproj` found.** The project root contains no project file. Exit code `2`.

**Fix:** run the command from the folder containing the site's `.csproj`, or pass `--root <dir>`.

### ATOLL1102

**The project failed to compile.** `dotnet build` failed. The individual compiler errors are reported alongside this
diagnostic with their file and line. Exit code `3`.

**Fix:** fix the reported compiler errors, then run `dotnet build` to confirm.

### ATOLL1103

**Compiled assembly not found.** The build succeeded but no `<ProjectName>.dll` was found under `bin/`.

**Fix:** make sure the `AssemblyName` matches the `.csproj` file name and that the project builds to
`bin/<Configuration>/<TargetFramework>/`.

### ATOLL1104

**Compiled assembly could not be loaded.** Usually a missing dependency or an unsupported target framework.

**Fix:** run `dotnet restore` and target `net10.0` or `net11.0`.

## Routing

### ATOLL2001

**Duplicate route pattern.** Two pages or endpoints declare the same `[PageRoute]` pattern.

**Fix:** give each page a unique pattern.

### ATOLL2002

**Dynamic page has no static paths.** A page with parameters (e.g. `/blog/[slug]`) does not implement
`IStaticPathsProvider`, so `atoll build` cannot enumerate which pages to generate and fails.

**Fix:** implement `GetStaticPathsAsync()` and return one `StaticPath` per parameter value.

### ATOLL2003

**No routes discovered.** The compiled assembly contains no pages.

**Fix:** add a public class deriving from `AtollComponent` that implements `IAtollPage` and has `[PageRoute("/")]`.

### ATOLL2004

**Route inferred from the type name.** An informational message: a page without `[PageRoute]` was given a URL derived
from its type name. See [ATOLL0001](#atoll0001).

### ATOLL2005

**Static path is missing a route parameter.** A `StaticPath` returned by `GetStaticPathsAsync()` has no value for one
of the route's `[param]` segments.

**Fix:** include a value for every parameter, e.g. `new StaticPath(new Dictionary<string, string> { ["slug"] = entry.Slug })`
for `/blog/[slug]`. Names match case-insensitively.

## Content

### ATOLL3001

**Frontmatter does not match the collection schema.** A required property is missing or a value can't be converted to
the schema property type. The diagnostic includes the Markdown file path.

**Fix:** frontmatter keys are the camelCase names of the schema properties (`PubDate` → `pubDate`). Add the missing
keys or fix their values.

### ATOLL3002

**Content collection could not be loaded.** Malformed YAML frontmatter, or the `IContentConfiguration` implementation
could not be created.

**Fix:** check the YAML between the `---` lines, and make sure the configuration class has a public parameterless
constructor.

### ATOLL3003

**Content collection directory not found.** A collection is declared but its directory doesn't exist, so it has no
entries.

**Fix:** create `Content/<collection>/` or point the collection elsewhere with `.FromDirectory("...")`.

### ATOLL3004

**Unknown content collection.** `Query.GetCollection`/`GetEntry` was called with a name that isn't registered. The
message lists the registered collections.

**Fix:** fix the name, or register the collection in your `IContentConfiguration`.

### ATOLL3005

**Collection queried with the wrong schema type.** The `TSchema` passed to `GetCollection<TSchema>` differs from the
one used in `ContentCollection.Define<TSchema>`.

**Fix:** use the same schema type in both places.

## Rendering

### ATOLL4001

**Page failed to render.** An exception was thrown while rendering the page. The message includes the exception.

**Fix:** common causes are a missing required parameter ([ATOLL4003](#atoll4003)), a `null` result from
`Query.GetEntry`, or a bug in `RenderCoreAsync`. Run `atoll dev` and open the page to see the full stack trace.

### ATOLL4002

**Page rendered empty content.** The page produced no HTML.

**Fix:** make sure `RenderCoreAsync` writes output with `WriteHtml`/`WriteText`, and that every layout calls
`RenderSlotAsync()`.

### ATOLL4003

**Required parameter not supplied.** A `[Parameter(Required = true)]` property received no value.

**Fix:** pass it in the props dictionary, provide a route parameter or service prop with the same name (matching is
case-insensitive), or remove `Required = true`.

### ATOLL4004

**Layout type is not a component.** The `[Layout]` type cannot be rendered. See [ATOLL0005](#atoll0005).

### ATOLL4005

**Circular layout reference.** A layout (directly or indirectly) uses itself as its own layout.

**Fix:** remove the `[Layout]` attribute that points back into the chain. The outermost layout has no `[Layout]`.

### ATOLL4006

**Parameter value has the wrong type.** A prop value can't be assigned to the `[Parameter]` property: `null` for a
non-nullable value type, or a value that can't be converted.

**Fix:** pass a value of the parameter's type or make the parameter nullable. Strings are converted to numbers,
booleans and enums automatically.

## Links

### ATOLL5001

**Broken internal link.** A page links to a URL that is not produced by the build. Reported by the Lagoon link
validator.

**Fix:** correct the link, add the missing page, or add a redirect.

## Integrations

### ATOLL6001

**Integration unavailable.** An integration is configured but its package could not be loaded.

**Fix:** add a `PackageReference` to the integration package (e.g. `Atoll.Lagoon`) and rebuild.
