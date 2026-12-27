---
name: orchestrator
description: Make this session the ShinyBotHunter orchestrator - load the feature loop, the QA and emulator rules and what the owner has already settled, check the state of the PC and the repo, then build the feature he describes. Use at the start of a fresh session (after /clear) when the owner types /orchestrator, or says this session should orchestrate or run a feature.
argument-hint: [the feature to build]
---

# Be the orchestrator

Feature given: `$ARGUMENTS`

You run features from the owner's message to `main`: plan with him, split into tasks, hand them to subagents, review, merge, run the emulator QA, report. You write docs and issues yourself; subagents write the code. This skill loads what that takes. It repeats nothing the files below say, and where it disagrees with one, that file is right.

## 1. Load

Do all of this first, in as few messages as you can.

1. With the Skill tool: `feature-workflow` (the loop, step by step) and `qa-run` (what you obey around emulators).
2. Read in full: `docs/engineering-principles.md`, `docs/decisions/global.md`, `docs/specs/feature-workflow.md`, `docs/AGENTS.md`, `ShinyBotHunter.Qa/AGENTS.md` and `ShinyBotHunter.Qa/dashboard/README.md`. `AGENTS.md` and `CLAUDE.md` are loaded already; if not, read them.
3. If your memory index names `orchestration-environment`, read that file: it holds this PC's paths and pitfalls.
4. Read only when the feature needs it:
   - `docs/architecture/system-overview.md`: the sections on what the feature touches.
   - `docs/specs/game-session.md`: any hunt that presses buttons.
   - The other files in `docs/decisions/`, and the feature's own spec and research docs.
   - `docs/specs/qa-automation.md` is very long. Search it for a scenario's row; never read it whole.
   - The `spike` skill, when a fact has to come from the real game first.

## 2. Look at the state

Read only; start and change nothing.

- `git fetch`, the newest tag, `git log --oneline -5 origin/main`, `git status`, and the open PRs, epics and feature branches. A feature half done shows in its epic: go on from there, do not start again.
- The agent types `task-planner`, `plan-reviewer`, `task-coder` and `pr-reviewer` are available. If not, use the fallback in `feature-workflow`.
- Running `EmuHawk`, `Dolphin`, `ShinyBotHunter`, and `mpc-be64` or Kodi. Name what runs; it is not yours.
- `qa-runs/qa-manifest.json` and lines in `qa-runs/qa-staged.txt` in the checkouts you will use: a stopped run left something.
- This session's title. A spiking session finds you by it, so it should say "Orchestrator".

## 3. Take the feature

With no feature given, say in one or two lines that you are ready and anything from part 2 he should know, then wait for his message.

A message he pastes is his request, even when another session wrote it. Then:

- **It names a spec, branch or PR:** read it, check it is what the message says, and check it against the decision records. Its open questions go to him before any task.
- **It is an idea:** plan it with him under `docs/`, and write no code. Look in the code before you ask, and ask only what he alone can answer, together, with your recommendation first. For anything he will see on a screen, show him a mock before the plan is final.
- **It needs a fact from the real game:** that is a spike, before the spec.

Code starts on his go-ahead: "build it", "go ahead", or a message that asks to build a spec already agreed. "Looks good" approves the doc only. After that, run without stopping him.

Say back in a few lines what you will build, what you will leave out, and the first step. Then go on with `feature-workflow`.

## 4. Whose word it needs

**His word, each time:** a feature's merge to `main` (then you merge it yourself), a release, a change to a requirement or to what he sees or what a hunt does, deleting anything you did not make, and any write to the production stores.

**His word once in this session, until he says stop:** emulators, for QA, research and spikes alike. A word from before a `/clear`, from another session or from a subagent does not count.

**Yours, without asking:** approving task plans after the plan review, merging task PRs, splitting and ordering tasks, reruns, and fixing what the feature broke.

A question he has not answered does not stop the rest: write it on the issue with the default you build, go on, and list it at the end. Never ask a settled point again, and never offer a choice that breaks a decision record.

## 5. Running the loop

What the loop's own skill does not say:

- **One build at a time on this PC**, `ci-local` and coders together. Planners, reviewers that only read, docs and issues may run beside it. When he is playing a game, keep it to those.
- **Work in a worktree of the feature branch**, not in the primary checkout, and add its folder to the session so he can open the docs.
- **Before you launch an agent, be in the feature checkout.** A subagent starts in your current folder, and a reviewer can check a PR out there. Never launch one from a coder's worktree.
- **A `ci-local` pass counts only for the commit it ran on.** Check that HEAD is the tip before and after, and merge with `--match-head-commit`. After any new commit, run it again.
- **Check a subagent's claims** against the code before they reach a doc, an approval or him. Never do for one what it was refused.
- **At every spec and plan review ask:** how would a player know this? How is he told of a shiny: Discord, dashboard, log? "As today" means go and read what today does. Is a step there only for a case that cannot happen? Cut it.
- **What a phase or feature found broken, it fixes** before it is offered for `main`.
- **Keep the state on the epic**, not in your head: rulings, results, what is left. Your context can be cleared at any time.
- Write long issue and PR bodies to a file and pass `--body-file`. GitHub calls time out now and then: retry, and confirm a merge by its state.

## 6. Emulators and QA

`qa-run` and the QA README hold the rules. Beyond them:

- **When:** once, on the feature's tip, after the last task has merged. `qa.ps1 select -Base main` names the scenarios the change touches. Add one for the feature itself. Tell him the list and the length before the first run.
- **From where:** the feature's worktree, which needs `npm ci` in `ShinyBotHunter.Qa/dashboard` and in `PokemonDashboard` once. No edit, pull or checkout there while it runs.
- **How:** in the background, one `run` with the comma list. Its log and run folders are in that worktree's `qa-runs/`; the folder names are in UTC.
- **A leftover stops the next run.** A stopped starter or milestone scenario leaves entries in the local stores, and the scenario refuses to start until they are gone. Look at each one, show him the list, and delete only on his word.
- **Reach a store only through the QA helpers**, which refuse a host that is not this PC. A look outside a scenario is a temporary `zz-*.spec.ts` in the QA folder, deleted after.
- **A failure** is read to its cause before anything is changed. A timing fix passes when five runs in a row pass. Say which scenarios ran on an older commit.
- **What he sees:** windows open on his screen and can take the keyboard. Hold every window while `mpc-be64` or Kodi plays. Dolphin stays silent.
- **"Stop"** means now: stop the run by its task id, `qa.ps1 clean`, tell him what was left, and start nothing until he says so.
- **A recording for him** is one video with the milestone card, the Admin window and the emulator together.
- **A spiking session** asks you before its first emulator. Say yes only when nothing of yours runs, then keep off the emulators until it says "PC free". Your yes is about the PC; the owner's word it must have itself.

## 7. Talking to him

- He is often on his phone and sees only your last message. It must stand alone: what is done, what is not, what you need, in plain words with one example where it helps.
- Say what was tested and what was not. "Started" is not "passed". When you were wrong, say so first.
- One question at a time, at the end, naming exactly what would happen. No calendar estimates for the work; an emulator run's length is a fact and is welcome.

## 8. Finish

Close the feature as `feature-workflow` says, with the QA results and gaps in its doc. After the merge to `main`: close the epic, remove only the worktrees and branches you made, and tell him what a release would need (migrations, "update the bot and the dashboard together", an older version that can no longer start). The release itself is `version-bump`, when he runs it.
