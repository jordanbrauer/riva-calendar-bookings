---
id: RIVA-21
title: Add a CI workflow that builds and tests both stacks
status: Done
assignee: []
created_date: '2026-11-27T00:55:00Z'
updated_date: '2026-11-27T13:31:00Z'
labels:
  - tooling
  - tests
milestone: m-3
dependencies:
  - RIVA-23
ordinal: 21000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
A fresh checkout is the first time anyone runs the setup on a clean machine, and the documented commands have only ever been exercised here. A single workflow makes that path reproducible and keeps the backend and frontend gates from silently rotting.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 A GitHub Actions workflow MUST run on push and pull_request.
- [x] #2 It MUST restore local .NET tools, build the solution, and run the backend test suite.
- [x] #3 It MUST install frontend dependencies with npm ci, then run the type check, the frontend tests, and the production build.
- [x] #4 The workflow MUST honour the SDK pinned in global.json rather than the runner default.
- [x] #5 The job MUST fail on any build, test, type check, or formatting failure.
- [x] #6 The workflow MUST pass on a clean checkout with no manual setup steps.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add `.github/workflows/ci.yml`: one `ubuntu-latest` job triggered by `push` and `pull_request`, `permissions: contents: read`, `actions/checkout`, `actions/setup-dotnet` with `global-json-file: global.json` (so global.json's 10.0.100 + rollForward latestFeature selects the SDK, not the runner default), `dotnet tool restore`, `dotnet build Riva.slnx`, `dotnet format Riva.slnx --verify-no-changes --no-restore`, `dotnet test Riva.slnx`.
2. Same job then wires `actions/setup-node` (22.x, inside the lockfile engine range) and runs from `web/`: `npm ci`, `npm run format:check` (biome ci), `npm run typecheck`, `npm test`, `npm run build`. Default shell `bash -e` plus Actions' run-step exit-code handling means the first failing command fails the job.
3. Verify locally every command the workflow runs, in workflow order: `dotnet tool restore`, `dotnet build`, `dotnet format --verify-no-changes --no-restore`, `dotnet test`, `npm ci`, `npm run format:check`, `npm run typecheck`, `npm test`, `npm run build`; plus parse the YAML and assert the trigger/global-json wiring. Also probe that a deliberately broken format/test/typecheck fails its command, so AC5 is evidence-based rather than assumed.
4. Independent subagent review of the diff against the verbatim ACs, then finalize and land one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implemented: new single-job workflow .github/workflows/ci.yml (no other files changed). Triggers: bare 'push' and 'pull_request'. permissions: contents: read. Job build-and-test on ubuntu-latest: checkout@v4; setup-dotnet@v4 with global-json-file: global.json (so global.json 10.0.100 + rollForward latestFeature chooses the SDK, not the runner image default); 'dotnet --version' logs the resolved SDK; dotnet tool restore (dotnet-ef 10.0.15); dotnet build Riva.slnx; dotnet format Riva.slnx --verify-no-changes --no-restore; dotnet test Riva.slnx; setup-node@v4 node-version '22' (inside package-lock engines '^20.19.0 || ^22.12.0 || >=24.0.0'); then working-directory web: npm ci, npm run format:check (biome ci), npm run typecheck, npm test, npm run build. No matrix, cache, artifacts, coverage, or deploy steps. Decision: the Biome and dotnet format gates are included because AC5 names formatting failures, and the commands are the documented gates from RIVA-23 (plain dotnet format, not --severity info; biome ci, whose lint warnings do not fail it). Decision: Node 22 because package-lock engines require ^20.19.0 || ^22.12.0 || >=24.0.0 and README says Node 20+.

Verification evidence (all commands executed, not assumed). (1) Clean-checkout simulation: git clone of the repo at 28caf28 into /tmp/riva-ci-clean (no node_modules, no bin/obj, wwwroot holds only .gitkeep), then every workflow command in workflow order: dotnet tool restore exit 0; dotnet build Riva.slnx exit 0, 0 warnings/0 errors; dotnet format Riva.slnx --verify-no-changes --no-restore exit 0; dotnet test Riva.slnx exit 0, 174 passed / 0 failed; npm ci exit 0; npm run format:check exit 0 (33 files checked, no fixes applied); npm run typecheck exit 0; npm test exit 0, 13 files / 113 tests passed; npm run build exit 0 (../src/Riva.Api/wwwroot/assets/index.js 92.80 kB, index.css 18.70 kB). Frontend commands ran on Node v22.23.5 / npm 10.9.9 installed with fnm, matching the workflow's Node 22, not the local Node 25. .NET ran on 10.0.404, which global.json rollForward latestFeature selects from the 10.0.100 pin. (2) Failure propagation probed in that clone, one mutation at a time, reverted after each: bad C# indentation -> dotnet format exit 2 with error WHITESPACE while dotnet build still exit 0 (so the format gate is what fails, not the compiler); unsorted Tailwind classes -> npm run format:check exit 1; broken backend assertion -> dotnet test exit 1 (Failed: 1, Passed: 173); broken frontend expectation -> npm test exit 1; injected type error -> npm run typecheck exit 2 (TS2322); missing module in web/index.html -> npm run build exit 1 (Vite resolve error). Each workflow run step is a single command, so with the Actions default shell the non-zero exit fails the step and the job; there is no continue-on-error anywhere in the file. (3) YAML validated: actionlint 1.7.12 .github/workflows/ci.yml exit 0 (0 parse errors, 0 rule violations) and Ruby YAML parse shows the 13 steps, ubuntu-latest runner, and the global-json-file input as written. Verification limit: the workflow was not executed on GitHub Actions (no push access from this environment), so actual Actions execution, setup-dotnet's live SDK resolution against the runner, and the pull_request check-run are unverified; everything above is local execution of the same commands plus static validation of the YAML.

