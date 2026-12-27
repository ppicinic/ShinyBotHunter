---
name: feature-workflow
description: The orchestrator's loop for a ShinyBotHunter feature, from the feature doc and epic through task issues, plans, coding and reviews to the merges and the close. Use when starting, resuming or running a feature or one of its tasks.
---

# Run a feature

These are the orchestrator's steps. Why the loop has this shape, its roles, its limits and its decisions are in `docs/specs/feature-workflow.md`. The subagents' prompts are in `.claude/agents/`.

## 1. Plan the feature

In `/deep-planning`, or without that command by its rule: write only under `docs/` until his go-ahead. Output: a feature doc under `docs/specs/<feature>.md` (requirements, design, test cases, open questions resolved) and any decision records. The feature doc is the thing every later prompt points at.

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

1. **Plan.** Launch `task-planner` with the epic, the task, the feature doc path and the feature branch.
2. **Plan review.** Launch `plan-reviewer` with the same and the plan comment URL. It reviews the plan against the feature plan and posts a verdict on the task.
   - Send back or changes: give the planner the review, then give the revised plan to the same reviewer with SendMessage.
   - Approve: read the plan and the review yourself, then approve with `gh issue comment <task> --body "plan-approved"` plus any rulings. No coder starts before that comment.
   - You disagree with the review: do not overrule it silently. Ask the reviewer once with your reason; if you still differ, ask the owner.
   - Something marked for the owner: ask him, and code nothing that rests on it.
3. **Code.** Launch `task-coder` with `isolation: worktree` and the epic, the task, the feature doc path, the feature branch, the plan comment URL and the branch name `task/<task>-<short-slug>`. Worktrees are cut from the default branch, so tell it to `git fetch origin` and create its branch from `origin/feature/<slug>`. It ends with a PR URL.
4. **Review.** Launch `pr-reviewer` with the PR number, the task, the epic, the feature doc path and the plan comment URL. GitHub refuses an approval of one's own PR, so tell it to post with `gh pr review <pr> --comment`, its body starting with the Verdict section. If it requests changes, continue the same `task-coder` with SendMessage and the review. When the coder stops at its review-cycle limit, you decide.
5. **Merge.** Read the PR's Added section, skim the diff, check the reviewer's verdict. Merge with `gh pr merge <pr> --squash --delete-branch`; with no required check, this command is the auto-merge. Then `gh issue close <task>`, since a PR to the feature branch does not close it, and `git pull --ff-only` in your checkout.

### When the work leaves the plan

Ask `plan-reviewer` for advice, with the question, the options, what you would do and the feature doc path, before you:

- make a ruling that the feature doc does not cover or that differs from it;
- drop, add, merge or reorder tasks, or move work to another feature;
- go on after a coder or planner stopped on a conflict, or after the second review cycle;
- accept a change to a hunt's behaviour that no plan names.

Also ask when you notice that the last few tasks no longer lead to the outcome in the feature doc. The advice is not an approval: a change to a requirement, a decision record, a hunt's behaviour or the order of the phases goes to the owner. Write what was decided into the feature doc.

Ask once per question, with a short brief that names the files instead of retyping them. Work the plan already settles needs no advice.

## 5. Close the feature

When every task has merged:
1. Run QA on the feature branch tip with the `qa-run` skill.
2. Set the feature doc's status to Implemented and note anything that diverged.
3. Ask the owner before the feature goes to `main`. Silence is not a yes.
4. Open the PR from `feature/<slug>` to `main`, and merge it on the owner's word.
