---
title: CLI
description: Atoll CLI commands, machine-readable --json output and exit codes.
order: 21
section: Reference
---

# CLI

Install the CLI as a .NET global tool:

```bash
dotnet tool install -g Atoll.Cli
```

Every command accepts `--root <dir>` (default: the current directory).

| Command | Description |
|---|---|
| `atoll new <name> [--template empty\|starter\|blog\|portfolio] [--framework net10.0\|net11.0]` | Scaffold a new project |
| `atoll dev [--port N] [--write-dist]` | Run the development server with live reload |
| `atoll build [--no-cache] [--json]` | Build the static site into `outDir` |
| `atoll check [--json]` | Validate configuration, routes and content without writing any output |
| `atoll preview [--port N]` | Serve the built site |
| `atoll export --format pdf\|pptx\|odp` | Export a Swell slide deck |
| `atoll agent init [--force]` | Write `AGENTS.md` and `.github/skills/atoll/SKILL.md` for AI coding agents |
| `atoll mcp` | Run a [Model Context Protocol](./ai-agents#mcp-server) server over stdio |

## Exit codes

| Code | Meaning |
|---|---|
| `0` | Success. Warnings may still have been reported |
| `1` | The command ran but reported one or more errors (failed pages, broken links, invalid content, …) |
| `2` | Invalid input: no project found, unreadable `atoll.json`, or bad arguments |
| `3` | The site project failed to compile |
| `130` | Cancelled (Ctrl+C) |

## Diagnostics

Diagnostics are printed in a compiler-like format so editors, CI log parsers and AI agents can pick them up:

```text
  Content/blog/hello.md(1): error ATOLL3001: The Title field is required. (frontmatter key 'title') [blog]
      hint: Add the missing frontmatter keys (camelCase of the schema property names) or fix their values to match the schema types.
      help: https://damianh.github.io/atoll/error-codes/#atoll3001
```

See [Error Codes](./error-codes) for every code.

## JSON output

`atoll build --json` and `atoll check --json` write a single JSON document to **stdout**. All human-readable
progress output goes to **stderr**, so stdout can be piped straight into `jq` or parsed by a tool:

```bash
atoll check --json | jq '.diagnostics[] | select(.severity == "error")'
```

```json
{
  "version": 1,
  "command": "check",
  "success": false,
  "exitCode": 1,
  "durationMs": 2140,
  "projectRoot": "C:/src/my-site",
  "routes": [
    { "pattern": "/", "type": "MySite.Pages.Index", "kind": "page", "dynamic": false, "layout": "MySite.Layouts.MainLayout" },
    { "pattern": "/blog/[slug]", "type": "MySite.Pages.BlogPost", "kind": "page", "dynamic": true, "staticPaths": 3 }
  ],
  "collections": [
    { "name": "blog", "schema": "MySite.Content.BlogPost", "directory": "C:/src/my-site/Content/blog", "entries": 3, "invalidEntries": 1 }
  ],
  "summary": { "errors": 1, "warnings": 0, "infos": 0 },
  "diagnostics": [
    {
      "code": "ATOLL3001",
      "severity": "error",
      "message": "The Title field is required. (frontmatter key 'title')",
      "file": "C:/src/my-site/Content/blog/hello.md",
      "line": 1,
      "source": "blog",
      "hint": "Add the missing frontmatter keys ...",
      "helpUrl": "https://damianh.github.io/atoll/error-codes/#atoll3001"
    }
  ]
}
```

| Field | Present for | Description |
|---|---|---|
| `version` | all | Schema version of the report. Fields are only added within a version |
| `command` | all | `build` or `check` |
| `success` / `exitCode` | all | Same as the process exit code |
| `pages[]` | `build` | `route`, `status` (`rendered`, `skipped`, `failed`), `outputPath`, `durationMs` |
| `routes[]` | `check` | `pattern`, `type`, `kind` (`page`/`endpoint`), `dynamic`, `layout`, `staticPaths` |
| `collections[]` | `check` | `name`, `schema`, `directory`, `entries`, `invalidEntries` |
| `diagnostics[]` | all | `code`, `severity`, `message`, `file`, `line`, `column`, `source`, `hint`, `helpUrl`. Errors come first |

Fields with no value are omitted.
