# Contributing

## Prerequisites

- .NET SDK 10 — `global.json` pins `10.0.100` with `rollForward: latestFeature`, so any 10.0.x SDK works.
  Confirm both the SDK and the ASP.NET Core runtime:

  ```bash
  dotnet --list-sdks
  dotnet --list-runtimes | grep AspNetCore
  ```

- Node 20+ and npm.

## Getting started

```bash
cd web && npm install && cd ..
dotnet tool restore          # local dotnet-ef, pinned in dotnet-tools.json
```

If `dotnet` is not on your `PATH` (the script installer puts it in `~/.dotnet`):

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"
```

## Running

```bash
# production-ish: build the SPA, then serve it from ASP.NET on http://localhost:5080
cd web && npm run build && cd ..
dotnet run --project src/Riva.Api

# development: two terminals, HMR on http://localhost:5173 (proxies /api to :5080)
dotnet run --project src/Riva.Api
cd web && npm run dev
```

## Tests

```bash
dotnet build Riva.slnx       # must stay warning-free (TreatWarningsAsErrors)
dotnet test Riva.slnx        # xUnit integration tests
cd web && npm run typecheck && npm test
```

Please add or update tests with any behaviour change, and run the full set above before opening a PR.
Backend tests exercise the real HTTP pipeline through `WebApplicationFactory<Program>`; frontend tests mount
SFCs with `@vue/test-utils` and stub `fetch`.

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
  only generates utilities it can find as literal strings in the source.
- **Icons: Heroicons, imported individually** (e.g. `import { PlusIcon } from '@heroicons/vue/24/outline'`),
  sized and coloured with utilities such as `size-5` and `text-slate-500`. Don't import whole sets, and mark
  decorative icons `aria-hidden="true"` while giving icon-only buttons an `sr-only` label.

## Adding dependencies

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