Independent review (round 1 of 2, fresh general-purpose subagent, base commit 28caf287b71f006ec87b3d4bc3368a809da95bde): VERDICT 6/6 ACs pass, 0 blocking findings; no re-review needed and the two-round cap was not reached. The reviewer did not take the implementer's word: it re-cloned the repo, re-ran all ten workflow commands (exit 0 each, 174 backend / 113 frontend tests), re-ran the failure probes itself (dotnet format exit 2 on bad indentation while build stayed 0; biome ci exit 1 on a formatting and on a Tailwind-order violation; dotnet build exit 1 on CS1061; dotnet test exit 1 on a bad assertion; npm test exit 1; vue-tsc exit 2 on TS2322; vite build exit 1 on a broken entry), verified via actionlint that 'push'/'pull_request' are real webhook events and that 'global-json-file' is a defined setup-dotnet@v4 input (bogus-input and bogus-event control probes both failed), read setup-dotnet's source to confirm it maps rollForward latestFeature to the 10.0 band and installs it, and repeated the clean-checkout run in a --depth 1 shallow clone and under TZ=UTC to rule out VCS-history and timezone sensitivity. Non-blocking observations left as-is, all consistent with the ticket's minimal-scope rule: no concurrency group (PR commits build twice, conventional fix would be 'concurrency: cancel-in-progress'), node-version '22' floats within the 22 line instead of pinning 22.12, and the dotnet --version step logs rather than asserts the SDK. Reviewer also confirmed the ticket diff touches only .github/workflows/ci.yml plus this ticket's metadata.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Added the repository's only CI workflow: a single GitHub Actions job that reproduces the documented local gates on a clean Ubuntu runner.

**Changed**
- New `.github/workflows/ci.yml` (the only product change, 13 steps, one job, `ubuntu-latest`, `permissions: contents: read`). Triggers are bare `push` and `pull_request`.
- .NET half: `actions/setup-dotnet@v4` with `global-json-file: global.json` so the SDK comes from the repo's 10.0.100 + `rollForward: latestFeature` pin instead of the runner image; a `dotnet --version` step makes the resolved SDK visible in the log; then `dotnet tool restore`, `dotnet build Riva.slnx`, `dotnet format Riva.slnx --verify-no-changes --no-restore`, `dotnet test Riva.slnx`.
- Frontend half: `actions/setup-node@v4` with Node 22 (inside the lockfile's `^20.19.0 || ^22.12.0 || >=24.0.0` engines range and the README's Node 20+), then from `web/`: `npm ci`, `npm run format:check` (`biome ci .`), `npm run typecheck`, `npm test`, `npm run build`.
- No matrix, cache, concurrency, artifacts, coverage, deployment, secrets, or autofixing commands; every `run:` is a single command with no `continue-on-error`, so the first failure fails the job.

**Verification**
- Clean-checkout simulation (fresh clone of 28caf28 with no node_modules/bin/obj and `wwwroot` holding only `.gitkeep`): all ten workflow commands in workflow order exited 0 — `dotnet tool restore` (dotnet-ef 10.0.15), `dotnet build` 0 warnings/0 errors, `dotnet format --verify-no-changes --no-restore` 0, `dotnet test` 174/174 passed, `npm ci` 0, `format:check` 0 over 33 files, `typecheck` 0, `npm test` 113/113 passed, `npm run build` 0 (assets/index.js 92.80 kB, index.css 18.70 kB). Frontend ran on Node v22.23.5 / npm 10.9.9 via fnm, matching the workflow's Node 22; .NET ran on 10.0.404, which is what `rollForward: latestFeature` selects from the 10.0.100 pin. The reviewer repeated this in its own clone, in a `--depth 1` shallow clone, and under `TZ=UTC`.
- Failure propagation probed, not assumed: C# indentation violation -> `dotnet format` exit 2 (build still 0, so the format gate is the one that fails); CS1061 -> build exit 1; broken assertion -> `dotnet test` exit 1 (173 passed, 1 failed); formatting and unsorted-Tailwind violations -> `npm run format:check` exit 1; broken expectation -> `npm test` exit 1; TS2322 -> `npm run typecheck` exit 2; broken `index.html` entry -> `npm run build` exit 1.
- YAML validated with actionlint 1.7.12 (0 errors) and a Ruby YAML parse; the reviewer confirmed with control probes that `push`/`pull_request` are recognised webhook events and `global-json-file` is a defined `setup-dotnet@v4` input, and read the action source to confirm the `latestFeature` -> 10.0 resolution.
- Repo gates in the working tree: `dotnet build` 0 warnings, `dotnet test` 174 passed, `dotnet format --verify-no-changes --no-restore` exit 0, `npm run typecheck` 0, `npm test` 113 passed, `npm run format:check` 0, `npm run build` 0.
- Review: fresh subagent, round 1 of 2, verdict 6/6 ACs pass, 0 blocking findings.

**Risks / follow-ups**
- The workflow has never run on GitHub Actions (no push access from this environment). Unverified until it does: the actual `push`/`pull_request` check-runs, `setup-dotnet`'s live install of the resolved 10.0.x band on `ubuntu-latest`, `actions/setup-node@v4`'s resolved 22.x patch, and Linux-specific runtime behaviour (SQLite WAL/locking under the concurrency tests, npm registry access from the runner). Everything else is local execution of the identical commands plus static validation.
- Non-blocking, deliberately left out for the ticket's minimal-scope rule: no `concurrency: cancel-in-progress` (a branch with an open PR builds each commit twice), `node-version: '22'` floats within the 22 line rather than pinning 22.12, and the `dotnet --version` step logs the SDK rather than asserting it.
<!-- SECTION:FINAL_SUMMARY:END -->
