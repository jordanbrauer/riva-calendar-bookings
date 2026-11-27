# One-word entry points for the commands README.md and CONTRIBUTING.md document, so a reviewer never has
# to remember which of npm and dotnet a step needs. `make help` is the list.
#
# Only make, the .NET SDK, npm and the shell are required: no Node scripts, no lsof, no docker, no
# cross-platform task runner. Every target is phony, and make aborts on the first failing recipe line, so
# each target exits non-zero as soon as one of its commands fails.

SHELL := /bin/sh
.DEFAULT_GOAL := help

# Microsoft's dotnet-install.sh drops the SDK in ~/.dotnet and does not touch PATH, and a non-interactive
# shell therefore cannot find `dotnet`. The file adds that install itself instead of asking the caller to
# export DOTNET_ROOT first; when the SDK lives elsewhere on PATH (a package manager, CI) nothing changes.
# DOTNET_ROOT also has to be exported for the app host: the running app is launched by the SDK and looks up
# its runtime from that variable.
DOTNET_ROOT ?= $(HOME)/.dotnet
ifneq ($(wildcard $(DOTNET_ROOT)/dotnet),)
export DOTNET_ROOT
export PATH := $(DOTNET_ROOT)/tools:$(DOTNET_ROOT):$(PATH)
endif

# Recipes that make can exec directly (no shell metacharacters) are looked up with the PATH make itself
# started with, before the export above applies, so the CLI is resolved to a path here; a slash makes make
# exec that path instead of searching. Falls back to a bare `dotnet` when it is already on PATH.
DOTNET := $(if $(wildcard $(DOTNET_ROOT)/dotnet),$(DOTNET_ROOT)/dotnet,dotnet)

APP := src/Riva.Api
TESTS := tests/Riva.Api.Tests
WEB := web
WWWROOT := $(APP)/wwwroot

.PHONY: help setup build build-web run dev test test-backend test-frontend check format format-check clean

help:
	@printf '%s\n' \
		'Usage: make [target]' \
		'' \
		'Targets:'
	@printf '  %-14s %s\n' \
		'help'          'List the available targets (the default target).' \
		'setup'         'Install frontend dependencies and restore the pinned .NET local tools.' \
		'build'         'Build the solution: dotnet build Riva.slnx, zero warnings allowed.' \
		'build-web'     'Build the Vue SPA into src/Riva.Api/wwwroot.' \
		'run'           'Build the SPA, then serve app and API on http://localhost:5080.' \
		'dev'           'Serve the API on :5080 and the Vite dev server on :5173; Ctrl-C stops both.' \
		'test'          'Backend suite, then the frontend type check and the frontend suite.' \
		'test-backend'  'Run the backend xUnit suite.' \
		'test-frontend' 'Type-check the frontend and run the Vitest suite.' \
		'check'         'The whole CI gate: build, both format checks, all tests, SPA build.' \
		'format'        'Apply the C# formatter and the frontend formatter/linter.' \
		'format-check'  'Verify formatting without writing, the way CI does.' \
		'clean'         'Delete generated build output; keeps sources, node_modules and riva.db.'
	@printf '%s\n' '' 'Run `make setup` once after cloning.'

setup:
	cd $(WEB) && npm ci
	$(DOTNET) tool restore

build:
	$(DOTNET) build Riva.slnx

build-web:
	cd $(WEB) && npm run build

run: build-web
	@printf '%s\n' 'Serving http://localhost:5080 (Ctrl-C to stop).'
	$(DOTNET) run --project $(APP)

# Both servers run as background children of one recipe shell, which traps INT/TERM/HUP (and EXIT) to stop
# them, so neither port is left bound by an orphan. Two details make that hold: the children ignore SIGINT
# because a non-interactive shell starts asynchronous commands with it ignored, so the trap sends TERM; and
# each child is `exec`ed, because a plain `( cd web && npm run dev )` would make the pid a wrapper shell
# whose death leaves npm and Vite behind. TERM to `dotnet run` shuts its app down, and npm passes TERM on to
# Vite.
dev:
	@set -eu; \
	api_pid=; spa_pid=; \
	stop() { \
		trap - INT TERM HUP EXIT; \
		[ -z "$$api_pid" ] || kill "$$api_pid" 2>/dev/null || true; \
		[ -z "$$spa_pid" ] || kill "$$spa_pid" 2>/dev/null || true; \
		wait || true; \
	}; \
	trap stop INT TERM HUP EXIT; \
	$(DOTNET) run --project $(APP) & api_pid=$$!; \
	( cd $(WEB) && exec npm run dev ) & spa_pid=$$!; \
	printf '%s\n' 'API http://localhost:5080   SPA http://localhost:5173 (Ctrl-C stops both).'; \
	wait

test: test-backend test-frontend

test-backend:
	$(DOTNET) test Riva.slnx

test-frontend:
	cd $(WEB) && npm run typecheck
	cd $(WEB) && npm test

check: build format-check test build-web

format:
	$(DOTNET) format Riva.slnx
	cd $(WEB) && npm run format

format-check:
	$(DOTNET) format Riva.slnx --verify-no-changes --no-restore
	cd $(WEB) && npm run format:check

# Build output only. `wwwroot` also holds the tracked .gitkeep, and the local SQLite database
# ($(APP)/riva.db, matched by .gitignore) is user data rather than output, so both survive.
clean:
	rm -rf $(APP)/bin $(APP)/obj $(TESTS)/bin $(TESTS)/obj $(WEB)/dist
	rm -rf $(WWWROOT)/assets $(WWWROOT)/index.html $(WWWROOT)/favicon.svg
