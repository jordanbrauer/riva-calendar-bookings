# Contributing

## Prerequisites

- .NET SDK 10 — `global.json` pins `10.0.100` with `rollForward: latestFeature`, so any 10.0.x SDK works.
  Confirm the SDK and the ASP.NET Core runtime with `dotnet --list-sdks` and
  `dotnet --list-runtimes | grep AspNetCore`.
- Node 20+ and npm.
- Make — ships with the Xcode Command Line Tools on macOS and is preinstalled on the CI runner.

`make` adds `~/.dotnet` to `PATH` itself, so the SDK does not need to be exported for the commands below. If
you run the underlying tools directly, prefix them:

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"
```

## Getting started

```bash
make setup      # npm ci + dotnet tool restore
```

## Running

```bash
make run        # build the SPA, then serve it from ASP.NET on http://localhost:5080
make dev        # API on :5080 plus Vite with HMR on http://localhost:5173 (proxies /api)
```

## Tests

```bash
make test       # backend suite, then the frontend type check and suite
make check      # everything CI runs: build, both format gates, all tests, SPA build
```

Please add or update tests with any behaviour change, and run `make check` before opening a PR. Backend tests
exercise the real HTTP pipeline through `WebApplicationFactory<Program>`, each class against its own migrated
temp-file SQLite database; frontend tests mount SFCs with `@vue/test-utils` and stub `fetch`.

## Formatting and linting

Formatting is not left to editor defaults: one formatter per stack, both configured at the repository root.

```bash
make format         # C# via .editorconfig, Vue/TS/CSS/JSON via biome.json
make format-check   # the gates: writes nothing, fails on drift
```

- **C#: `dotnet format`** reads `.editorconfig`, which holds the whitespace rules, the style rules, and the
explicit analyzer severities the gate relies on. One suppression is deliberate: `ASP0027` asks for
`public partial class Program { }` to be deleted, and that class is the `WebApplicationFactory<Program>`
hook the integration tests need, so the rule is off rather than the class being removed.
- **Frontend: Biome** reads `biome.json`. Vue single-file components are formatted because
`html.experimentalFullSupportEnabled` and `html.formatter.enabled` are on; `css.parser.tailwindDirectives`
lets the CSS parser accept Tailwind's at-rules such as `@theme` and `@apply`; Tailwind class order is
enforced by `lint/nursery/useTailwindSortedClasses`, which is raised from Biome's default `info` to `error`
so the gate fails instead of mentioning unsorted classes, and which only autofixes under `--unsafe` (which
`npm run format` passes). Biome is scoped to `web/**`, inherits the repository `.gitignore`, and formats
JSON as well; run it from `web/`, where the devDependency and these scripts live. `web/public/**` is
excluded on purpose: those are static assets (the favicon), not source to reformat.
- The JavaScript formatter is configured to match the sources that were already here — single quotes, no
semicolons, trailing commas, 100 columns — so the first pass reformatted only what was actually
inconsistent instead of every line. `biome.json` itself is strict JSON (Biome only accepts comments in a
`biome.jsonc`), so the rationale for each choice lives here rather than inline.
- `make format-check` runs `biome ci .`: it writes nothing and fails on formatting, import-order, and
Tailwind class-order findings, plus lint **errors**. Lint **warnings** are reported without failing, because
Biome's `recommended` preset emits warnings — do not assume a green gate means every lint hint is gone.

## Project conventions

- **Controllers, not minimal APIs.** API endpoints live in `src/Riva.Api/Controllers` and are
  attribute-routed under `/api`.
- **One data path.** Razor renders the shell only; the browser gets its data from `/api` via
  `web/src/api.ts`. Don't query the database from views.
- Nullable reference types are enabled and warnings are errors; keep the build clean rather than
  suppressing warnings.
- File-scoped namespaces; namespaces mirror folder paths (`Riva.Api.Controllers`).
- Vue: TypeScript everywhere, `<script setup lang="ts">`, no `any` without a comment explaining why.
- **Styling: Tailwind CSS v4 utility classes only.** Imported once in `web/src/style.css`
  (`@import "tailwindcss";`) and compiled by the `@tailwindcss/vite` plugin. Please do not add `<style>`
  blocks, extra stylesheets, or custom design tokens; if a value is missing, extend the theme in the entry
  stylesheet with `@theme` rather than inventing a parallel system. Write complete class names — Tailwind
  only generates utilities it can find as literal strings in the source. The document declares
  `color-scheme: light dark` and paints the page background in that entry stylesheet, so light and dark
  preferences both work without a toggle.
- **Icons: Heroicons, imported individually** (e.g. `import { PlusIcon } from '@heroicons/vue/24/outline'`),
  sized and coloured with utilities such as `size-5` and `text-slate-500`. Don't import whole sets, and mark
  decorative icons `aria-hidden="true"` while giving icon-only buttons an `sr-only` label.

## Adding dependencies

These are the few commands the Makefile does not wrap, so they need the `PATH` prefix above:

```bash
dotnet add src/Riva.Api package <Id> --version <x.y.z>   # match the net10.0 runtime line
cd web && npm install <pkg>                              # add -D for tooling
```

Commit `web/package-lock.json` along with `package.json`. Avoid floating versions for the .NET packages —
they are pinned so the app builds against a known runtime.

## Generated files

Do not commit build output: `bin/`, `obj/`, `node_modules/`, or anything in `src/Riva.Api/wwwroot/` except
`.gitkeep`. Vite's build writes there, and the `prebuild` script clears it first; `emptyOutDir` must stay
`false` so the placeholder survives.

## Commits and pull requests

- Small, focused commits with an imperative subject line (e.g. `add request timing middleware`).
- Say what you verified in the PR description (build, tests, manual checks) and note any tradeoff you
  knowingly made.
- Keep unrelated formatting changes out of feature commits.
