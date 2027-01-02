# Spec: Bug-Catching Contest hunt (HGSS)

Status: Approved by the owner on 2027-01-02 ("This is my go-ahead to implement it"); being built on branch `feature/bug-contest`. Written from his decisions of 2026-12-31 and 2027-01-01. Built after [auto-catch](auto-catch.md), which it uses and which is in `main`.
Owner: Phil
Related: [research: the spike](../research/bug-contest.md) (the source for every address, press, timing and rate here), [auto-catch spec](auto-catch.md), [hunt plans](hunt-plans-and-milestone-builder.md) (the plan this is a step of), [HGSS state reader](hgss-state-reader.md), [feature workflow](feature-workflow.md).

## Summary

A new HGSS action, **Bug-Catching Contest**, that can be a step of a hunt plan. The contest runs on Tuesday, Thursday and Saturday of the game's clock, so a plan rule for those weekdays is how it is meant to be used.

The bot stands in the Route 35 gatehouse, makes sure the lead is healed, saves, enters the contest with the guard, walks into the grass and flees every encounter as a wild hunt does. A contest lasts 20 minutes of the game's clock and the game allows one a day, so when the time is up the bot soft resets to its gatehouse save, which gives the day back, and enters again: about 56 encounters in every 21 minutes, 160 an hour (seen, calculated from 12 timed cycles).

On a shiny the bot catches it by itself with the 20 Sport Balls (auto-catch, the contest throw), then stops on the field and tells the owner. He retires, sits through judging and saves in the gatehouse by hand. For the rest of that day the plan goes back to its base rule.

## Goals

