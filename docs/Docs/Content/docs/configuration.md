---
title: Configuration
description: Configure an Atoll project with atoll.json.
order: 11
section: Advanced
---

# Configuration

Atoll reads project-level settings from an optional `atoll.json` file in the project root. When the file is absent,
every setting uses its default. Partial files are fine: only the properties present are applied. Comments and
trailing commas are allowed.

## Configuration file

```json
{
  "$schema": "https://raw.githubusercontent.com/damianh/atoll/main/schemas/atoll.schema.json",
  "site": "https://example.com",
  "base": "/",
  "outDir": "dist",
  "publicDir": "public",
  "server": {
    "host": "localhost",
    "port": 4321
  },
  "build": {
    "minify": true,
    "fingerprint": true,
    "clean": true
  }
}
```

The `$schema` line gives editors (and AI agents) completion and validation. `atoll check` validates the file against
the same schema.

## Properties

| Property | Type | Default | Description |
|---|---|---|---|
| `site` | `string` | `""` | Canonical site URL, used for canonical links, sitemaps and absolute URLs |
| `base` | `string` | `"/"` | Base path when the site is hosted under a sub-path (e.g. `/docs`). Must start with `/` |
| `outDir` | `string` | `"dist"` | Output directory for `atoll build` |
| `srcDir` | `string` | `"src/pages"` | Directory used for file-based route discovery |
| `publicDir` | `string` | `"public"` | Static files copied verbatim to the output |
| `server.host` | `string` | `"localhost"` | Host the dev server binds to |
| `server.port` | `int` | `4321` | Port the dev server listens on |
| `build.minify` | `bool` | `true` | Minify CSS and JS output |
| `build.fingerprint` | `bool` | `true` | Add content hashes to asset file names for cache busting |
| `build.clean` | `bool` | `true` | Delete the output directory before building (disables incremental builds) |
| `build.concurrency` | `int` | `-1` | Maximum pages rendered in parallel (`-1` = system default) |
| `build.cache.generateHeadersFile` | `bool` | `true` | Write a Netlify/Cloudflare-style `_headers` file (see [HTTP Caching](./caching)) |
| `build.cache.customRules` | `array` | `[]` | Extra `{ "path": "...", "headers": { ... } }` rules appended to `_headers` |

## Loading configuration in code

```csharp
using Atoll.Configuration;

var config = await AtollConfigLoader.LoadAsync(projectRoot, cancellationToken);
var outputDir = AtollConfigLoader.ResolveOutputDirectory(config, projectRoot);
var basePath = AtollConfigLoader.NormalizeBasePath(config.Base);
```

## CLI

`atoll build`, `atoll dev`, `atoll preview` and `atoll check` load `atoll.json` from the project root (the current
directory, or `--root <dir>`). Some values can be overridden by flags:

```bash
atoll dev --port 5001
atoll dev --write-dist
```

### `--write-dist` flag

The `--write-dist` flag on `atoll dev` writes all rendered pages and assets to the output directory (default `dist/`)
after each rebuild cycle. This keeps the output directory synchronized with the dev server state in real-time.

This is useful when an external process needs to serve the site from static files during development — for example,
an ASP.NET AppHost that serves `dist/` via `UseStaticFiles()`.

Without `--write-dist`, the dev server renders pages in-memory per-request and never writes to disk. The `dist/`
directory is only populated by `atoll build`.

**What gets written:**

- HTML pages (all routes, including dynamic routes expanded via `GetStaticPaths`)
- Island JavaScript assets
- Search index JSON (if configured)
- Core Atoll scripts (`_atoll/island.js`, `_atoll/directives.js`)

**Stale file cleanup:** When pages are added or removed, the output directory is automatically updated — stale files
from previous rebuilds are deleted.
