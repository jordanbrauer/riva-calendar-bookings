---
name: ship-backlog-task
description: Run one Backlog.md ticket from picking it up to a single reviewed commit. Use when asked to take the next task, continue the backlog, or implement a specific RIVA-* ticket; covers task selection, repo research, planning, implementation, verification, an independent subagent review of the diff, and the per-ticket commit.
---

# Ship one backlog task

You are executing **exactly one** ticket from `.backlog/`. One ticket = one commit. Do not pick up a
second ticket in the same run.

This workflow **overrides** the `AGENTS.md` rule "do not run `git commit` unless explicitly asked": step 7
commits, because the project owner asked for one commit per reviewed ticket.

Read before doing anything else:

- `AGENTS.md` (stack, traps, verification loop)
- `backlog instructions overview`, then `backlog instructions task-execution`, and
  `backlog instructions task-finalization` before step 6

`dotnet` is not on `PATH` in non-interactive shells:

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"
```

## 1. Pick the task

```bash
git status --short          # must be clean; if not, stop and report
backlog task list --status "To Do" --plain
backlog task view RIVA-N --plain     # read the whole thing, incl. Dependency Graph
```

Rules for selection:

- If the user named a ticket, that is the ticket — but still verify its dependencies are complete.
- Otherwise take the highest `[HIGH]` priority task whose `Depends on` entries are all `Done`, preferring
  the earliest milestone (`m-0` → `m-3`).
- Never start a task with an unmet or unknown dependency. `backlog doctor` if an ID will not resolve.
- If nothing is eligible, report the blockers and stop.

## 2. Research, then confirm doable

Read the ticket's description, acceptance criteria, references, and every file it names. Survey the
current state: `git log --oneline -10`, the relevant directories under `src/`, `tests/`, `web/`, and any
existing tests for the behaviour you are about to touch.

You are looking for a reason **not** to start:

- an AC that contradicts the repo, the spec (`booking-assessment.md`), or another AC;
- a decision the owner has not made (product behaviour, API shape, dependency choice);
- missing tooling or a blocker held by an unfinished task.

If any of that is true: do **not** start, do **not** guess. Record the blocker
(`backlog task edit RIVA-N --append-notes "Blocked: ..."`) and report it with the specific question.

Otherwise:

```bash
backlog task edit RIVA-N -s "In Progress"
backlog task edit RIVA-N --plan $'1. ...\n2. ...\n3. Verify ...'
```

The plan is numbered, maps to the ACs, and names the tests you will add. If the plan contains a material
architecture or product decision the ticket does not already settle, present it and wait.

## 3. Implement

- Work in small slices; run the relevant gate after each slice.
- Write the tests the ACs demand **in the same task** — integration tests for HTTP/DB behaviour, Vitest
  for UI behaviour.
- Stay inside the ticket. If you discover out-of-scope work, stop and ask whether to extend the ticket or
  create a follow-up; never expand scope silently.
- Update the plan when the approach changes (`--append-plan`), and record decisions and evidence as you
  go (`--append-notes`).

## 4. Self-verify before asking for review

Run from the repo root; all must pass:

```bash
dotnet build Riva.slnx                 # zero warnings (TreatWarningsAsErrors)
dotnet test Riva.slnx
cd web && npm run typecheck && npm test && npm run build
```

Add `npm run build` output checks and a live smoke (`curl /api/...`, `sqlite3` row inspection, or a
throwaway DOM assertion) whenever the AC talks about observable behaviour. Code presence is not evidence.

Once RIVA-23 lands, also run `dotnet format Riva.slnx --verify-no-changes` and `cd web && npx biome ci .`.

## 5. Independent review by a new subagent

Spawn a **fresh** `Agent` (`subagent_type: general-purpose`) — never review your own diff. Give it
everything it needs, because it has no conversation context:

- repo path and the ticket ID (`backlog task view RIVA-N --plain` is its source of truth);
- the **verbatim AC list** and the spec path `booking-assessment.md`;
- the diff command: `git diff` against the commit you started from (capture it first: `git rev-parse HEAD`);
- instructions: read the code and tests, **run** the gates and any per-AC command, and check for
  behaviour gaps, edge cases, test quality (do the tests actually fail if the behaviour regresses?),
  scope creep, and drift from the settled decisions recorded in the task descriptions;
- output format: a table `AC | PASS/FAIL/UNVERIFIED | evidence`, then blocking findings with `file:line`
  and a one-line fix suggestion; no file edits, no commits.

Fix every `FAIL` and every blocking finding, re-run step 4, then re-review. Use the same reviewer via
`resume` when possible so it keeps its findings. **Cap at two review rounds**; if issues remain, stop and
report instead of committing.

## 6. Finalize the ticket

Only with a clean review and green gates:

```bash
backlog task edit RIVA-N --check-ac 1 --check-ac 2 ...   # every AC, with evidence
backlog task edit RIVA-N --append-notes "..."            # what was built, key decisions, evidence
backlog task edit RIVA-N --final-summary "..."           # changed / why / verification / risks
backlog task edit RIVA-N -s Done
```

Do not check an AC you cannot point at evidence for. Do not mark Done when a finding is open.

## 7. One commit for the ticket

```bash
git status --short          # only this ticket's code, tests, docs and .backlog files
git diff --stat
```

If unrelated changes are present, stop and ask — do not sweep them into the commit.

```bash
git add -A
git commit -m "RIVA-N <imperative subject>" -m "<what changed and why>

ACs: <which criteria this proves>
Verification: dotnet build (0 warnings), dotnet test (N passed), npm typecheck/test/build
Review: subagent verdict <n>/<n> ACs pass, 0 blocking findings"
```

One commit per ticket, including the `.backlog/` files for that ticket. No `--amend` of existing
history, no squashing other work in, no committing a red tree.

## Report back

State: ticket ID and title, the commit SHA, which ACs were checked with what evidence, the reviewer's
verdict, the gates you ran, and anything you deliberately left out (with the follow-up ticket if you
created one).
