# Spec: shiny starter hunt on Diamond, Pearl and Platinum

Status: Built: every code task is merged to `feature/dppt-starter-hunt` (2026-12-09). QA (T11, #783) ran on the feature tip on 2026-12-09: every scenario passes; NFR-1 was missed at its first limits and the owner accepted the built times (see [QA on the feature tip](#qa-on-the-feature-tip-2026-12-09)). Approved by the owner, 2026-12-08; what the build decided beyond the requirements is under [As built](#as-built).
Last updated: 2026-12-21
Owner: Phil
Related: [research: the spike](../research/dppt-starter.md) (the source for every address, tile, frame and timing here), [RS starter hunt guide page](../guide/04-hunts/03-rs-starter.md) (the hunt this mimics), [game profile spec](game-profile.md), [HGSS state reader spec](hgss-state-reader.md), [static encounter milestones spec](static-encounter-milestones.md), [Recent Encounters windows spec](recent-encounter-windows.md), [QA automation](qa-automation.md), [feature workflow](feature-workflow.md), the decision [Hunts act as a human would](../decisions/global.md).

## Summary

The **Shiny Starter Hunt** action gains two game sets: Diamond and Pearl (`DP`) and Platinum (`Pt`). It works as the Ruby and Sapphire hunt does. Each emulator plays its own copy of the ROM, the bot makes that copy's save from a new game, and every attempt soft-resets to the save, takes the chosen starter, plays into the first battle and reads the starter once it is out. A shiny parks the emulator for the owner, who plays the battle and the scene after it and presses Resume; the bot then saves and records the catch.

Three things are new against Ruby and Sapphire:

1. **Each starter entry sets the trainer's name, the trainer's gender and the rival's name.** The bot makes the save with them and checks the save file afterwards.
2. **Macros wherever possible, the game's state only where it is really needed.** The whole attempt is fixed-wait macros made from frame sweeps: the reset, the continue, and one macro per starter from the save tile to the last press before the battle. The lake scene and the text after the starter print the names the entry sets, so those waits are swept with 7-letter names, the longest, and fit every shorter name. State is read to check where each macro ended, to read the starter, to type the names when the save is made, and to find SAVE on Resume.
3. **The six starters are entries of the static encounter game data, and the bot ships a milestone for each.** Each starter entry of a hunt picks its own milestone.

Measured in the spike: about 64 s a reset on Platinum and about 86 to 100 s on Diamond, at normal speed, to the starter being out in battle. At 8 emulators that is about 450 resets an hour on Platinum and about 290 to 330 on Diamond.

## Decided by the owner (2026-12-07)

These are settled; the requirements below carry them. The research doc has the wording.

| Decision | Where it lands |
|---|---|
| The starter is read only after it is seen: out in the first battle | FR-13, FR-14 |
| Two flavors, `DP` and `Pt` | FR-1 |
| Trainer name, trainer gender and rival name per starter entry | FR-6, FR-8 |
| A game file name per starter entry | FR-6 |
| A required female per starter entry; a shiny male then resets and counts as a miss | FR-16 |
| On a shiny the owner plays the battle and the scene; Resume saves and records | FR-17, FR-18 |
| Two continue macros per flavor: plain for Launch Bot + Continue, random for the hunt | FR-4 |
| Fixed waits are the swept frames plus 5; the orchestrator may raise the margin if QA fails | FR-4 |
| Battle Scene stays on; fast text is the only option changed | FR-9 |
| Static encounter game data for each starter, both flavors | FR-19 |
| Macros wherever possible; state only where really needed (2026-12-08) | FR-4, FR-8, FR-14, FR-18 |
| One milestone per starter entry (2026-12-08) | FR-6 |
| Six shipped milestones, one per starter per flavor (2026-12-08) | FR-25 |
| Ruby and Sapphire are left alone: one milestone per hunt, no new fields (2026-12-08) | FR-6, FR-7, G6 |
| The trainer name and the rival name are required; no default for either (2026-12-08) | FR-6, FR-7 |
| Diamond and Pearl reach the starter by one press list per gender (a boy 30 presses to YES, a girl 29): a scene macro per gender joined in front of a pick macro per starter; fixed waits = swept frames + 5; each gender's list fits a 1-letter and a 7-letter name; Platinum keeps one macro per starter (2026-12-08) | FR-4, FR-14 |
| Pearl is covered by a QA run after the build | QA |

## Goals

- G1: the starter hunt runs on Diamond, Pearl and Platinum from the same dashboard action, with the same waves, parking and Resume as Ruby and Sapphire.
- G2: the bot makes each copy's save itself, with the entry's name, gender and rival name, and proves it from the save file.
- G3: a reset is as fast as the game allows: within 3 s of the swept floor on Platinum (62 s) and within 5 s on Diamond (86 s).
- G4: every press after the continue is confirmed by the state it changes; every wait ends in the awaited state, cancellation, or a stop that says what it saw (AGENTS rule 16).
- G5: the bot never resets a Pokémon it has not read.
- G6: Ruby and Sapphire behave exactly as today.

## Non-goals

- Anything else on these games: wild encounters, navigation, training, Pickup, boxes, plans, eggs, other static encounters. Both profiles declare the starter hunt and, for [Resync](caught-resync.md) only, the box read.
- Playing the first battle or the scene after it. The spike showed both are text only and a script got through them, but the owner plays them.
- Reading the starter before it is seen. It is in the party about 37 s earlier on Platinum; the owner turned that down.
- Other revisions or languages. The hunt is built on US Diamond and Pearl revision 5 and US Platinum revision 1.
- Setting the name, gender or rival on Ruby and Sapphire.
- The Others page of the name screen. Names are A to Z, a to z and 0 to 9.
- Wild encounter tables, maps or pathfinding data for these games.
- Any change to ApiHawk or the BizHawk fork.

## Requirements

| ID | Requirement | Priority | Verified by |
|---|---|---|---|
| FR-1 | `GameFlavor` gains `DP` and `Pt`, added after `RS` so stored values do not move. `RomVersion` gains `Diamond`, `Pearl`, `Platinum`. `RomInfoService` maps game codes `ADA` and `APA` to `DP` and `CPU` to `Pt`, with tested revisions 5 and 1. `LegalityService` treats both as Gen 4. | Must | Unit tests on the header read for the three codes; unit test that both flavors analyse as Gen 4. |
| FR-2 | One address table type for these games with two tables: Diamond and Pearl share one, Platinum has the other. Every member carries the comment the other tables carry (symbol or "observed", root or offset, where it was seen). The party members (`Anchor`, `PartySize`, `PartySlots`, sizes, Gen 4 scheme, pointer addressing) and `RunWatchX` / `RunWatchY` take the research doc's values. A revision other than 5 (`DP`) or 1 (`Pt`) refuses the launch. | Must | Unit test: the wrong revision throws naming the flavor and revision; the right one returns the table. |
| FR-3 | Two profiles, `DP` and `Pt`, registered in `GameProfiles`. Each declares `HasSoftResetStarterHunt` and `CanReadBoxes` only, uses the Gen 4 party parser HGSS uses, and has a state reader (FR-12) and the starter hunt part (FR-5). The Gen 4 parser is proven on these games by parsing one party block from each, captured on the emulator by the task and committed as a test fixture (the spike kept the species and personality values, not the raw blocks). | Must | Unit test: the Diamond block and the Platinum block parse to the species and personality value read when they were captured. |
| FR-4 | Macros under `Macro/Configs/DP/` and `Macro/Configs/Pt/`, each with `SoftReset`, `ContinueGame` and `ContinueGameWithRandom`. Platinum has `SelectStarterTurtwig`, `SelectStarterChimchar` and `SelectStarterPiplup`; Diamond and Pearl have the same three names for the pick, from the briefcase text to the yes, and `SceneToStarterPickBoy` and `SceneToStarterPickGirl` from the save tile to the last lake box, picked by the entry's `TrainerGender`; the steps send the scene and the pick as one press list. Platinum's `SelectStarter…` macro, and Diamond and Pearl's scene and pick together, run from the save tile to the last press before the battle opens. Every wait is the swept frames plus 5. The waits at text that prints the trainer's or the rival's name are swept with both names 7 letters long. The random wait is 0 to 120 frames and sits before the press that loads the save. Platinum's reset, continue and pick up to the yes are the research doc's, soaked 30 of 30. Diamond's chain to YES is swept on four saves, a 1-letter and a 7-letter name for each gender: 29 presses for a girl and 30 for a boy, the same count on both name lengths; each gender's list is the later gap of its two saves + 5. Nothing is pressed after YES on Diamond. Pearl uses Diamond's macros, replayed on a Pearl save of each gender. | Must | The task's replay: each macro reaches its end state with names of 1 and 7 letters. QA: `ContinueGame` reaches the anchor tile from Launch Bot + Continue on each game; the hunt's soak (QA below). |
| FR-5 | The starter hunt's three classes (`StarterHuntEvent`, `MultiStarterHuntEvent`, `StarterSaveFiles`) stop naming `GameFlavor.RS`. The flavor comes from the entry's ROM. What differs per game moves behind one part on the profile, with two implementations: Ruby and Sapphire's (today's code, moved, not changed) and the one for these games. The part does four things: makes the new save, takes the starter and plays until it is out, saves after a shiny, and reads the trainer ID from a save file. A profile that declares `HasSoftResetStarterHunt` without the part fails at startup. | Must | Existing RS unit tests pass unchanged; QA `rs-starter` passes on the feature tip. |
| FR-6 | Each starter entry carries, beside today's `GameName`, `Starter`, `RecordingName` and `RequireFemale`: `PhaseName` (the entry's milestone), `TrainerName`, `TrainerGender` (`Boy` or `Girl`) and `RivalName`. On `DP` and `Pt` the milestone is per entry and the hunt has no milestone of its own; `PhaseName`, `TrainerName` and `RivalName` are required, with no default for any of them. Empty `TrainerGender` is `Boy`. The rival's name is always typed on the name screen; the game's own list of names is not used. `RecordingName` is the game file name the entry's encounters are filed under; empty falls back to the ROM's name, as today. The hunt's record of which starters are done is kept per entry milestone. Ruby and Sapphire keep one milestone for the whole hunt, as today. | Must | Unit tests on the start arguments. |
| FR-7 | Start refuses with a 400 and one sentence. On a `DP` or `Pt` entry: no trainer name ("Every Diamond, Pearl or Platinum starter needs a trainer name."); no rival name ("Every Diamond, Pearl or Platinum starter needs a rival name."); no milestone ("Every Diamond, Pearl or Platinum starter needs a milestone."); a name that is not 1 to 7 characters of A to Z, a to z, 0 to 9 ("TrainerName must be 1 to 7 letters or digits."; the same for `RivalName`); a gender that is not `Boy` or `Girl`; a milestone made at another starter's place or at any other place ("That milestone is for Chimchar at Lake Verity."); a milestone with no location is accepted. On any entry: a starter the ROM's flavor does not have ("Platinum has Turtwig, Chimchar and Piplup."). On a Ruby or Sapphire entry: any of the four new fields set ("Milestone per starter, trainer name, gender and rival name are for Diamond, Pearl and Platinum."). Today's refusals stay. | Must | Unit test per refusal. |
| FR-8 | **Making the save.** For a copy with no save, the bot plays from the title screen to the anchor tile (FR-19's anchor for the flavor) and saves there: the intro's text with B, the info menu, the touch on the Poké Ball, the gender, the trainer's name, the rival's name, the rooms and the walk, fast text, and on Platinum Rowan's scene on Route 201 and the step that faces the briefcase. Fixed stretches are macros and `M` moves on the research doc's tiles, as on Ruby and Sapphire. State is used only for what the entry sets: the gender, both names and the yes/no answers after them are pressed from the intro's state (research doc, "The pointer chain", new game intro), and each letter is typed the confirmed way (cursor bytes, then the name's length and buffer). | Must | QA `dp-starter-newsave`, `pt-starter-newsave`. |
| FR-9 | Fast text is set from the in-game menu before the save, and it is the only option changed. | Must | FR-10's check of the options byte. |
| FR-10 | **Checking the save.** After the save is flushed and the emulator closed, the bot reads the save file: it picks the newer general block by its footer, and reads the trainer's name, gender, rival's name, text speed and trainer ID at the research doc's offsets. A name, gender, rival or text speed that differs from the entry is a save to wipe and make again, at most `SaveTrainerIdRetries` times in all, then a stop naming what differed. A trainer ID that another save on the console already has is remade as on Ruby and Sapphire. | Must | Unit tests on the file reader with the spike's two save files' general blocks; QA newsave scenarios. |
| FR-11 | An existing copy whose save was made with a different trainer name, gender or rival name than the entry asks for is wiped and made again before the hunt uses it. A retired or parked copy is never touched, as today. | Must | Unit test on the decision; QA `dp-starter-rename`. |
| FR-12 | **State reader** for both flavors: one opcode `0x05` request per snapshot over the research doc's chain, returning the shared `GameSnapshot`. It tells apart: free to move; a field task with its task function, the script's waiting function and, for the start menu, its cursor, state and entries; the starter choice being open; the battle before the menu; the battle menu (app state 9, command 5, menu byte 1). The map and tile come from the save data's map, x and y. | Must | Unit tests with scripted memory for each screen; QA trace of one cycle per game. |
| FR-13 | **An attempt.** (1) Run `ContinueGameWithRandom`. (2) Wait for free to move on the anchor map and tile with an empty party. (3) Run the entry's `SelectStarter…` macro and check it (FR-14). (4) Wait for the battle menu with the starter out (FR-12). (5) Read party slot 1, with no wait: the starter has been there since it was given; its species must be the entry's starter. (6) Check legality, write the encounter. (7) Reset or park (FR-16, FR-17). | Must | QA `dp-starter-cycle`, `pt-starter-cycle`. |
| FR-14 | **Taking the starter**, from free to move on the anchor tile, on every game: the entry's `SelectStarter…` macro (on Diamond and Pearl, joined behind the `SceneToStarterPick…` macro for the entry's gender, sent as one press list). It presses through to the last press before the battle: on Diamond and Pearl the step up, the lake scene, the briefcase text, the pick and the yes, 29 presses for a girl and 30 for a boy, and nothing after the yes; on Platinum A on the briefcase, its text box, the pick, the yes and the rival's talk after the starter is given. No state is read between its presses. When it has run, the bot waits for the battle to be the open app with one Pokémon in the party; that is the macro's check. From then on no press at all: the battle's opening runs to the menu by itself. The macros press A only after the starter is given (on Platinum B answers no to the rival and the talk loops). | Must | Unit test with scripted snapshots: the entry's macro is the one run, and no press is sent once it has ended. QA cycles. |
| FR-15 | **What a wait does when it runs out.** Step 2 with an empty party: the reset or the continue missed; the bot soft-resets and runs the attempt again, and stops after 3 in a row. Any wait with a Pokémon in the party that is not yet read: the bot stops that emulator and names the screen it saw. It does not reset. A party read that fails or shows another species: stop, as on Ruby and Sapphire. A soft reset whose gate (the `[Anchor]` read failing on two polls in a row) does not pass within 5 s: stop, naming the screen, with no retry. | Must | Unit tests for both branches. |
| FR-16 | Not shiny: `SoftReset`, then the next attempt. Shiny but not female with `RequireFemale` set: the same, with the loud log line Ruby and Sapphire has; the encounter row is already written as a shiny, so the counts card shows it as missed. Shiny but illegal: reset, with the row marked as failed legality, as today. | Must | Unit test on the keep decision; QA `pt-starter-shiny-male`. |
| FR-17 | A shiny that is kept parks the emulator in the battle, the wave closes, the next entry starts, and the dashboard shows Waiting with Resume, all as today. The log line says to play the battle and the scene after it until the game can be saved. | Must | QA `pt-starter-shiny`. |
| FR-18 | **Resume.** The snapshot must read free to move; otherwise Resume is refused with "Finish the battle and the scene after it, then press Resume." and the shiny stays parked. Then: X, confirmed by the start menu's task and its input state; the cursor moved to SAVE by the menu's live entries, read from state because the owner may have left the cursor anywhere (SAVE is id 4; the menu gains POKéMON after the first battle); then the save's presses and waits as fixed waits, swept by the task; flush. The save is proven from the file: its newer general block has higher footer counters (save counter, block counter) than before Resume; an ordinary save raises the block counter alone. Then the catch is recorded and the copy retired, as today. | Must | QA `pt-starter-shiny`, `dp-starter-shiny`. |
| FR-19 | Static encounter game data: `Data/DP/static-encounters.json` and `Data/Pt/static-encounters.json` with the three entries each from the research doc (Lake Verity at map 334 (81, 845) facing up; Route 201 at map 342 (113, 854) facing left; `Gift`, not walkable). The milestone loader accepts a data folder that has only this file, for the versions the profile names. Both profiles expose the entries as their milestones, so **New from game data** offers them. The hunt takes its anchor map and tile from the entry of the starter it hunts. | Must | Unit test: a folder with only the static file loads three static milestones per version. |
| FR-20 | Settings files `Configs/Events/DpStarterHunt.json` and `Configs/Events/PtStarterHunt.json`, the same shape as `RsStarterHunt.json` without the keys these games do not use. `StarterMacros` names the flavor's three; on `DP` the steps put `SceneToStarterPick` plus the entry's gender in front of it. Each flavor's hunt loads its own file at Start, so a bad file is a refused start. `SaveMenuActionId` is 4. The battle wait's budget is 60 s on `DP` and 90 s on `Pt`. No new key. | Must | Unit tests on load and validation. |
| FR-21 | Registry and dashboard: the action's **Game** list gains `Diamond / Pearl` and `Platinum`. The starter boxes and Emulators show for every mode but HeartGold / SoulSilver; the hunt's own **Milestone** field shows for Ruby / Sapphire only. **Starter** becomes a list of the six names plus Ruby and Sapphire's three. On the two new modes a starter box gains **Milestone** (the milestones of the box's game), **TrainerName**, **TrainerGender** (a list) and **RivalName**, and Start stays greyed until Milestone, TrainerName and RivalName are filled. The milestone editor's version list and the counts card's game name know the three games. The dashboard's `GameFlavor` type gains the two values. | Must | Dashboard unit tests on the schema; QA through the Admin UI. |
| FR-22 | Launch Bot and Launch Bot + Continue work on the three games: the second runs the flavor's `ContinueGame`. The only other action listed for a bot on these flavors is Wild Encounter, from the [Diamond and Pearl](dp-wild-hunt.md) and [Platinum](pt-wild-hunt.md) wild hunts. | Must | Unit test on the action list; QA. |
| FR-23 | Log lines keep the `[StarterHunt]` prefix. Per attempt: the copy, the time from the reset to the anchor, to the starter given, and to the starter out; the species, personality value, gender and whether shiny. Every stop says the screen it saw. | Must | QA parses them. |
| FR-25 | Six shipped milestones, as `Phases/RS/Starters.json` is shipped today: three under `Phases/DP/` and three under `Phases/Pt/`, one per starter, each named as its game data entry (`Lake Verity - Turtwig`, `Route 201 - Piplup`, and so on), holding that one species with amount 1, and located at its game data entry (FR-19) so FR-7's check passes for the matching starter. | Must | Unit test: each file loads, names a species its flavor's static data has, and its location resolves to that entry. |
| FR-24 | Guide: a new page `docs/guide/04-hunts/09-dppt-starter.md` and its line in the contents, written for the owner as the RS page is: what you need, how to start, the three new fields, what the bot does, what to do on a shiny (play the battle and the scene, then Resume), the refusals and stops. The dashboard page and the architecture doc's two axes are updated. | Must | Reviewer reads them. |

