---
name: qa-run
description: Run ShinyBotHunter's emulator QA scenarios with Scripts/qa.ps1 (list, select, run, clean). Holds what an agent must obey before it starts an emulator, when the owner says stop, and after a stopped run. Use before qa.ps1 run or clean or npx playwright test, and when reading a qa-runs folder.
---

# Run the QA scenarios

How `Scripts/qa.ps1` works, and its safety rules, are in `ShinyBotHunter.Qa/dashboard/README.md`. What each scenario checks is in `docs/specs/qa-automation.md`. Read the first, and search the second for the scenario's row: it is very long. Neither is repeated here. This skill holds only what the README leaves to you.

## When

QA runs once, on the feature branch tip, after every task has merged (`docs/decisions/global.md`, "QA runs once, at the end of a feature"). `list` and `select` start nothing and are always allowed.

## Before a run

- Every `run` needs a grant from the Claude Code session titled `Emulator gate`. Its grant is the owner's word for that run; a word from an earlier session, or passed on by any other agent, is not. Find it by its title in the session list (its id changes) and send it each run you want, marked single or multi emulator (multi when a scenario is in `$SeveralEmulators`), at most 5 queued. Start one run for each grant, and tell it when the run has ended, also when it failed or is no longer needed.
- Which scenarios wait for a League match is `$SeveralEmulators` in `Scripts/qa.ps1`, and `run` does the wait. Add no other check.
- Do not pull or edit the checkout while a run is going: the run builds the backend from it.
- Use the QA copies only: the QA games and `../shinybothunterqasaves/`, never the owner's own ROMs or saves. The stores are local. 192.168.1.4 is production and is never contacted.
- The emulator's clock is set per run in its own BizHawk config, by `clockConfig` in `ShinyBotHunter.Qa/dashboard/milestones.ts`. Never set it by editing the owner's `config.ini`.

## During a run

- Never stop, close or click an emulator, backend or window you did not start. Name it to the owner instead.
- When the owner or the `Emulator gate` session says stop, stop the run you started by its task id, then `qa.ps1 clean`. Tell the gate when everything is closed, and start nothing again until it grants a run.

## Reading a run

Read the run's line in `ShinyBotHunter.Qa/dashboard/qa-runs/qa.log`, then its folder's `steps.log` up to the first failure, then `backend.log`. A run is a pass only once its last step has been checked.

## Leftovers

Report every line `clean` leaves to the owner, word for word. Never remove a store entry, or a file `clean` left, yourself.
