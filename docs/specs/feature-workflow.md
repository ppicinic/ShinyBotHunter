# Feature Workflow Spec

Status: Draft
Last updated: 2026-12-27
Related: [Engineering principles](../engineering-principles.md), [AGENTS.md](../../AGENTS.md), [QA automation](qa-automation.md), [Decisions](../decisions/global.md), [`feature-workflow` skill](../../.claude/skills/feature-workflow/SKILL.md)

## Summary

How a feature goes from idea to `main` using one orchestrator session (the owner's interactive Claude Code session) and a small set of subagents with fixed roles. The owner plans, decomposes, reviews plans, does the final review and decides the merge into `main`; the orchestrator runs it on their word. Subagents plan a task, code it in a worktree, and review the PR. Each role has a prompt whose job is as much to prevent scope growth as to get work done. The orchestrator's steps are in the `feature-workflow` skill, and the prompts are in `.claude/agents/`.

## Goals

- G1: a feature is planned in `docs/` and tracked as a GitHub epic before any code is written.
- G2: tasks run in parallel as far as the owner's PC allows (see Configuration), each in its own worktree, each ending as a PR against the feature branch.
- G3: every subagent has explicit inputs, a fixed output, stop conditions and prohibitions, so the orchestrator can review its output in a minute and the next role can consume it.
- G4: over-engineering and drift from the feature plan are caught at three gates: plan review, code review, final review. The reviewer is constrained as tightly as the coder.
- G5: the model for each role is one line to change.

## Non-goals

- Fully autonomous features. The owner stays in the loop at plan review and final review.
- CI on GitHub (decided). Checks run locally and in the agents' worktrees.
- QA per task. QA runs once, on the feature branch tip ([decision](../decisions/global.md#qa-runs-once-at-the-end-of-a-feature)), with the `qa-run` skill.

## Flow

```mermaid
flowchart TD
  A[Owner: idea] --> B["Orchestrator session<br/>/deep-planning → docs/ feature doc"]
  B --> C["GitHub epic issue (label: epic)<br/>feature branch: feature/&lt;slug&gt;<br/>docs committed to it"]
  C --> D["Orchestrator decomposes:<br/>task issues (label: task), disjoint file lists,<br/>acceptance criteria, dependencies"]
  D --> E{"independent tasks"}
  E --> P1["Planner agent (read-only)<br/>plan as issue comment"]
  P1 --> R0["Plan reviewer agent (read-only)<br/>the plan against the feature plan"]
  R0 -- send back --> P1
  R0 -- approve --> R1{"Orchestrator approves<br/>the plan"}
  R1 -- approved --> C1["Coder agent (worktree)<br/>implements plan, runs local checks,<br/>opens PR → feature branch"]
  C1 --> V1["Reviewer agent (read-only + gh)<br/>correctness, plan adherence,<br/>over-engineering → PR review"]
  V1 -- request changes --> C1
  V1 -- approve --> F{"Orchestrator final review"}
  F -- merge --> G["feature branch"]
  G --> H{"all tasks merged"}
  H --> Q["QA on the feature branch tip"]
  Q --> M["Owner says yes,<br/>orchestrator merges feature → main"]
```

## Roles and responsibilities

| Role | Who | Tools | Model | Produces |
|---|---|---|---|---|
| Orchestrator | owner's session | everything | app picker | feature doc, epic, task issues, plan approvals, merges to feature branch |
| Planner | subagent `task-planner` | read-only + `gh` | opus | implementation plan as a comment on the task issue |
| Plan reviewer | subagent `plan-reviewer` | read-only + `gh` | fable | a verdict on the plan against the feature plan, as a comment on the task issue; advice when the work leaves the plan |
| Coder | subagent `task-coder` | full, in a worktree | opus | branch, commits, PR against the feature branch |
| Reviewer | subagent `pr-reviewer` | read-only + `gh` | opus | PR review (approve / request changes) with findings |

Models are set in each agent's frontmatter (`.claude/agents/<name>.md`, `model:` line). The plan reviewer is fable; the others are opus.

## Configuration

| Setting | Where | Default |
|---|---|---|
| Model per role | `.claude/agents/<role>.md` frontmatter `model:` | fable for `plan-reviewer`, opus for the others |
| Tool allowlist per role | the agent file, `tools:` | as each file lists. `task-coder` has no `tools:` line, which inherits every tool; a bare `tools: *` is a YAML alias and the definition fails to load |
| Parallel tasks | this table | one coder or build at a time, for the load on the owner's PC; planners only read, so several may run beside it |
| Review cycles before escalation | coder and reviewer agent files | 2 |
| Size tripwire | `AGENTS.md` and the agent files | 200 lines / 10 files |

## Decisions
- 2026-10-18: plans are posted as issue comments, so revisions keep their history. The prompts assume this.
- 2026-10-18: no slash command for the orchestrator's checklists; they stay in this doc.
- 2026-10-18: the three agent definitions live in `.claude/agents/` and are generated from the prompts in this spec. When a prompt changes, change it here first and copy it over.
- 2026-12-16: the prompts live only in `.claude/agents/`; this spec no longer holds a copy. This replaces the 2026-10-18 entry on generating them from here.
- 2026-12-16: the orchestrator's loop, the plan review checklist and the issue templates are in the `feature-workflow` skill. This replaces the 2026-10-18 entry that kept the checklists in this doc.
- 2026-12-17 (owner): the orchestrator runs on opus. Every task plan is reviewed against the feature plan by a fable subagent before it is approved, and the orchestrator may ask that subagent for advice when the work is leaving the plan. The plan review checklist is in `.claude/agents/plan-reviewer.md`.

## Changelog
- 2026-10-18: first draft.
- 2026-12-16: the procedure, checklist and templates moved to the `feature-workflow` skill and the prompts were deleted in favour of `.claude/agents/`. One coder or build at a time; the reserved QA runner and the "fits in a day" rule are gone.
- 2026-12-17: the `plan-reviewer` role, and when the orchestrator asks it for advice.
- 2026-12-27: the `orchestrator` skill starts an orchestrator session: it loads the loop and the QA rules and says what needs the owner's word.
