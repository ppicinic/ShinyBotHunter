# Resync: caught Pokémon follow what they evolved into

Status: implemented on `feature/caught-resync`, which starts from `feature/milestone-evolution-coverage`. Not on `main` yet: the owner decides, and `feature/milestone-evolution-coverage` goes in first. The owner's go-ahead, 2026-12-25: "do the resync that mock looks good"
Last updated: 2026-12-27
Related: [Milestone amounts: evolution lines](milestone-evolution-coverage.md) (this was its Part 4), [HGSS state reader](hgss-state-reader.md), [Mock](caught-resync-mock.html)

## Problem

A caught record keeps the species it had when it was caught. After the operator evolves a Weedle, the milestones still count a Weedle. Nothing corrects it.

## What the owner asked for (2026-12-25)

1. "Shedinja should get added as a new caught pokemon and the ninjask should update the nincada."
2. "We should keep the original species it was caught as."
3. "We should not update pokemon if we see them on a different save file for future trades to do breeding."
4. "If we cant find the pokemon we can leave alone."
5. "The resync action should also give a draft of the changes for that save file and then have a commit button so it can be reviewed."
6. "Read from party and box data. A button. This might be its own tab maybe. I can pick an active bot. Press resync. Get the diff and commit or cancel."

## The tab

A **Resync** tab in the Admin window:

1. Pick one of the active bots. The list shows each bot's position and game file.
2. **Resync** reads that game's party and boxes and shows the draft. Nothing is stored yet.
3. The draft lists each change: `Weedle → Kakuna`, with its milestone and PID, and `New: Shedinja`. Under it, how many records already match and how many were not found. With no change it says so and there is no **Commit**.
4. **Commit** stores the whole draft. **Cancel** throws it away. Picking another bot also throws it away.

The button is off while a hunt is running on that bot. It works when the bot is idle and when a hunt waits for **Resume**, the same two states in which a bot takes an action today.

The tab says "Save your game first". The read is of the running game, so an evolution committed here and then lost to a reset would leave a wrong record, and resync never turns a record back.

## Rules

- **Which records.** Only those of the picked bot's game file. A Pokémon in the party or boxes that was caught on another file is not in the draft, and neither file's records change (3).
- **Match.** The same PID, and the species seen is one the record's species can evolve into in that game, by one step or more. The same species is "already matches". Anything else, a species that is not a later evolution included, is left alone.
- **Not found.** A record whose Pokémon is in neither the party nor a box (day care, traded, released) is left alone (4).
- **Update.** Species, name, form and gender take the values seen. Gender is included because an Azurill can change gender when it evolves in these games. Everything else stays as at the catch: level, IVs, nickname, milestone.
- **Original.** The record keeps the Pokémon as it was caught, written at its first change only: Weedle → Kakuna → Beedrill keeps Weedle. A record without it was never changed, so existing records need no one-time update.
- **Shedinja.** A Nincada record becomes Ninjask only, never Shedinja. A Shedinja seen with the PID of a record caught as Nincada on this file gets a record of its own, once, with the same milestone and Nincada as its original. The games copy the Nincada, PID included, and change the species (`CreateShedinja` in the Ruby and Emerald sources, `EVO_LEVEL_SHEDINJA` in Platinum's, `_02076CE6` in `asm/unk_020755E8.s` of HeartGold's, which copies the Pokémon, sets species 292 and never writes the PID). HGSS and Platinum give one only with a free party slot and a Poké Ball in the bag.
- **Totals do not move.** Encounters, shinies and the shinies caught of a milestone stay as they were. A Shedinja record fills its row but is not one more shiny caught: the card shows missed shinies as encountered minus caught, so counting it would hide a real miss.
- **Commit stores what was reviewed.** It reads the game again and compares. If the changes are no longer the same, it stores nothing and shows the new draft. A commit that fails halfway is finished by pressing **Resync** again, since changes already stored then match.
- The counts windows update after a commit, as after a catch.

## Games

| Game | Party | Boxes |
| --- | --- | --- |
| HeartGold, SoulSilver | read today | read today |
| Ruby, Sapphire | read today | read today; read on the emulator in the first slot of box 1 and, on Sapphire, in the last slot of the last box |
| Diamond, Pearl, Platinum | read today | read since #1368: 18 boxes of 30, read on the emulator on all three on 2026-12-26 ([research](../research/dppt-starter.md#the-pc-boxes)) |

## Two choices

Both were put to the owner on 2026-12-25 with the recommendation below. He gave the go-ahead without answering them, so the recommendations stand until he says otherwise.

- **A milestone with "Later evolutions cover earlier ones" unticked**, which is every milestone saved before that switch, counts what each Pokémon was caught as. Its rows count only their own species, so counting the current one would empty the Weedle row after a Weedle became a Kakuna, and the bot would hunt a Weedle again. With the switch on, rows count what each Pokémon is now. A Shedinja record counts as a Shedinja either way: as a Nincada it would fill a Nincada row a second time from one catch.
- **Diamond, Pearl and Platinum** are the last task, once their box address is found on the emulator. The only catches the bot records there today are starters. Done in #1368: the tab reads their boxes too.

## Not in this feature

- No resync by itself on **Resume** or on a timer, no undo, no choosing single lines of a draft.
- No record for a Pokémon the bot did not catch. Shedinja is the one exception.
- No tracking of trades between files.

## Production

No update of existing records is needed. A commit on the real bot writes to the caught records, on the operator's own click. An older version of the bot cannot read the caught records once one holds an original; the release note says so.

## QA

- Hermetic: one and two steps, a branch (Kirlia to Gallade), a species that is not a later evolution, another file's Pokémon, not found, both halves of a Nincada, Shedinja alone, a second resync that changes nothing, a second evolution that keeps the first original, the totals unchanged, the game changed between draft and commit.
- Emulator, on QA copies, once per game family: seeded caught records for Pokémon really in a save's party and boxes, then the tab: draft, **Cancel** stores nothing, **Commit**, the counts window, and a second **Resync** with no changes.
- No Nincada is evolved on the emulator: the PID is settled by the sources above, and the Ruby and Sapphire scenario reads such a pair from a save.

### Results on the emulator (2026-12-26 and 2026-12-27)

All on QA copies and the local stores. The runs of 2026-12-27 are on `63a89b28`, with every task merged.

| Scenario | Result | Run folder (gitignored) |
|---|---|---|
| `caught-resync` (SoulSilver, then Sapphire) | passed, on `6716289b` and again on the final version | `20261227-013131-…`, `20261227-072237-…` |
| `caught-resync:pt` (Platinum) | passed | `20261227-072147-…` |
| The box readings on Diamond, Platinum and Pearl | passed ([research](../research/dppt-starter.md#the-pc-boxes)) | `20261226-dppt-boxes` |
| `rs-milestone-gender`, `hgss-milestone-line`, `hgss-milestone-editor` (they share helpers with it) | passed | `20261227-072353-…`, `20261227-072523-…`, `20261227-073422-…` |
| `dppt-starter-cycle` (its launch code moved to `dppt-starter.ts`) | passed on Platinum: 30 attempts, 10 per starter, no missed continue, median reset to starter out 66.8 s. A first run was stopped by the owner during Chimchar | `20261227-180258-…` |

- **Resync** answered 61 to 230 ms after the click, on all three games.
- **Not run:** the tab on HeartGold, Ruby, Diamond and Pearl. HeartGold and Ruby share their tables with SoulSilver and Sapphire; on Diamond and Pearl the boxes were read, but not through the tab.
- **Not run:** the other DPPt starter scenarios and the Jirachi ones, whose shared helper files changed.
