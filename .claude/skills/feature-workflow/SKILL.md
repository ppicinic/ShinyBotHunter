---
name: feature-workflow
description: The orchestrator's loop for a ShinyBotHunter feature, from the feature doc and epic, task issues, launching task-planner, reviewing the plan, task-coder, pr-reviewer, merging task PRs, closing the feature. Use when starting, resuming or running a feature or one of its tasks.
---

# Run a feature

These are the orchestrator's steps. Why the loop has this shape, its roles, its limits and its decisions are in `docs/specs/feature-workflow.md`. The subagents' prompts are in `.claude/agents/`.

## 1. Plan the feature

In `/deep-planning`. Output: a feature doc under `docs/specs/<feature>.md` (requirements, design, test cases, open questions resolved) and any decision records. The feature doc is the thing every later prompt points at.

## 2. Open the epic and the branch

- `gh issue create --label epic` with this body:
  ```
  ## Feature
  One paragraph.
  ## Doc
  docs/specs/<feature>.md on branch feature/<slug>
  ## Tasks
  - [ ] #n task title (S/M/L)
  ## Done when
  Acceptance from the doc, and the branch merged to main.
  ```
- `git checkout -b feature/<slug> main`; commit the docs; push. The branch exists before any task, so PRs have a target.

## 3. Decompose into tasks

Each task is a `gh issue create --label task` with this body:
```
Epic: #n
## Scope
One sentence. Satisfies: FR-x, FR-y.
## Files
- path/one.cs
- path/folder/**
## Acceptance
- observable criterion
- test or QA scenario that proves it
## Depends on
#m or none
## Size
S / M / L
```
The file list is the parallelism key: two tasks run at once only if their lists are disjoint. An L is a sign to split.

Decomposition rules: a task touches at most about ten files; it has no hidden dependency on another running task; shared groundwork (a new interface two tasks need) is its own task that runs first.

## 4. Run each task

Take ready tasks (dependencies merged), no more at once than the spec's Configuration allows.

Launch each agent on the model its agent file's `model:` line names. Agent types load only from the branch the session started on. If the session started on a branch without them, launch `general-purpose` instead, tell it to read `.claude/agents/<name>.md` on the feature branch and act as that file says, and pass that model.

1. **Plan.** Launch `task-planner` with the epic, the task, the feature doc path and the feature branch. Read the plan comment against the checklist below. Approve with `gh issue comment <task> --body "plan-approved"` plus any rulings, or reply with corrections and relaunch.
2. **Code.** Launch `task-coder` with `isolation: worktree` and the epic, the task, the feature doc path, the feature branch, the plan comment URL and the branch name `task/<task>-<short-slug>`. Worktrees are cut from the default branch, so tell it to `git fetch origin` and create its branch from `origin/feature/<slug>`. It ends with a PR URL.
3. **Review.** Launch `pr-reviewer` with the PR number, the task, the epic, the feature doc path and the plan comment URL. GitHub refuses an approval of one's own PR, so tell it to post with `gh pr review <pr> --comment`, its body starting with the Verdict section. If it requests changes, continue the same `task-coder` with SendMessage and the review. When the coder stops at its review-cycle limit, you decide.
4. **Merge.** Read the PR's Added section, skim the diff, check the reviewer's verdict. Merge with `gh pr merge <pr> --squash --delete-branch`; with no required check, this command is the auto-merge. Then `gh issue close <task>`, since a PR to the feature branch does not close it, and `git pull --ff-only` in your checkout.

### Plan review checklist

- Every step traces to a requirement ID in the feature doc or the task's acceptance criteria. Steps that trace to nothing are removed.
- The out-of-scope list exists and is honest. If something you expected is missing from both the plan and the out-of-scope list, the planner did not read the task.
- Every new file, type, interface, package or config key is named and has a reason. One-implementation interfaces and smell-word names are rejected here, not in code review.
- No conflict with a decision record or an architecture section.
- The file list is a subset of the task's file list.
- Tests named are runnable without an emulator, or marked as QA.
- Size fits the task. A plan that grew is a task to split.

## 5. Close the feature

When every task has merged:
1. Run QA on the feature branch tip with the `qa-run` skill.
2. Set the feature doc's status to Implemented and note anything that diverged.
3. Ask the owner before the feature goes to `main`. Silence is not a yes.
4. Open the PR from `feature/<slug>` to `main`. The owner merges it.
