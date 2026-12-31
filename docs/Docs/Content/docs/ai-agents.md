---
title: AI Agents
description: Make AI coding agents productive with Atoll — agent skill, AGENTS.md, llms.txt, machine-readable CLI output, analyzers and an MCP server.
order: 23
section: Reference
---

# AI Agents

Atoll is designed to be easy for AI coding agents (GitHub Copilot, Claude Code, Cursor, Codex, …) to use correctly.
Several features work together:

| Feature | What it gives an agent |
|---|---|
| [Agent skill & `AGENTS.md`](#agent-skill-and-agentsmd) | Atoll's conventions, APIs and pitfalls, loaded automatically |
| [`llms.txt` & Markdown pages](#llmstxt-and-markdown-pages) | The full documentation in a token-efficient format |
| [`atoll check --json`](#machine-readable-cli) | A fast feedback loop with structured, located diagnostics |
| [Error codes](#error-codes) | Stable codes with a fix hint and a docs link for every problem |
| [Analyzers](#analyzers) | Mistakes caught in the editor, before anything runs |
| [MCP server](#mcp-server) | Live introspection of routes, collections and rendered pages |

## Agent skill and AGENTS.md

Every project template ships with:

- `AGENTS.md`: project-level instructions (commands, layout, conventions), read by most agents.
- `.github/skills/atoll/SKILL.md`: an [agent skill](https://docs.github.com/copilot/concepts/agents/about-agent-skills)
  with a compact reference of Atoll's components, routing, islands, content collections and CSS scoping.

Add them to an existing project, or refresh the skill after upgrading Atoll:

```bash
atoll agent init           # writes the skill; keeps an existing AGENTS.md
atoll agent init --force   # also overwrites AGENTS.md
```

## llms.txt and Markdown pages

This documentation site publishes:

- [`/llms.txt`](https://damianh.github.io/atoll/llms.txt): an index of every page (see [llmstxt.org](https://llmstxt.org)).
- [`/llms-full.txt`](https://damianh.github.io/atoll/llms-full.txt): all documentation in a single file.
- A raw Markdown version of every page: append `.md` to the page URL, e.g.
  [`/cheat-sheet.md`](https://damianh.github.io/atoll/cheat-sheet.md).

The [Cheat Sheet](./cheat-sheet) is a one-page summary of the whole public API and a good starting point for an agent.

Lagoon sites get the same files. See [llms.txt](./lagoon/llms-txt).

## Machine-readable CLI

`atoll check` validates `atoll.json`, compiles the project, discovers routes and validates every content entry
against its collection schema, all without writing to `dist/`. With `--json` it writes a single report to stdout:

```bash
atoll check --json
atoll build --json
```

Commands return [documented exit codes](./cli#exit-codes) (`0` success, `1` errors reported, `2` invalid input,
`3` compilation failed). A good agent loop is: edit → `atoll check --json` → fix the reported diagnostics → repeat
→ `atoll build --json`.

## Error codes

Each diagnostic has a stable `ATOLLnnnn` code, a `file`/`line` where known, a `hint` describing the fix, and a
`helpUrl` pointing to its entry on the [Error Codes](./error-codes) page.

## Analyzers

The `Atoll` package includes Roslyn analyzers that report common mistakes as build warnings, with code fixes where
possible:

| Code | Problem |
|---|---|
| `ATOLL0001` | `IAtollPage` without `[PageRoute]` |
| `ATOLL0002` | `[PageRoute]` on a type that isn't a component or endpoint |
| `ATOLL0003` | Island without a client directive |
| `ATOLL0004` | Island with more than one client directive |
| `ATOLL0005` | `[Layout]` type that isn't a component |
| `ATOLL0006` | `[Parameter]` value written with `WriteHtml` without encoding |

Agents see these warnings in `dotnet build` output the same way you see them in the IDE.

## MCP server

`atoll mcp` runs a [Model Context Protocol](https://modelcontextprotocol.io) server over stdio for the project in the
current directory (or `--root`). It gives an agent live access to the site:

| Tool | Description |
|---|---|
| `check` | Recompile the project and validate `atoll.json`, routes and content (same report as `atoll check --json`) |
| `build` | Build the static site (same report as `atoll build --json`) |
| `list_routes` | All routes with their type, kind, layout and whether they are dynamic |
| `list_collections` | Content collections with their schema, directory and entry counts |
| `get_collection_schema` | The frontmatter schema of a collection (keys, types, required, defaults) |
| `list_entries` | Entries of a collection (slug, file, URL, frontmatter) |
| `render_page` | Render a URL (including dynamic routes) to HTML |
| `search_docs` | Search the Atoll documentation bundled with this version of the CLI |
| `get_doc` | Read a documentation page as Markdown (`cheat-sheet` and `error-codes` are good starting points) |

The project is compiled on the first tool call that needs it. After editing pages, components or content, call `check`
to recompile and reload it — the other tools keep using the last loaded build until then. Builds are loaded from a
shadow copy, so the server never locks your `bin/` output and `dotnet build` keeps working alongside it.

Diagnostics use the same `ATOLLnnnn` codes as the CLI (see [Error Codes](./error-codes)). Protocol traffic goes over
stdout; logging and build output go to stderr.

### Configuration

**VS Code / GitHub Copilot** (`.vscode/mcp.json`):

```json
{
  "servers": {
    "atoll": { "type": "stdio", "command": "atoll", "args": ["mcp"] }
  }
}
```

**Copilot CLI / Claude Code** (`.mcp.json`):

```json
{
  "mcpServers": {
    "atoll": { "command": "atoll", "args": ["mcp"] }
  }
}
```

**Cursor** (`.cursor/mcp.json`): same shape as `.mcp.json`.
