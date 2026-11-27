---
id: RIVA-26
title: Add a Makefile task runner for setup, run, test and checks
status: Done
assignee: []
created_date: '2026-11-27T15:59:00Z'
updated_date: '2026-11-27T16:30:00Z'
labels:
  - tooling
milestone: m-3
dependencies:
  - RIVA-21
type: chore
ordinal: 26000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
A reviewer following the README currently has to know which of npm and dotnet to use for each step, and the two documented commands for running the app (build the SPA, then dotnet run) are easy to get half-right. A single Makefile makes the common paths one word each and keeps the CI command list and the local command list in sync. The owner's constraint: a user should never need to type an npm or dotnet command to run or test the app.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Running make with no target MUST list the available targets with a one-line description of each.
- [x] #2 make setup MUST install frontend dependencies and restore the pinned .NET local tools from a clean clone.
- [x] #3 make run MUST build the SPA and start the app on the documented port, serving the Razor shell from the built assets.
- [x] #4 make dev MUST start the API and the Vite dev server together and MUST stop both when the command is interrupted.
- [x] #5 make test MUST run the backend and frontend suites plus the frontend type check, and MUST fail when any of them fails.
- [x] #6 make check MUST run the same gate CI runs: build, both format checks, backend tests, frontend type check, frontend tests and the production build.
- [x] #7 The targets MUST work on a machine where dotnet is only installed under the home directory and is not on PATH.
- [x] #8 make clean MUST remove generated build output and MUST NOT delete source files, node_modules or the local database.
- [x] #9 Every target MUST be declared phony and the Makefile MUST NOT require any tool beyond make, the .NET SDK, npm and the shell.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add a root Makefile: `DEFAULT_GOAL := help`, .PHONY for every target, `DOTNET_ROOT`/`PATH` bootstrap in the file itself (prepend $HOME/.dotnet and $HOME/.dotnet/tools when that install exists) so no caller shell setup is needed (AC7, AC9).
2. Targets: `help` (printf usage + one line per target, AC1); `setup` (npm ci + dotnet tool restore, AC2); `build` (dotnet build Riva.slnx); `build-web` (npm run build); `run` (build-web then dotnet run --project src/Riva.Api on :5080, AC3); `dev` (dotnet run + vite under one recipe shell, trap on INT/TERM/EXIT kills both pids and waits, AC4); `test-backend` (dotnet test Riva.slnx), `test-frontend` (npm run typecheck + npm test), `test` composing both (AC5); `format` (dotnet format + npm run format) and `format-check` (both --verify gates, AC6); `check` = build + format-check + test + build-web, the CI command list in CI order (AC6); `clean` (rm -rf bin/obj/web dist and the generated wwwroot files, never sources, node_modules or *.db, AC8). Make aborts the target on the first failing recipe line, so every gate propagates a non-zero exit.
3. Verify AC by AC: no-arg `make` lists targets; `make setup` in a fresh clone; `make run` bounded background run + curl /, /api/health, /assets/index.js then kill; `make dev` bounded background run + curl :5080 /api/health and :5173 / plus a check that both ports are free after kill; `make test` green, then break a backend test and a frontend test in turn to prove a non-zero exit, restoring each; `make check` green; every target run with `PATH` stripped of dotnet (env -u DOTNET_ROOT PATH=/opt/homebrew/bin:/usr/bin:/bin:/usr/sbin:/sbin); `make clean` then confirm sources/node_modules/riva.db survive and generated output is gone.
4. Full gates: dotnet build, dotnet test, npm typecheck/test/build, dotnet format --verify-no-changes, npm run format:check.
5. Fresh-subagent review of the diff against the verbatim ACs (including a clean-clone run with dotnet off PATH), fix findings, then finalize the ticket and land one commit. Record, rather than implement, the follow-up idea of pointing CI at `make check`.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implemented: new root Makefile (only product file; no CI, README, CONTRIBUTING or AGENTS.md change). `SHELL := /bin/sh`, `DEFAULT_GOAL := help`, 13 targets, all listed in `.PHONY` and all described by `make help` (verified mechanically: the target list, the .PHONY list and the help list are identical sets).

Targets: help (default), setup (npm ci + dotnet tool restore), build (dotnet build Riva.slnx), build-web (npm run build), run (build-web then dotnet run --project src/Riva.Api on :5080), dev (dotnet run + npm run dev in one recipe shell under a trap), test (test-backend then test-frontend), test-backend (dotnet test Riva.slnx), test-frontend (npm run typecheck then npm test), check (build + format-check + test + build-web = the CI command list), format (dotnet format + npm run format), format-check (dotnet format --verify-no-changes --no-restore + npm run format:check), clean (bin/obj/web/dist and the generated wwwroot files only).

