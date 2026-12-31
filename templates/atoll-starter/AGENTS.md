# Agents

This is an [Atoll](https://github.com/damianh/atoll) site — a .NET-native, Astro-inspired framework. Pages, layouts
and components are C# classes that render HTML on the server; JavaScript ships only for opt-in "islands".

## Commands

| Task | Command |
|---|---|
| Run with live reload | `atoll dev` (or `dotnet run`) |
| Validate config, content and routes | `atoll check --json` |
| Static build to `dist/` | `atoll build --json` (non-zero exit code on failure) |
| Compile only | `dotnet build` |

Install the CLI with `dotnet tool install -g Atoll.Cli`. Diagnostics carry stable `ATOLLnnnn` codes with a fix hint
and a docs link.

## Conventions

- `Pages/` — routable pages: `AtollComponent` + `IAtollPage` + `[PageRoute("/path")]` (+ `[Layout(typeof(...))]`).
  Dynamic routes (`/blog/[slug]`) also implement `IStaticPathsProvider`.
- `Layouts/` — HTML shells; call `await RenderSlotAsync()` where the page body goes.
- `Components/` — reusable `AtollComponent` classes with `[Parameter]` properties.
- `Islands/` — interactive components: `VanillaJsIsland` + exactly one of `[ClientLoad]`, `[ClientIdle]`,
  `[ClientVisible]`, `[ClientMedia("...")]`; their JS module lives in `public/`.
- `Content/<collection>/*.md` — Markdown with YAML frontmatter matching the schema class registered in an
  `IContentConfiguration`.
- `atoll.json` — site config; keep the `"$schema"` line.
- Use `WriteText` for any non-literal text (it HTML-escapes). `WriteHtml` writes raw, trusted markup only.

## More

- Detailed guidance for agents: `.github/skills/atoll/SKILL.md` (run `atoll agent init` to add or refresh it).
- Docs for LLMs: <https://damianh.github.io/atoll/llms.txt> and <https://damianh.github.io/atoll/llms-full.txt>.