- G1: a contest day is hunted for as long as the day lasts, not for one contest.
- G2: a shiny is caught by the bot, because the Sport Balls are all there is and nothing can be saved inside a contest.
- G3: the caught shiny is never put at risk by the bot: after the catch it presses nothing on the field.
- G4: every press is confirmed by the value it changes (the research doc's tables); nothing is timed.
- G5: it works as a plan step, and the plan never has to know what goes on inside a contest.

## Non-goals

- The Route 36 gatehouse. The hunt uses Route 35's (decision 14); the other has the same script and was not run.
- Retire, judging, the prize and the save after a catch. The owner does them (decision 5).
- A second catch in one contest and its choice of which to keep (decision 3).
- Winning the contest.
- Getting to Goldenrod from elsewhere in the story. From the owner's current save the park is behind Ilex Forest's Cut tree.
- The National Dex tables, for now (owner, 2027-01-01). Neither of the owner's saves has the National Dex; only the table without it was seen. On a save with the National Dex the Start is refused.

## Requirements

| ID | Requirement | Acceptance |
|---|---|---|
| FR-1 | `EventRegistry` gains **Bug-Catching Contest**, HGSS only, behind a new capability `HasBugContest`. It is added to the plan's step actions. Its start method lives in `Games/Hgss/` | `EventRegistryTests`: an idle HGSS bot lists it, another flavor does not; a plan accepts it as a step |
| FR-2 | A save with the National Dex is refused at Start with one sentence (its tables are not built). A plan rule for it must name weekdays, and only Tuesday, Thursday or Saturday. Started on its own on another day of the game's clock it is refused with one sentence naming the three days | Unit tests on both refusals |
| FR-3 | Start also refuses a party of six with the PC full (the guard refuses; the game's code, not run) and a contest that is already running. The read of the day is the game's clock, as the bot reads it | Unit tests over `FakeMemoryClient` |
| FR-4 | **The milestones** come from the game's data, never made by hand (owner, 2027-01-01): the generator writes one for each contest day, "National Park - Bug-Catching Contest (Tuesday)", "(Thursday)" and "(Saturday)", from the game's contest table (`files/data/mushi/mushi_encount.csv`): the ten species with their shares 20, 20, 10, 10, 10, 10, 5, 5, 5, 5. Without the National Dex the three hold the same table. The generator stops dropping map 487 for them. The hunt counts its encounters against the milestone of the weekday the contest was entered on, read from the contest itself | The generator's summary names the three; each holds ten rows that add to 100; a contest entered on Tuesday and ended on Wednesday counts on Tuesday's |
| FR-5 | **Getting there** (owner, 2027-01-01): the hunt walks with the navigator to the guard's tile, (25, 3) of the Route 35 gatehouse facing Left, from any map it can path from. No path is a refusal at Start, as for other wild hunts | QA: a Start in Goldenrod ends at the guard |
| FR-6 | **The heal check**, before the save and so before every entry of the day (decisions 7 and 15): the lead's HP and the PP of its moves are read from the party. Each has a threshold, higher than training's (owner, 2027-01-01); training heals at a quarter of the HP and when no damaging PP is left. The numbers are his: heal when the lead is below half its HP, or when False Swipe or its status move (sleep or paralysis) is below half its PP. A move the lead does not know is not checked. Below a threshold the hunt goes to the Goldenrod Pokémon Center with the bot's existing heal and back to the guard's tile. The walk to the Center and back was not run by the spike | Unit tests on both thresholds; QA: a lead at low PP is healed before the first entry |
| FR-7 | **The save** is the bot's (owner, 2027-01-01). Standing at the guard, healed, before the first entry, the bot saves with `HgssStaticStart.SaveAsync`. This is the save every soft reset returns to. A save that stops parks the hunt | QA: the save counter is one higher before the first entry |
| FR-8 | **Entering.** A at the guard (gate: the script task), then the script press loop to the end of the script: A at each message, Yes at the entry question, and Yes at "go with the lead alone", which comes only with more than one Pokémon in the party. Entry is confirmed by the contest existing (`[FS + 0x118]` not 0) and the contest-running flag (`0x996`). Seen three times: 17 or 18 presses, 29 to 30 s, none dropped | QA: `hgss-bug-contest-enter` |
| FR-9 | **The script reader reads the running context.** The guard's script calls the contest's with `CallStd`: the count of contexts reads 2, context 0 waits and the natives to press at are in the last context (research doc). `HgssFieldScript.PressThroughScriptAsync` reads context 0 today and would stand at the first message. It is changed to read context `count - 1`; with one context that is the read it makes today | Unit tests with one and two contexts; the script hunts that use the loop are in the regression QA |
| FR-10 | **The hunt inside** is the existing wild hunt: the walk from the entrance (40, 86) to the grass at (50, 61) on the park map, then the Run seek pacing (50, 58) to (50, 60), each battle handed to the HGSS battle event in flee mode with the contest milestone's target. A contest battle reads as an ordinary wild battle on every value the bot uses (seen, 57 battles). The dropped RUN touch is the existing "Run repeats" site, not a new one | QA: encounters logged at about 21 to 22 s each |
| FR-11 | **Time up.** The contest ends on the first field frame after 20 minutes: script 10400 starts by itself. The bot presses nothing at it. On that script, or on the contest gone, it soft resets (FR-13). It does not wait for the minute: it hunts until the game ends the contest | Unit test: the time-up script leads to a reset and no press |
| FR-12 | **A shiny** is handed to auto-catch with the contest throw: the lead alone, no switching, the BALL button, the bot's own count of the 20 balls. Caught: A at the Pokédex page when it shows, A at the "Caught!" screen (gate: the screen's work value 2 and no printer left), then the field. There the hunt parks in Waiting and sends nothing more, with one Discord message: the species, that it is caught but not saved, and what to do by hand (Retire, judging, save in the gatehouse, then Resume) | QA: a forced shiny caught in the contest, the hunt waiting on the field |
| FR-13 | **The soft reset**, the bot's existing held reset and its wait for the field, used by the static hunts: back at the guard's tile with the day's contest flag (`0xAA7`) clear (seen: 17.6 s to the field, 49.7 s to standing in a new contest). Before entering again the bot reads the game's clock: still a contest day, enter (FR-8); otherwise the step is over (FR-15) | Unit test on both branches; QA: two contests in a row |
| FR-14 | **A shiny not caught** (the last ball failed, the lead fainted, the wild Pokémon fainted): auto-catch records it and sends its message (auto-catch FR-14). In the first two cases the game has already ended the contest with no menu (seen). The hunt soft resets and the contest day goes on (decision 13) | Unit test: a reset follows and the hunt continues |
| FR-15 | **The plan.** The plan is asked only between contests, standing in the gatehouse after a soft reset or at the start of the step, never inside one. A contest entered before midnight runs its 20 minutes into the next day (seen) and is hunted to its end. After a catch the contest step counts as done for the rest of that game day and the plan picks its base rule (decision 2); on the next contest day the step is open again | Unit tests: the plan is not asked inside a contest; after a catch the base rule is picked the same day and the contest the next Tuesday |
| FR-16 | **Resume** after the catch's park does what Resume does today after a catch by hand: the catch check and the save, then the plan goes on (FR-15). The owner has retired, sat through judging and is back on the field by then; Resume pressed earlier waits or parks again, as today | QA: after the owner's judging, Resume records the catch |
| FR-17 | **Stops.** Every other stop parks in Waiting with one Discord message naming the step and what was seen: a stale press or wait, a contest that did not start, a walk that ended elsewhere, a save that stopped. Elm's phone call is not an obstacle and nothing dismisses it | Unit tests: one message per stop |
| FR-18 | New reads go on `HgssPointerService` in its address-table format, from the research doc: the contest (`[FS + 0x118]`: weekday, caught, Sport Balls, minutes, table), the flags `0x996` and `0xAA7`, the count of script contexts (environment `+0x09`), the "Caught!" screen's work value | Reviewer check against the research doc |
| FR-19 | Every wait goes through `GameStateWait` and ends in its state, cancellation or a stale-timeout naming what it saw | `ci-local` passes with no new banned-symbol count |
| FR-20 | Logging: one `[BugContest]` line per entry (presses, seconds), per contest ended (encounters, minutes, how it ended), per reset and per stop. A guide page `docs/guide/04-hunts/12-bug-contest.md` with its line in `guide/README.md`: what the save and the party need, the plan rule, what happens on a shiny and what the owner does by hand, the stops | QA logs; reviewer check |

## What the game decides

All seen on the game unless marked; the research doc has the readings.

- **One contest a day.** Judging sets a daily flag and the guard then refuses. The soft reset clears it because the flag is on the save and the save was made before entering.
- **Nothing is saved inside.** The contest's start menu has no Save and no Bag. A caught Pokémon is in memory only until judging has run and the game is saved outside.
- **A battle is never cut short.** One held for 22 minutes kept its catch; the contest ended on the first field frame after it. So auto-catch may take as many turns as it needs.
- **The last ball failing ends the battle at once**, with no menu, and judging begins.
- **The lead fainting ends the contest**, with no question and no blackout, and judging begins. The other Pokémon are held by the guard, so there is nothing to switch to.
- **The field is not safe after a catch.** Once the 20 minutes are up the time-up script starts by itself. It only shows its message until A is pressed, and the bot presses nothing (G3).

## Depends on

- [Auto-catch](auto-catch.md), built first.
- The navigator's walk between Goldenrod, its Pokémon Center and the Route 35 gatehouse. The spike walked Goldenrod to the gatehouse with its own walker; gaps in the bot's pathfinding go on #28 and are not part of this feature.
- A "done for today" notion in the plan (FR-15). `Plan.Pick` takes a set of done steps today; how a step is done for one game day only is the planner's to design, smallest change first.

## Code

| Where | What |
|---|---|
| `Games/Hgss/HgssBugContestEvent.cs` | new: heal check, save, enter, the hunt inside, time up, reset, the stop after a catch |
| `Games/Hgss/HgssFieldScript.cs` | the running script context (FR-9) |
| `Games/Hgss/HgssPointerService.cs` | the contest reads |
| `Games/GameCapabilities.cs`, `HgssProfile.cs` | the capability |
| `BotControl/EventRegistry.cs`, `BotEvents/Plans/HuntPlan.cs`, `Games/Hgss/HgssPlanEvent.cs` | the action, the plan step, done for the day |
| `Generators/Milestones/HgssMilestoneProcessor.cs`, `Data/HGSS/milestones.json.gz` | the contest milestone |
| the dashboard's action form and plan editor, `types/api.ts` | the new action as a start and as a step |
| `docs/guide/04-hunts/12-bug-contest.md`, `docs/guide/README.md` | the guide page |
| `docs/decisions/hunt-plans-and-milestones.md` | a new section: the contest has a milestone and is a plan step, which changes the non-goal of 2026-11 |

New names to list in the PR: the action, the capability, the event class, the milestone. No new package or config key.

## Tasks

| Task | What | Files, in short | Depends on |
|---|---|---|---|
| A | The contest reads (FR-18) | `HgssPointerService`, `HgssSession` and their tests | |
| B | The press loop says Yes at each menu of the guard's script (FR-8, FR-9) | `HgssFieldScript` and its tests | |
| C | The three milestones from the game's data (FR-4) | the generator, `Milestones/`, `Data/HGSS/milestones.json.gz`, the dashboard's modality type | |
| D | The hunt, part 1: refusals, walk, heal check, save, enter, reset (FR-2, 3, 5 to 8, 13, 17, 20) | `HgssBugContestEvent` (new) and its tests | A, B, C |
| E | The hunt, part 2: the hunt inside, time up, the shiny, Resume (FR-10 to 12, 14, 16) | `HgssBugContestEvent`, `HgssBattleOrchestratorEvent` and tests | D |
| F | The action, the capability, the plan step, done for the day (FR-1, 2, 15) | `EventRegistry`, `GameCapabilities`, `HgssProfile`, `HuntPlan`, `HgssPlanEvent` and tests | E |
| G | The dashboard's form and Plan Editor, and the guide page (FR-1, FR-20) | `components/admin/`, `docs/guide/` | F |
| H | The QA scenarios and saves | `ShinyBotHunter.Qa/`, `Scripts/qa.ps1`, `docs/specs/qa-automation.md` | F, G |

## Rulings during the build

Made by the orchestrator where the requirements did not say, 2027-01-02.

- **The script context (FR-9) is already read.** `HgssFieldSystemStateReader.FieldScript` has taken the native from the innermost live context since October 2026 (#153, for the nurse); the spike read `HgssFieldScript` only. What does stop the loop at the guard is its rule of one Yes: after the first it answers every later menu with B, which is No to "go with the lead alone". The loop gains a way to answer Yes at each menu, used by this hunt alone; the other script hunts keep their behaviour and stay in the regression QA, as the owner asked.
- **The action has no field to fill in.** The milestone follows from the weekday: the saved milestone made from that contest day's location. When it has not been made yet, Start is refused with one sentence naming it and where to make it (Milestone Editor, New from game data). Started on its own only today's is needed; as a plan step, each of the rule's weekdays.
- **Any shiny is caught**, wanted by the milestone or not, since nothing can be kept for later inside a contest (G2). A milestone that is complete ends the hunt, or the step, as for other hunts, and that is looked at only between contests (FR-15).
- **Two saved milestones at one contest day's location** refuse Start with one sentence naming both: the hunt does not choose between them.
- **The generator keeps dropping map 487's own table.** Its ordinary land table is not the contest; the three contest milestones are added beside it (FR-4's "stops dropping").
- **The version-exclusives preset leaves the contest out**, so no other milestone's seeded amount changes. The contest holds the Caterpie and Weedle lines in both versions; counting it would take them out of that preset. For the owner to correct.
- **Half the PP (FR-6) is half the move's maximum**, PP Ups included, as the summary screen shows it.
- **The contest's table in RAM is not read.** The milestone rows come from the game's file, and a save with the National Dex is refused, so it always holds the one table.
- **A reset is never sent over a shiny that is not saved.** While the hunt holds a target, or stopped in a battle, a script or any screen but the free field of the park, neither the hunt nor Resume resets. The contest's own caught bit is no protection: it turns 1 only after the "Caught!" screen is left.
- **The one reset sent at a script** is at the contest's own ends: scripts 10400 (time up), 10401 (out of balls) and 10407 (judging), with no target held and the contest read with its caught bit clear.
- **The hunt does not count the Sport Balls** (FR-12): the game ends the battle itself when the last one fails, and that is what the hunt reads.
- **A lost shiny is proven before the reset** (FR-14): the field or one of those scripts first, then the contest's caught bit clear. Where it cannot be proven, such as a battle still waiting at a level-up box, the hunt parks with its one message.
- **In a plan, "done for the day" is the game's own flag** (`0xAA7`), set by judging. Without a catch the hunt always resets and never relies on the game clearing it; after a catch the next contest day does (this replaces that line under "Out of scope" for the plan).
- **A rule with several contest days counts as one milestone for each of them** when a plan is set to end once every shiny step is complete.
- **Time up is noticed 10 to 15 s late**, when the seek gives up finding a battle. Seeing it at once would change the seek every wild hunt uses.
- **The heal trip goes to Goldenrod by a path the hunt gives.** Left to itself the navigator takes Ecruteak's Pokémon Center when the party can use Cut.
- **A contest already done today** (flag `0xAA7` set on the save) refuses a Start on its own with one sentence, since a reset would not give the day back; in a plan the step counts as done for that day.
- **A contest day that ends** after a reset completes the hunt with a log line and no Discord message.
- **The entry's log line gives the seconds, not the presses** (FR-20): each press already has its own line.
- **After a catch the owner saves in the gatehouse** (owner, 2027-01-02). Asked whether to save where judging ends instead, which the game allows too (research, launch 16), he chose the gatehouse, as in decision 5.
- **No path to the guard** refuses a Start on its own only (FR-5). As a plan step it parks at the walk, as every plan step does by the decision record.
- **Inside means the free field on map 487** with the contest and its flag set: the map id and the contest both read true about 3 s before the warp ends (research, 2027-01-02).
- **A plan's default cannot be the contest**, since a default names no weekday (FR-2).

## Out of scope

SoulSilver differences: none were found. SoulSilver, a Saturday and the daily flag clearing by itself at a day change were seen on 2027-01-02, before the build (research doc, "Checks before the contest build"). A save with the National Dex was not seen in the game.

## QA

Once, on the feature tip, on a save standing in Goldenrod with the lead knowing a catching move (the spike's `hg-bug-gate35-fs.SaveRAM` is the model; its moves were written in):

- Walk, heal check, save, enter, ten encounters fled, on HeartGold and SoulSilver.
- Two contests in a row: time up, the soft reset, a second entry. The emulator clock is set near the end of a contest for it.
- A forced shiny: caught with Sport Balls, the hunt waiting on the field, the Discord message; then judging by hand and Resume recording the catch.
- The last ball failing on a shiny (the count written to 1): the message, the reset, the hunt going on.
- As a plan step: a Tuesday rule with a base rule; the contest on Tuesday, the base rule on Wednesday, and the base rule on Tuesday after a catch.
- A contest entered before midnight hunted to its end.
- Each refusal.
- Regression, held to what can regress: the hunts that press through a script with the changed loop (FR-9), and a plan with its existing steps.

## Open questions

None.

## Answered by the owner, 2027-01-01

- The National Dex tables: not for now.
- The hunt walks to the gatehouse.
- The milestones come from the game's data, one for each contest day.
- The heal check has a threshold for HP and one for PP, both higher than training's: half the HP, and half the PP of False Swipe or the status move.
- The bot makes the gatehouse save itself.

## Decided by the owner

Listed in the [research doc](../research/bug-contest.md#decisions): decisions 1, 2, 3, 4, 5, 7, 11, 13, 14, 15, 25 to 29 and 31.