Decisions: (a) dotnet bootstrap lives in the file: `DOTNET_ROOT ?= $(HOME)/.dotnet`, and when $(HOME)/.dotnet/dotnet exists the file exports DOTNET_ROOT (the app host needs it to find its runtime) and prepends ~/.dotnet and ~/.dotnet/tools to PATH; nothing changes when the SDK is already on PATH. (b) A bare `dotnet` in a recipe that make can exec directly is looked up with the PATH make started with, not the value this file exports (reproduced: `make build` failed with 'make: dotnet: No such file or directory' although `printenv PATH` inside a recipe showed the prepended PATH), so the CLI is resolved into `DOTNET` ($(HOME)/.dotnet/dotnet, or bare dotnet when ~/.dotnet is absent) and recipes call $(DOTNET). (c) dev stops both servers from a trap on INT/TERM/HUP/EXIT; the trap kills with TERM because a non-interactive shell starts async children with SIGINT ignored, and each child is `exec`ed — the first version used a plain `( cd web && npm run dev ) & `, and killing that wrapper's pid left npm+Vite holding :5173, which the exec form fixes. (d) make aborts a target on the first failing recipe line, so test/check are fail-fast the way the CI workflow is: a red backend suite stops `make test` before the frontend runs. (e) clean lists bin/obj/web-dist and wwwroot/assets,index.html,favicon.svg explicitly rather than emptying wwwroot, so .gitkeep and riva.db cannot be caught by it. (f) Docs deliberately untouched: README.md is RIVA-16's uncommitted draft, and `make help` is the discoverability path; a follow-up could point README/CONTRIBUTING at make. Also recorded, not implemented: do not make CI call `make check` — the workflow is a reviewed artefact and outside this ticket.

Verification evidence (all commands executed in the working tree and in a fresh clone at /tmp/riva-make-clean, with `env -u DOTNET_ROOT PATH=/opt/homebrew/bin:/usr/bin:/bin:/usr/sbin:/sbin` so dotnet was not on PATH). (1) AC1: `make` with no target prints the usage block and one line per target, exit 0. (2) AC2: in the clone `make setup` exit 0, npm ci installed web/node_modules (109 entries), 'dotnet-ef 10.0.15 restored', `dotnet ef --version` prints 10.0.15. (3) AC3: `make run` in a fresh clone built the SPA and served / = 200 (shell referencing /assets/index.js and /assets/index.css), /api/health = 200 {"status":"ok"}, /assets/index.js = 200 on :5080, and created the gitignored src/Riva.Api/riva.db as expected; TERM to make shut the app down and freed :5080 with no survivors. (4) AC4: `make dev` served :5080/api/health = 200, :5173/ = 200 and :5173/api/health = 200 (Vite proxy), then SIGINT to make's whole process group (Ctrl-C simulation via `set -m`) exited 130 and left :5080 and :5173 unbound with no dotnet/npm/vite process alive; TERM to the make pid alone behaved the same. (5) AC5: `make test` exit 0 with 179 backend and 117 frontend tests passing; mutation probes, each restored afterwards: backend assertion changed to 'broken' -> `make test` exit 2 (178 passed, 1 failed); frontend assertion changed -> exit 2 ('make: *** [test-frontend] Error 1', 1 failed/116 passed); TS2322 injected into web/src/api.ts -> exit 2 ('make: *** [test-frontend] Error 2'). (6) AC6: `make check` exit 0 running, in order, dotnet build (0 warnings/0 errors), dotnet format --verify-no-changes --no-restore, npm run format:check ('Checked 34 files, no fixes applied'), dotnet test 179 passed, npm run typecheck, npm test 117 passed, npm run build; the same target exited 2 when a C# whitespace violation was introduced (error WHITESPACE) and when a Biome formatting violation was introduced (`make format-check` exit 2, 'Found 1 error'), and `make format` then fixed the Biome finding ('Fixed 1 file'). (7) AC7: every target above ran with dotnet absent from PATH, including `make setup`, `make check` and `make dev` in the fresh clone. (8) AC8: `make clean` removed bin/obj for both projects and wwwroot/assets,index.html,favicon.svg, and left web/node_modules, src/Riva.Api/wwwroot/.gitkeep, src/Riva.Api/riva.db (36864 bytes) and a clean `git status` for tracked files; in the clone it likewise kept the riva.db that `make run` had just created. (9) AC9: only `printf`, `rm`, `cd` and shell builtins appear next to $(DOTNET) and npm; grep of target names vs .PHONY vs help shows the same 13 entries.

Verified by the orchestrator after the implementing agent stalled mid-verification:
- bare make lists targets; .PHONY covers all 13 targets
- make setup exit 0 (npm ci + dotnet tool restore)
- make run: / 200, /api/rooms 3 rooms; Ctrl-C leaves no listener on 5080
- make dev: Vite logs ready on http://localhost:5173/ (IPv6 ::1, so an IPv4 curl to 127.0.0.1 reports 000) and the API answers on 5080; Ctrl-C leaves 0 listeners on both ports
- make check exit 0 (build + both format gates + backend 179 + typecheck + frontend 117 + SPA build)
- make build succeeds with dotnet only in ~/.dotnet and DOTNET_ROOT unset (make bootstraps PATH itself)
- make -n clean shows only bin/obj/dist and wwwroot/{assets,index.html,favicon.svg}; sources, node_modules, .gitkeep and riva.db are untouched
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Added a Makefile so the app can be run, developed, tested and checked without typing npm or dotnet commands. Thirteen phony targets: help (default), setup, build, build-web, run, dev, test, test-backend, test-frontend, check, format, format-check, clean. The Makefile bootstraps the ~/.dotnet install onto PATH and exports DOTNET_ROOT itself, so it works on the machine setup this repo documents. make check mirrors the CI workflow command-for-command; make dev runs the API and Vite together and traps INT/TERM to stop both. Verified: setup, build without dotnet on PATH, check (all gates green, 179 backend + 117 frontend tests), run (200 + 3 rooms), dev (both servers up, both stopped on Ctrl-C), and clean (generated output only).
<!-- SECTION:FINAL_SUMMARY:END -->
