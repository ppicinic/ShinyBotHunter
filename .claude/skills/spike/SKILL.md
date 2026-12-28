---
name: spike
description: Do an emulator spike for ShinyBotHunter - find on the real game what a hunt needs (the bytes each press changes, the waits, the timings) and write it up as a research doc. Holds what a spiking session obeys before it starts an emulator, how its rig stays apart from the bot and from QA, and what the doc must contain. Use when the owner says to spike something, or to start a fresh spiking session.
---

# Do a spike

"Do a spike" means go and do it: run the game, find the answer, write it down. Do not reply with what the spike would need to prove, and do not ask for a go-ahead to start. A spike writes no bot code: it ends in a research doc, then a spec the owner reads.

Read `AGENTS.md` and `docs/AGENTS.md` first. Rules 16 and 17 decide what a spike has to find.

## Before an emulator starts

- Every launch needs a grant from the Claude Code session titled `Emulator gate`. Its grant is the owner's word; being told to do a spike is not. Find it by its title in the session list (its id changes) and send it each run you want, marked single or multi emulator, at most 5 queued. Launch only on its grant, one run for each grant, and tell it when each run has ended, also when it failed or is no longer needed.
- No film is playing: no `mpc-be64` process, and Kodi is not playing. If one is, start nothing that opens a window; say what is waiting.
- When the gate says stop, close your emulators at once and tell it when they are closed. Ask no other session for a turn, and do not ask the owner in its place.
- One EmuHawk at a time unless the spike is about several.
- Sound stays off.

## The rig

A spike runs beside the bot and QA and touches neither.

- **A worktree** cut from `main`, outside the primary checkout, on a `spike/<name>` branch. Add it to the session so the owner can open the doc.
- **A run folder** `ShinyBotHunter.Qa/dashboard/qa-runs/<date>-<name>-spike/` in that worktree. Scripts, logs, screenshots, ROM copies and saves all live there. Nothing in it is committed.
- **EmuHawk** from the QA install `C:\BizHawk-2.11`, started as the backend starts it (`--open-ext-tool-dll=BotServer`) with `--config=` pointing at a config copy in the run folder. Never change the install's `config.ini` and never replace its `BotServer.dll`. The copy sets Save RAM to the run folder and, on NDS, a fixed clock.
- **Its own ApiHawk ports**, 20600 and up, set by `BIZHAWK_COMMAND_PORT` and `BIZHAWK_MEMORY_PORT`. Check they are free and that no other EmuHawk is running before the launch.
- **Copies** of the ROMs and of pristine saves. Never the owner's own ROMs or saves, and never a staged QA save.
- **No backend and no dashboard** unless the spike is about them. Then it runs on local stores only and off ports 5000 and 5001. 192.168.1.4 is production: starting a backend against it is a write.
- **Stay off** `D:\BizHawk-2.11`, the primary checkout, QA's run folders, and the `sbh_plantest` database.
- **Closing.** Record each EmuHawk's process id at launch and close it by its main window, then wait for it to exit. Never kill it: that loses its Save RAM. Close only what the spike started.

A working rig to copy from is the newest `*-spike` run folder in a spike worktree on this PC (a launch script, a close script, the config copy maker and a Python probe over ApiHawk). The decompilations cloned for earlier spikes are `D:\Code\_spike_poke*`. ApiHawk's two servers and their operations are in `docs/architecture/system-overview.md`.

## What to find

- For every press or macro the hunt will send: the memory value that changes when it lands, read on the running game. Time is never the check.
- Reach each value by the game's own pointer chain from a static, read from the decompilation and then seen in live RAM. A heap address moves between boots: boot twice before trusting one.
- Sweep each wait frame by frame, on every flavor and revision the hunt covers, and on the inputs that change timing (name length, text speed, gender).
- Where a press's drop cannot be proven by any read, say so. Do not invent a byte for it.
- Run the whole cycle several times and time it.
- When a result means the plan cannot work as asked, stop and report.

## The research doc

`docs/research/<name>.md`, committed on the spike branch. The existing ones are the model. It holds:

- The date, the rig, and each ROM's header, revision and hash.
- What was run and how many times, and what was not run.
- What was found, each address named with its static, its offsets and the values seen.
- Every measured wait with its sweep.
- What the owner decided, as he decides it.
- The files in the run folder and what each one did.

Write "seen" only for what the running game showed. Mark anything read from a decompilation or recalled as that.

## After

The spec goes in `docs/specs/`, written with the owner. Open questions stay in it until he answers them. Code waits for his go-ahead, and goes through the `feature-workflow` skill. Do not commit, push or open a PR until he says so.