### Non-functional

| ID | Requirement | Verified by |
|---|---|---|
| NFR-1 | Reset to the starter out, median over 20 attempts at normal speed: under 75 s on Platinum, under 100 s on Diamond (the owner, 2026-12-09, after QA measured the built cycle at 69.3 s and 93.8 s; first written as 65 s and 91 s from the spike's hand-driven cycles). | QA log. |
| NFR-2 | A new save, title screen to saved: under 6.5 minutes (6 until 2026-12-21, #1305). Not tuned beyond that (the owner: "decently fast and stable, but not go crazy"). | QA log. |
| NFR-3 | 30 attempts in a row per game, 10 per starter, with the chosen starter read every time and 30 different personality values. | QA soak. |
| NFR-4 | New things are limited to the list under "What is added". No package, no project, no change to ApiHawk. | PR descriptions. |

## Design

### The two flavors

A flavor is one set of macros, one profile, one phase folder and one game set for the encounter log. Diamond and Pearl share all four. Platinum differs in where the save is, what a reset replays and which battle follows, so it has its own. The address table type is shared, because the chain has the same shape on all three games and only the roots and a few offsets differ; the two tables are the research doc's two columns.

Adding a flavor is one `Create` method per profile, the macros and the data folder, as the architecture doc says. What this feature adds beyond that is the part in FR-5, because the starter hunt was written for Ruby and Sapphire alone.

### One hunt, two sets of steps

`MultiStarterHuntEvent` (waves, copies, parking, Resume) and `StarterHuntEvent` (the attempt loop, the read, legality, the log, the keep decision) are game-neutral once the five `GameFlavor.RS` literals become the ROM's flavor. What is not neutral is listed in FR-5. That becomes one interface with two implementations, reached through the profile:

- **Ruby and Sapphire**: today's code moved out of the event and `StarterSaveFiles` without a behaviour change: the `CreateNewSave` macro, the starter macro and held B, `RsStartMenuService`, `Gen3SaveFile`.
- **Diamond, Pearl, Platinum**: FR-8, FR-14, FR-18 and FR-10's file reader, one implementation for both flavors. It reads what differs from the address table and the static entry's anchor.

This is the interface AGENTS rule 2 allows: two real implementations on the day it lands. The architecture doc already says the hunt orchestrations stay separate "until a third game shows what they share"; this is that game. The HGSS hunt (`MultiShinyHunterEvent`) is not touched.

### The attempt

```mermaid
stateDiagram-v2
  [*] --> Continue: SoftReset done or first launch
  Continue --> Anchor: ContinueGameWithRandom ran
  Anchor --> Continue: not at the anchor, party empty (reset again, 3 at most)
  Anchor --> Take: free to move on the anchor tile
  Take --> Battle: starter given, battle app open
  Battle --> Read: app state 9, command 5, menu 1
  Read --> [*]: unreadable or wrong species (stop, no reset)
  Read --> Continue: not shiny, or shiny but not kept (SoftReset)
  Read --> Parked: shiny kept
  Parked --> Saved: owner plays on, Resume
  Saved --> [*]
```

### Macros wherever possible, state only where really needed

The owner's rule (2026-12-08): use a macro wherever possible, and state only where it is really needed.

| Stretch | How | Why |
|---|---|---|
| Reset to the save loaded | Macro | Swept to the frame, plus 5. |
| Save tile to the last press before the battle | Macro, one per starter (on Diamond and Pearl behind a scene macro per gender, in one press list) | Platinum's part up to the yes is swept and soaked. Diamond's chain to the starter is swept, and waiting up to 8 frames too long at every press still reached the starter, so a wait that is too long does no harm. The text that prints a name is therefore swept with the longest names and the same waits fit every entry. |
| Battle open to the starter out | No press | The opening runs by itself. |

Where state is really needed:

| What | Why a macro cannot do it |
|---|---|
| The check after each macro, and the wait for the battle menu | A macro cannot say where it ended, and the starter may only be read once it is out. |
| Reading the starter | The point of the attempt. |
| Gender, names and their yes/no when the save is made | They are the entry's, and a letter is typed by where the cursor is. |
| Finding SAVE on Resume | The owner played before it, so the menu's cursor can be anywhere. |
| The soft reset landing | A wait after the reset is a sleep; the `[Anchor]` read failing on two polls in a row shows the game has rebooted, from any screen (research doc, "Gates in place of the settles (#807)"). After a launch nothing is waited for: the copyright screen takes A before the continue's first wait ends. |

If the sweep with 7-letter names shows that no one list of waits fits both a 1-letter and a 7-letter name, the task stops and reports; that stretch is not moved to state without the owner.

### The random wait

With the clock fixed, the same press frames gave the same personality value every time, and on Platinum the value was the same whichever ball was picked. So the value is set by timing before the pick. The random wait goes before the press that loads the save, where a long wait is harmless; on the title screen a long wait lets the opening demo start. The spike's 0 to 120 frames gave 30 different values in 30 resets.

### Making the save

The spike made a new game on Pearl and Platinum from the intro's own state (`create.py`): gender by the gender byte, the names by the name screen's cursor, length and buffer, the rival's list by its cursor. That is the model. Text is advanced with B, never A: counted A presses twice landed on the info menu and went into the tutorial. The one exception is Rowan's two yes/no questions in Platinum's walk on Route 201, answered with A (YES): B answers NO and the question repeats. From the bedroom on, fast text is pressed on the options screen's own bytes and checked in the save data before the walk; the walk is the recorded tiles with `M` moves and its text a fixed swept macro; the first save is checked from the file afterwards (FR-10) (research doc, "Making the save: title, fast text, walk, first save (T7c)").

The first save is written only to the second copy in the file; the first copy is empty until the second save. So the file reader picks the block by its footer (the magic `0x20060623` and the higher pair of save counter and block counter, compared in that order), not by position. An ordinary save raises only the block counter (research doc, "The save after a shiny").

### Resume after a shiny

After the battle both games run a scene of text and then give control back: Diamond on the save tile, Platinum in the player's house. The start menu has gained POKéMON by then, so SAVE has moved; the bot finds it by its id in the menu's live entries, as the Ruby and Sapphire save does.

### The static entries

The six entries use the shape HGSS's file has. They are data for two things: the hunt's anchor (map, tile, facing) and **New from game data** in the milestone editor. The **Static Encounter** action is not offered on these flavors; that action walks to a spot with HGSS's pathfinder, and these games have no map data. The loader change is small: today it reads the wild tables first and fails without them.

### What is added

| New thing | Why |
|---|---|
| `GameFlavor.DP`, `GameFlavor.Pt`; `RomVersion.Diamond`, `.Pearl`, `.Platinum` | The two game sets and their versions. |
| An address table type with two tables | FR-2. |
| `Games/Dp/`, `Games/Pt/` profile `Create` methods (or one folder for both, the planner's call) | FR-3. |
| A state reader for these games | FR-12. |
| One interface for the starter hunt's per-game steps, with two implementations | FR-5; two real implementations. |
| A save file reader for these games | FR-10, FR-18. |
| `Macro/Configs/DP/` with 17 macros, `Macro/Configs/Pt/` with 15: the reset, the continues and the pick of FR-4 (and DP's two scene macros), `SaveGame`, and the new game's `NewGameTitle`, five intro macros, `NewGameWalk` and `FirstSave` | FR-4, FR-8, FR-18. |
| `Data/DP/`, `Data/Pt/` with `static-encounters.json` | FR-19. |
| `Phases/DP/`, `Phases/Pt/` with three milestone files each | FR-25. |
| `Configs/Events/DpStarterHunt.json`, `PtStarterHunt.json`, with no key `RsStarterHunt.json` lacks | FR-20. |
| `PhaseName`, `TrainerName`, `TrainerGender`, `RivalName` on the starter entry | FR-6. |
| Guide page `09-dppt-starter.md` | FR-24. |

Nothing is deleted except the `GameFlavor.RS` literals in the three starter hunt classes and whatever FR-5's move leaves unused.

## What the spike did not settle

Each is work for the task that needs it, done on the emulator and written into the research doc before the code relies on it (AGENTS rule 16).

1. **The sweeps that are not done.** Diamond's chain to the starter with 7-letter names; the presses from the starter given to the battle on both games; the save's own presses and waits (the spike saved with timed presses; the first save took about 15 s). Each becomes fixed waits plus 5 (FR-4, FR-18).
2. **The options screen.** No state is mapped for its cursor. FR-10 checks the result in the file. If a press there cannot be confirmed any other way, the task stops and reports.
3. **The reset.** Settled by #807: the `[Anchor]` read fails for 140 to 161 frames from 44 to 46 frames after the hold begins, from any screen; the title screen restarting by itself makes it fail for 3 frames only. The gate is two failed polls in a row, 250 ms apart.
4. **The value of the text speed byte for FAST.** The spike's two saves have it; the task reads it from them.
5. **The trainer ID offsets in the file** come from the sources and were not compared with memory.
6. **Platinum's battle result byte**, and the name screen's page field through a page change. Neither is needed by a requirement here.
7. **Pearl past the name screen**, and Diamond's macros at normal speed. Both are QA below.
8. **A shiny's battle.** No shiny came up, so the sparkle and anything a shiny changes in the opening were not seen. QA forces one.

## QA

Run once on the feature tip (the owner's rule), on the QA install, sound off, with the recording showing the milestone card, the Admin UI and the emulator together. ROM copies `D-Starter`, `P-Starter`, `Pt-Starter`. The spike's two saves (`d-lakefront`, `pt-briefcase`, trainer `Spike`, fast text) go to the QA saves folder as the cycle scenarios' start.

| Scenario | Flow | Passes when |
|---|---|---|
| `dp-starter-newsave`, `pt-starter-newsave` | Start with one entry on a copy with no save: a 7-letter mixed-case name, `Girl`, a typed rival name; cancel after the first attempt | The save file reads back the name, gender, rival and fast text; under 6.5 minutes; the first attempt reads the chosen starter |
| `dp-starter-rename` | Start again on the same copy with another trainer name | The save is wiped and made again; the file reads the new name |
| `dp-starter-cycle`, `pt-starter-cycle` | From the staged save, 30 attempts, 10 per starter | NFR-1 and NFR-3; no stop |
| `p-starter-cycle` | Pearl: a new save and 6 attempts, 2 per starter | The chosen starter each time; no stop |
| `pt-starter-shiny`, `dp-starter-shiny` | The scenario rewrites the starter's personality value to a shiny one once it is in the party; the scenario then plays the battle and the scene (first move, then B) and presses Resume | Parked with one alert; Resume refused while the scene runs; after it, one save, the file's footer counters higher, the catch recorded, the copy retired |
| `pt-starter-shiny-male` | As above with `RequireFemale` set and a shiny male value | The loud line, a reset, the hunt goes on; the card shows one missed |
| `dppt-starter-refusals` | API Start with no trainer name, no rival name, a bad name, Turtwig under Chimchar's milestone, a Ruby entry with a trainer name, Piplup on a Ruby ROM | The sentences of FR-7 |
| `dppt-starter-queue` | Platinum, two entries with their own shipped milestones, a forced shiny on the first | The first starter's encounters are under its milestone, the second's under its own; the second wave starts while the first is parked |
| `rs-starter` | The existing Ruby and Sapphire scenario | Passes as before |

## Suggested task split

| Task | Scope | Depends on | Size |
|---|---|---|---|
| T1 | Flavors, versions, ROM codes, legality, the address tables, the two profiles with the parser test, the dashboard's type and names (FR-1 to FR-3, parts of FR-21) | none | M |
| T2 | The starter hunt part: the interface, Ruby and Sapphire's implementation moved behind it, the three classes made flavor-neutral, the per-flavor settings file (FR-5, FR-20) | T1 | M |
| T3 | The state reader (FR-12) | T1 | M |
| T4 | The static data, the loader change, the profiles' milestones, the six shipped milestone files (FR-19, FR-25) | T1 | S |
| T5 | Macros with their sweeps and replays, on the emulator, and Launch Bot + Continue (FR-4, FR-22) | T1 | M |
| T6 | The save file reader and its checks (FR-10, FR-11's decision) | T1 | S |
| T7 | Making the save (FR-8, FR-9), on the emulator | T2, T3, T6 | L; the planner may split the name typing from the walk |
| T8 | The attempt and the keep decision (FR-13 to FR-17, FR-23), on the emulator | T2, T3, T4, T5 | M |
| T9 | Resume and the save after a shiny (FR-18), on the emulator | T8 | M |
| T10 | Entry fields with the milestone per entry, refusals, registry and dashboard form (FR-6, FR-7, FR-21) | T2 | M |
| T11 | QA scenarios and saves, the QA spec | T7 to T10 | M |
| T12 | Guide page and close-out docs (FR-24) | T8 to T10 | S |

T3 to T6 can run together after T1. T5, T7, T8 and T9 need the PC.

## As built

Every code task is merged to `feature/dppt-starter-hunt`. The requirements above stay as approved; where the build settled something they leave open, or does it another way, it is listed here with the code that does it. The owner's guide page is [Diamond, Pearl and Platinum starter hunt](../guide/04-hunts/09-dppt-starter.md).

### Decided during the build

1. **Three refusals the requirements did not word.** "TrainerGender must be Boy or Girl." (`StarterHuntEntry.cs:54`), "That milestone is not at a Diamond, Pearl or Platinum starter's place." (`StarterHuntEntry.cs:59`, a milestone with a location that is no starter's place), and "One hunt takes its starters from one game: Ruby and Sapphire, Diamond and Pearl, or Platinum." (`BotService.cs:170`).
2. **Mode only routes HGSS.** The server does not refuse a Mode that does not match the ROMs: `Mode` sends HGSS to the HGSS hunt, and the hunt's flavor comes from the entries' ROMs (`BotService.cs:124-128`, `:174`). The dashboard keeps them matched by filtering a starter box's Game list by Mode (`TopLevelActionForm.tsx`, `boxGames`).
3. **The box's fields come and go by Mode** through `Neq` conditions on `Mode`, the condition type the registry already had (`EventRegistry.cs:31`, `:33`, `:41-44`).
4. **The save after a shiny is proven by the file's (save counter, block counter) pair rising** (`DpptStarterHuntSteps.cs:491-500`).
5. **A missed pick stops without a reset.** A battle that does not open after the starter macro, or opens with other than one Pokémon in the party, stops that emulator, naming the screen (`DpptStarterHuntSteps.cs:375-386`).
6. **HGSS saves in `NDS\SaveRAM` read as no save** and are left out of the duplicate trainer ID check; Diamond and Pearl's and Platinum's saves are read in each other's layout and compared (`DpptStarterHuntSteps.cs:504-510`).
7. **Diamond and Pearl's scene macro for the entry's gender is joined in front of the pick macro** in one press list (`DpptStarterHuntSteps.cs:314-322`).
8. **The settle sleeps became state gates.** The reset is gated on the `[Anchor]` read failing on two polls in a row (`DpptStarterHuntSteps.cs:408-432`), and nothing is waited for after a launch (`:439`). `StarterOnFieldSettleMs` is deleted. `LaunchSettleMs` and `SoftResetSettleMs` were read by Ruby and Sapphire alone and are deleted there too: both steps now wait for the intro to take keys (#967). `SaveSettleMs` is gone from `DpStarterHunt.json` and `PtStarterHunt.json` (#784) and from `RsStarterHunt.json`, where the save file gate replaced it (#947).
9. **The new game's text and the walk's text are fixed swept macros**, with state read only for the gender, the names and their yes/no (`DpptNewGame.cs:64-69`, `NewGameWalk`).
10. **`NewGameQuestion` is a fifth intro macro**, run before each yes/no so that A is pressed only once the question has printed (`DpptNewGame.cs:151-156`).
11. **The bedroom TV is inside `NewGameRivalToBedroom`** (its header, on both flavors): the field reads free to move for 2 frames before the TV's four pages.
12. **Diamond and Pearl's keyboard drops a key for 16 frames after an A**, so the typing waits that long + 5 after an A, an A after an A included; Platinum's keyboard does not (`DpptNewGame.cs:88-90`, `:101`, `:166`; `DpptPointerService.NameScreenIgnoresAfterA`).
13. **Platinum's two yes/no in Rowan's scene on Route 201 are answered with A inside `NewGameWalk`**, where B would answer NO (`Macro/Configs/Pt/new_game_walk.yaml:104-105`).
14. **`NewGameTitle` is timed from power-on, with no gate before it**; the check after it is Rowan's intro on top (`DpptStarterHuntSteps.cs:108-110`, `:124-149`).
15. **Sweeps were 15/5/1 from T7b on** (research doc, "Method: 15/5/1").
16. **New-save times.** 3.9 to 4.2 minutes on Diamond and Pearl and 5.3 to 5.6 on Platinum, against NFR-2's 6 at the time; Platinum's margin was about 22 s with 7-letter names (research doc, "Making the save: title, fast text, walk, first save (T7c)", Acceptance).
17. **The party read keeps its retry budget.** FR-13's step 5 says "with no wait"; the read is the shared `ReadStarterAsync`, which retries for up to 20 s. It read the chosen species on the first try in every acceptance attempt (`StarterHuntEvent.cs:261-307`; research doc, "Gates in place of the settles (#807)", Acceptance).
18. **Fast text is confirmed differently per game.** Platinum leaves the options with B and answers YES at "Switch to the selected settings?"; Diamond and Pearl move up to CONFIRM and press A (`DpptStarterHuntSteps.cs:165-176`).
19. **FR-13 step 2's "with an empty party" is not checked on the way in.** The anchor wait passes on free to move on the anchor tile alone. The party count is read only when that wait runs out: an empty party (or the screen still transitioning) is a missed continue and resets, any Pokémon stops without a reset (`DpptStarterHuntSteps.cs:333-349`).
20. **Two QA rows ran as built (T11, #783).** `dp-starter-rename` does not start again on a copy the hunt just made. It stages a copy holding the spike's save `d-lakefront` (trainer Spike), marked made, and starts with the trainer name Renamed; the bot wipes that save and makes it again (`ShinyBotHunter.Qa/dashboard/dp-starter-rename.spec.ts`). In `pt-starter-shiny` and `dp-starter-shiny`, "Resume refused while the scene runs" is tested with Resume pressed at the battle menu. That is the same refusal (the snapshot not free to move, FR-18), then the battle and the scene are played and Resume saves (`ShinyBotHunter.Qa/dashboard/dppt-starter-shiny.spec.ts`).
21. **The Resume that saves the last parked shiny answers without the hunt's card** (#819). The hunt's teardown removes its entry only once it takes the gate the Resume request holds, so that answer was computed with the entry and could land after the teardown's push, leaving a card for a hunt that was gone. When the queue loop is over and nothing is parked (`MultiStarterHuntEvent.QueueFinished`, `MultiStarterHuntEvent.cs:63-66`), Resume drops the hunt's position from the state it pushes and answers (`BotService.cs:859-864`). A Resume that leaves shinies parked still answers Waiting. Left as a risk: a Resume pressed while the last wave is still closing its losing emulators still answers with the card.
22. **The milestone presets on Diamond, Pearl and Platinum** (#829). `GoalPresets.Entries` takes the three versions over the Gen 4 dex, and a Pokémon with a female form gets a male and a female row as on HeartGold and SoulSilver (`TwoLooks` is now "not Ruby or Sapphire"); the editor offers **Female forms** on DP and Pt. Platinum has no second version, so **Version exclusives** is not offered for it and `Entries` refuses it (400 at a place that is not static; a static place, which every Platinum place is today, seeds its one row at 0). Nothing else was needed: a DP or Pt encounter is parsed by `HgssPokemonParser`, whose form code from `PokemonMetadataService.GetFormCode` ends `;f` for a female of a two-look species with no game check, and the counts, the card and the sprites key on that code. Every DP and Pt place today is a static starter place, which seeds its one row whatever the preset, so the visible effect now is only the editor's preset list.
23. **A starter box's Starter list is the chosen game's three** (#831), not FR-21's list of the six names. The box's schema gives `ModeChoices` (`RS`: Treecko, Torchic, Mudkip; `DP` and `Pt`: Turtwig, Chimchar, Piplup; `EventRegistry.cs`), which the dashboard's `boxSchema` puts in place of the full list once a Game is picked; with no Game picked the list is the full six. A box left holding a starter its Game does not offer is not filled, so Start stays greyed (`TopLevelActionForm.tsx`, `boxFilled`). The action's Game, the Ruby / Sapphire Milestone and Emulators are drawn above the starter boxes.
24. **Discord at the park and at the not-female reset** (#834). Each parked shiny sends one shiny alert, titled `Shiny <starter> found on <copy>, waiting for its battle and Resume!`, from `MultiStarterHuntEvent`'s winner loop after the park and the wave's stop (`AlertParkedAsync`). A legal shiny reset past under RequireFemale sends the `!!!` line, without the `[StarterHunt] ` prefix, with the role mention (`StarterHuntEvent.ReportResetAsync`); an illegal shiny sends nothing. A failed send is logged with the exception and changes neither the park nor the reset. 2026-12-21: since #1299 the alert is titled `Shiny <starter> found on <copy>!` and the reset sends nothing to Discord, as the decision [One shiny alert title; nothing on Discord for a shiny reset past](../decisions/global.md#one-shiny-alert-title-nothing-on-discord-for-a-shiny-reset-past) says.

### QA on the feature tip (2026-12-09)

Each scenario of the QA table, run through the dashboard on the emulator. The run folders are under `ShinyBotHunter.Qa/dashboard/qa-runs/` on the owner's machine (not committed); each holds `steps.log`, `backend.log`, the screenshots and, where an emulator ran, one `combined.mp4` with the milestone card, the Admin window and the emulator.

| Scenario | Result | Run folder (`20261209-…`) |
|---|---|---|
| `dppt-starter-refusals` | Pass | `182746` |
| `dppt-starter-queue` | Pass | `182804` |
| `rs-starter` | Pass: a new save and three Mudkip, three PIDs | `164728` |
| `pt-starter-shiny` | Pass | `164303` |
| `dp-starter-shiny` | Pass | `163849` |
| `pt-starter-shiny-male` | Pass | `183529` |
| `dp-starter-newsave` | Pass: the bot's new save 260 s from the title | `142118` |
| `pt-starter-newsave` | Pass: 349 s | `142753` |
| `dp-starter-rename` | Pass | `143537` |
| `p-starter-cycle` (Pearl) | Pass: new save 260 s, two attempts per starter | `145106` |
| `pt-starter-cycle` | 30 of 30, 30 PIDs, no missed continue, the save unchanged, 30 rows. NFR-1: median 69.3 s (run against the first limit, 65) | `165518` |
| `dp-starter-cycle` | 30 of 30, 30 PIDs, no missed continue, the save unchanged, 30 rows. NFR-1: median 93.8 s (run against the first limit, 91) | `173144` |

The first six rows, and the two cycle rows, ran on the tip with #819's fix; the new-save, rename and Pearl rows ran on the tip before it (`196c8fe`), which differs only in that fix and in QA scenario code.

- **NFR-1 was missed at its first limits, 65 s and 91 s, and the owner accepted the built times (2026-12-09): "It not worth the tune. Unlikely to fix."** The limits are now 75 s and 100 s, which both runs meet. Both games missed the first limits on every attempt (Platinum 66 to 70 s, Diamond 91 to 96 s by the bot's own out times), in two runs each. The limits came from the spike's hand-driven cycles; the built cycle has the random wait before CONTINUE and the 5-frame margins, and the research doc's own normal-speed replay of the built macros took 69 to 71 s on Platinum. By the bot's own stage times about 1 s a reset is overhead a tune could likely recover (about 1 %); the rest is the swept macros, the random wait and the margins.
- **NFR-2 is read on the bot's own span**, the `new save made … s after the title` line, not on wall time with the emulator's launch. Platinum's 349 s was 11 s inside the 6 minutes that were the limit then.
- **What QA found in the bot:** the hunt's card stayed after the last Resume (#819, fixed, item 21). Found, filed and fixed before the merge: #815 (a refused Launch and a Cancel on a missing position answered 500; fixed, both now answer 400 with the reason) and #818 (a ROM of the wrong revision leaked its emulator position; fixed, the position is released on any failure before the hunt starts).
- **What QA found in the scenarios** (#821, #822): Bot Control reads the milestone list once; Platinum's first battle is the rival's and takes 100 s; the trace can miss free to move on the anchor tile; the battle writes its own copy of the party back, so a forced shiny is rewritten again before the save; the card's missed number counts earlier runs' shiny rows.

## Changelog

- 2026-12-07: first draft, from the spike.
- 2026-12-08: the owner's four answers: Platinum's pick by macro, a milestone per starter entry, six shipped milestones (FR-25), the trainer name required.
- 2026-12-08: macros wherever possible: the pick and the text to the battle are macros on every game, state only for the checks, the save's names and Resume's cursor. Open questions section removed; all four were answered.
- 2026-12-08: the rival name is required, no default. Ruby and Sapphire are left alone.
- 2026-12-08: approved by the owner.
- 2026-12-08: the owner's decision on Diamond and Pearl: a `SceneToStarterPick…` macro per gender joined in front of a `SelectStarter…` macro per starter, as one press list, the scene picked by the entry's gender (FR-4, FR-14, FR-20).
- 2026-12-08: #807: the reset is gated on the `[Anchor]` read (FR-13, FR-15); no settle after the reset, the launch or the battle menu.
- 2026-12-09: #784: built; status, the macro counts under "What is added", and the "As built" section with what the build decided.
- 2026-12-09: #784 review: As built items 19 (the empty party at the anchor) and 20 (the rename and shiny QA rows as run).
- 2026-12-09: #819: As built item 21 (no card after the last Resume).
- 2026-12-09: #783: the QA results on the feature tip; NFR-1 missed on both games, open for the owner.
- 2026-12-09: the owner accepted the built cycle times: NFR-1 is under 75 s on Platinum and under 100 s on Diamond.
- 2026-12-09: #815: the refused Launch and the Cancel on a missing position answer 400 with the reason.
- 2026-12-09: #818: the claimed position is released when a starter run fails before its hunt starts.
- 2026-12-09: #829: As built item 22 (the milestone presets, Female forms included, on Diamond, Pearl and Platinum; Version exclusives refused on Platinum).
- 2026-12-09: #831: As built item 23: FR-21's Starter list of the six names is now the chosen game's three, and the action's Game, Milestone and Emulators sit above the starter boxes.
- 2026-12-09: #834: As built item 24 (the Discord alert at the park and the not-female message).
- 2026-12-21: #1299: As built item 24 points at the new title and the RequireFemale reset's silence on Discord.
- 2026-12-21: #1305: NFR-2 goes from 6 to 6.5 minutes. Platinum took 360.8 to 381.9 s with the emulator at about 85 to 92 % of full speed while recorded (owner: "I think raising to 6.5 minutes is fine").
- 2026-12-25: #1368: both profiles also declare `CanReadBoxes`, for Resync; no hunt uses it (scope, FR-3).
