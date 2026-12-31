# Agents

Guidance for AI coding agents (and humans) contributing to **Atoll** — a .NET-native, Astro-inspired framework
(server-first HTML, islands, content collections, static site generation).

> Building a *site* with Atoll rather than working on Atoll itself? See [`skills/atoll/SKILL.md`](skills/atoll/SKILL.md)
> and the published `llms.txt` / `llms-full.txt` on the docs site.

## Build & test

- SDK is pinned by `global.json` (.NET 11 SDK, `rollForward: latestFeature`). Projects multi-target `net10.0;net11.0`.
- Tests use **xUnit v3 on Microsoft.Testing.Platform** with **Shouldly** assertions (global usings in
  `tests/Directory.Build.props`).

```bash
dotnet build Atoll.slnx                      # Debug build
dotnet build Atoll.slnx -c Release           # Release: warnings are errors + XML docs required on public API
dotnet test --project tests/Atoll.Tests/Atoll.Tests.csproj            # one test project
dotnet test --project tests/Atoll.Tests/Atoll.Tests.csproj -- --filter-method "*Slot*"   # filter
dotnet test -c Release                       # what CI runs (after a Release build)
```

- Always verify with a **Release** build before finishing: it enables `TreatWarningsAsErrors` and
  `GenerateDocumentationFile`, so every new public member needs `/// <summary>` docs.
- `tests/Atoll.Integration.Tests` instantiates `dotnet new` templates and runs the CLI; it is slower — run it when you
  touch `templates/` or `src/Atoll.Cli`.
- Package versions are centrally managed in `Directory.Packages.props` — add `<PackageVersion>` there and reference
  packages without a version.

## Repository map

| Path | What lives there |
|---|---|
| `src/Atoll` | Core: components (`AtollComponent`), rendering, routing, islands, CSS scoping, slots, head, content collections, Markdown, SSG, config (`atoll.json`) |
| `src/Atoll.Middleware` | ASP.NET Core hosting (`AddAtoll`/`UseAtoll`), dev server, live reload |
| `src/Atoll.Cli` | `atoll` dotnet tool (System.CommandLine). Commands built in `CommandFactory`, handlers in `Commands/` |
| `src/Atoll.Lagoon` | Docs theme (Starlight-like): navigation, search index, link validation, OG images, `llms.txt` |
| `src/Atoll.Reef`, `src/Atoll.Swell` | Blog/articles theme, slide decks (`Atoll.Swell.Export` → PDF/PPTX/ODP) |
| `src/Atoll.{Mermaid,DrawIo,Charts,Giscus,Annotations}` | Optional integrations |
| `src/Atoll.Hosting.Aspire` | .NET Aspire integration |
| `tests/<Package>.Tests` | One test project per package; `tests/Shared` holds shared helpers |
| `templates/` | `dotnet new` templates (`atoll-empty`, `-starter`, `-blog`, `-portfolio`, `-swell`) packed as `Atoll.Templates` |
| `docs/Docs` | The documentation site (itself an Atoll + Lagoon site). Content is in `docs/Docs/Content/docs/*.md` |
| `samples/` | Sample sites (Blog, Portfolio, Articles) |
| `schemas/atoll.schema.json` | JSON Schema for `atoll.json` |
| `skills/` | Agent skills (see below) |

## Conventions

- C# `latest`, nullable enabled, implicit usings. Prefer `sealed` classes, file-scoped namespaces, raw string literals
  for HTML.
- Public API must have XML docs (enforced in Release). Keep comments for non-obvious intent only.
- Component HTML: `WriteHtml` for trusted markup, `WriteText` for anything user/content-derived (it HTML-escapes).
- Tests: `[Fact]`/`[Theory]` + Shouldly (`x.ShouldBe(...)`). Add focused tests for new behaviour in the matching
  `tests/<Package>.Tests` project.
- Docs: user-facing features need a page (or section) under `docs/Docs/Content/docs/` and, for new pages, a sidebar
  entry in `docs/Docs/DocsSetup.cs`. Package READMEs live in `src/<Package>/README.md`.
- CLI: diagnostics have stable codes (`ATOLLxxxx`) — see `docs/Docs/Content/docs/error-codes.md`. Commands return
  non-zero exit codes on failure and support `--json` where they produce results.

## Adding a new integration package

1. `src/Atoll.<Name>/Atoll.<Name>.csproj` referencing `src/Atoll` (inherits `Directory.Build.props`).
2. `tests/Atoll.<Name>.Tests` project; add both to `Atoll.slnx`.
3. `README.md` in the package folder; docs page under `docs/Docs/Content/docs/<name>/`.
4. Add a `dotnet pack` line to `.github/workflows/ci.yml` and `release.yml`.

## Skills

Repo-specific skills live in the `skills/` directory. Load these when handling the relevant task.

| Skill | When to use |
|---|---|
| [releasing](skills/releasing.md) | Version bumps, triggering releases, writing release notes |
| [atoll](skills/atoll/SKILL.md) | Building or modifying a site/app *with* Atoll (pages, layouts, islands, content) — also shipped to users |
