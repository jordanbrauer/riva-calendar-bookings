---
name: drive-backlog-run
description: Orchestrate a bounded unattended run of Backlog tickets. Use when asked to keep the loop going, work a milestone without supervision, or continue the backlog autonomously. Hands each eligible ticket to a fresh implementer subagent (which follows ship-backlog-task), verifies every commit independently, and stops at the milestone boundary or on a stop condition.
---

# Drive an unattended backlog run

You are the **orchestrator**. You do not implement tickets yourself. You select work, delegate it, verify
the result, and stop at the boundary.

Default run shape unless the owner says otherwise: **one milestone per run**, stopping at the milestone
boundary.

## The loop

```
while the current milestone has an eligible ticket:
  1. pick it            backlog task list --status "To Do" --plain
  2. delegate it        Agent(general-purpose, skill: ship-backlog-task, one ticket only)
  3. verify it          see "Verification" below — never skip, never take the summary on trust
  4. milestoned out?    backlog milestone list → if this milestone is complete, stop and report
```

Selection order inside a milestone:

1. Chores/tooling that affect future work (formatting, CI wiring) — do them before more code lands.
2. `[HIGH]` priority tickets.
3. Lowest ordinal.
4. Never a ticket with an unmet or unresolvable dependency.

Name the ticket explicitly in the delegation prompt; the implementer must not choose for itself.

## Delegation prompt

Every delegation is self-contained — the subagent has no conversation context. Include:

- repo path, the single ticket ID and title;
- "read `.agents/skills/ship-backlog-task/SKILL.md` and follow it end to end, including spawning its own
  fresh reviewer subagent and making exactly one commit";
- the environment note (`dotnet` PATH export);
- the ticket's immediate scope boundaries when they matter (e.g. "do not implement concurrency here");
- "if genuinely blocked by a decision the repo does not settle, record the blocker and stop — do not ask
  for permission to proceed otherwise".

Use `run_in_background: false`: the next step depends on the result.

## Verification (your job, not the subagent's)

For every returned commit:

```bash
git log --oneline -1 && git status --short     # expected commit present, tree clean
git show --stat --oneline HEAD                 # only this ticket's files
backlog task view RIVA-N --json | jq -r '"status=\(.task.status) ac=\(.task.acceptanceCriteriaCompleted)/\(.task.acceptanceCriteriaCount)"'
dotnet build Riva.slnx && dotnet test Riva.slnx
cd web && npm run typecheck && npm test        # when the ticket touched web/
```

Then read the non-test source diff (`git show HEAD -- <source paths>`) and check it against the ACs and
the settled decisions in the ticket description. Re-run one claimed runtime check yourself (a curl, a
`sqlite3` query, or a single targeted test) rather than accepting the ticket's word for it.

If verification disagrees with the subagent's report: stop the run and report the discrepancy. Do not fix
it yourself and do not amend the commit.

## Stop conditions — report and wait for the owner

- the milestone is complete;
- the reviewer cap (two rounds) is exhausted with findings still open;
- gates red after the implementer's fixes;
- the ticket's ACs contradict the repo, the spec (`booking-assessment.md`), or another AC;
- the ticket needs scope beyond its ACs (extend or split is the owner's call);
- the working tree is dirty from outside the run, or the owner has committed/edited concurrently;
- a ticket is inherently human (manual browser walkthrough, disclosure wording, anything needing
  credentials or a remote push);
- the run's ticket budget is reached.

Never: implement a ticket yourself, amending or rewriting someone's commit, pushing to a remote, merging,
picking up a ticket outside the named milestone, or continuing past a stop condition "because it is close".

## Report at the end of a run

Per ticket: ID, commit SHA/subject, ACs checked with the evidence you personally verified, reviewer
verdict, gates. Then: milestone progress, the stop reason (or that the boundary was reached), anything the
subagents flagged as carry-forward risk, and the next eligible ticket.
