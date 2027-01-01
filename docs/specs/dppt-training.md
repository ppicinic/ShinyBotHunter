# Spec: training in Diamond, Pearl and Platinum

Status: Approved by the owner on 2026-12-30 ("Build training for Diamond, Pearl and Platinum ... this message is my go-ahead to build it"). Implemented; the end QA passed on 2027-01-01 (End QA, below). Written from the spike of 2026-12-30; the owner answered its questions the same day (below).
Last updated: 2027-01-01
Owner: Phil
Related: [research: the training spike](../research/dppt-training.md) (the source for every value here), the [Diamond and Pearl wild hunt](dp-wild-hunt.md) and [Platinum wild hunt](pt-wild-hunt.md) specs, the HGSS training this copies ([state reader](hgss-state-reader.md), the [Wild Encounter guide page](../guide/04-hunts/01-wild-encounter.md)), [game session](game-session.md) for the press rules.

## Summary

The owner asked (2026-12-30): "i want to add training for DPPt. all 3 games. switch and standard. probably should add support for poison and caves as well."

Diamond, Pearl and Platinum bots get the Train Type choices of the Wild Encounter action that HeartGold and SoulSilver have: **Standard** (the first party slot fights every battle) and **Switch** (the first slot is sent out, the Battler is switched in and fights), with Target Level, the level-up and move-learning flow, evolution, and the heal trip to a Pokémon Center. Poison stops neither the walk nor the hunt. Training works on cave floor as on grass.

The spike found the three games' battles to be HGSS's battle with other numbers: the same menu byte, command, experience task and evolution scene, at offsets that are the same on all three games but for six values (and the battle's end commands and the trainer's script id, found while building). So this spec is "what HGSS training does, on `GameFlavor.DP` and `GameFlavor.Pt`", and the differences below.

## Requirements

| # | Requirement | How it is checked |
|---|---|---|
| FR-1 | `HasTraining` is true on DP and Pt. The Train Type, Target Level and Battler fields are no longer greyed out, and `trainingRefusal` no longer refuses them. No Target becomes selectable with a train mode. | Profile tests; the dashboard form on a DP and a Pt emulator entry. |
| FR-2 | The state reader tells the battle's screens apart as HGSS's does: the menu, the move list, a script running (with its file), the experience task's prompt states 11, 13, 21, 23 and 34, the battle over, the evolution with its state, its printer and the summary's state and cursor. The numbers that differ by game come from `DpptPointerService` (research, "Diamond and Pearl"). | Reader tests over recorded blocks for each screen, on both tables. |
| FR-3 | The battle state (the active Pokémon's HP, moves and PP, the wild Pokémon's HP, the party) is read from the battle context's battlers at `ctx + 0x2D40` and from the party, through the pointer chain from the field system. No offset from a heap base. | Parser test over the dumps in the run folder; a QA battle. |
| FR-4 | **Standard.** At the menu: FIGHT, checked by the menu byte leaving 1; the move the damage calculator picks, checked by the menu byte leaving the move list's value; then the wait for the turn's end. The first touch of a battle is sent 25 frames after the menu first reads, a later turn's 12 frames after. | QA: a battle fought to the faint on each game. |
| FR-5 | **Switch**, as on HGSS: one macro for the Battler's slot (POKéMON, 80 frames, the Battler's cell, 20 frames, SHIFT; the first wait grows with the party and 80 covers six: research, "Round 2"), sent once at the menu and checked by battler 0's personality value being the Battler's. When the menu comes back without the switch, the macro is sent again, three times at most, then the bot flees, as HGSS does. | QA: a switch on each game, with the Battler in slot 2 and in another slot. |
| FR-6 | **Level-up.** A at state 11 and at 13, each checked by the state leaving it. A move into an open slot needs no press. With four moves the Discord question is asked at state 21, as on HGSS; Keep is the bottom button then the top button at state 34; Forget is the top button, then the move's cell and (32, 172) at state 23. The buttons at 21 and 34 are touched once the bottom screen's menu number reads 14 or 15, and 5 frames on (corrected 2026-12-30: the measured 35 and 62 frames hold on text speed FAST only; research, "Round 2"); a touch is sent again only while the state still reads 21 or 34. | QA: a level-up, a learn into an open slot, a declined move and a replaced move. |
| FR-7 | **Evolution.** A at each waiting state of the scene (3, 12, 15, 17, 26, 28, 30, 37, 36), sent once the scene's printer reads its arrow state, and checked by the state leaving. At 21 A accepts and B declines; at 35 A. In the list (state 23, summary state 9) Down is pressed until the cursor byte reads the slot, each press checked on the cursor, then A. | QA: an evolution with a declined and with a replaced move, on Diamond and on Platinum. |
| FR-8 | **The heal trip**, as on HGSS: before an encounter, when the fighter is at a quarter of its HP or less, or has fewer than 3 PP on damaging moves, the bot walks to the nearest Pokémon Center, heals and walks back. At the nurse: A from the free field, A at each arrow (printer state 2), A at the Yes/No wait function, A at the last wait, each checked by the state it leaves. The 17 standard centers share the tile (8, 6) below the nurse. | QA: a heal trip from grass and one from a cave; `dp-train-nurse` for the nurse's other conversations (morning, Pokérus, a gold Trainer Card new and seen). |
| FR-9 | **A battle met on a walk** (the heal trip or the walk home) is fled, as on HGSS. | QA: the cave heal trip. |
| FR-10 | **Poison.** On a walk and in every Spin and Run hunt, with training or without, the field script 2003 ("survived the poisoning") is recognised by its script id and passed with one A at its arrow, checked by the field being free; the walk or the hunt then goes on. A poisoned fighter fights as any other; its HP counts for the heal trip. | QA: a walk, a Run hunt and a hunt without training with a poisoned lead at 3 HP (set by the scenario's cheat). |
| FR-11 | **The stops**, each parked with one Discord message and waiting for Resume, as the wild hunt's stops are: our Pokémon fainted and the one Flee did not end the battle, or a second faint came on the walk to heal (FR-14); a trainer's challenge, on a walk too (the field script is a trainer's, or the battle's setup flags are not 0); a blackout; no route to a Pokémon Center. | QA: the trainer in Oreburgh Gate; a faint. |
| FR-12 | **Caves.** Training hunts on cave floor with Spin or Run as on grass. Nothing in the battle differs. | QA: training in Oreburgh Gate 1F. |
| FR-14 | **Our Pokémon faints.** At "Use next Pokémon?" the bot touches Flee once, checked by the battle ending. When the battle has ended it walks to the Pokémon Center, heals and goes on. When the Flee fails, or a Pokémon faints again on that walk, the hunt parks with one Discord message and waits for Resume. | QA: a faint fled and healed; a faint with the Flee failing. |
| FR-13 | The guide's DP and Pt wild encounter page gets the training fields, the heal trip, poison and the new stops; "Caves ... have not been tried" goes. | The reviewer reads the page against the code. |

## What differs from HGSS

- **The evolution's forget list** is the summary screen on the top screen, moved with Down and taken with A, with a readable cursor. HGSS's is a touch list with a confirm page. The DPPt flow has no confirm page.
- **The numbers**: the command for a running script is 21, not 22; the menu byte's values for the move list, the party screen and a made choice differ between Diamond and Pearl (3, 9, 13) and Platinum (4, 10, 14).
- **The battle state** comes from the battle context, not from offsets off the heap's base.
- **The evolution's presses wait on the printer's arrow**, which HGSS's flow reaches by trying again for 9 seconds.

## What is added

New `DpptPointerService` members (the battlers, the experience task, the evolution scene, the summary cursor, the printer table and its state offset, the script wait functions, the script id's offset); `GameScreen` values are HGSS's, none new; macros under `Macro/Configs/DP/` and `Macro/Configs/Pt/` for the party slots; a DPPt battle event that fights, and the heal walk, the nurse and the poison script in `DpptNavigatorEvent`; QA scenarios with their cheats (experience, moves, HP and status set in memory, as the spike did). The level-up and evolution flow is written beside HGSS's `LevelUpFlow`, not shared (see "Build plan", 1).

## Build plan

Added 2026-12-30, with the go-ahead, from a read of the code on `main` at `3ac98899`.

### What the code showed

1. **The bot has no level-up or evolution data for these games.** `PokemonMetadata.LevelUpMoves` and `EvolutionDetails` hold HeartGold and SoulSilver only (`PokeApiParser`), and HGSS's `LevelUpFlow` is built on them. So the flow here follows the game's own states and reads the offered move and the learner from memory, as Ruby and Sapphire's does (`RsBattleEvent.AskMoveAsync`): the experience task's move and party slot in battle, the evolution scene's move in the scene. `LevelUpFlow` is not shared and not changed, and no data is generated.
2. **Pickup has to be greyed by itself.** Today it is greyed because the game has no training. With training on, it stays greyed on these games with its own reason, `Diamond and Pearl have no Pickup yet.` or `Platinum has no Pickup yet.`, and Run refuses it.
3. **Spin takes no step,** and poison ticks on steps, so FR-10's message can come in a Run hunt and on every walk. A Spin hunt needs nothing added.
4. **No B after Run in a hunt with training.** The owner's words are B until the menu and nowhere after. The wild hunt's B after a taken Run stays where it was ruled, in a hunt without training. Without it the field is free 316 frames after the touch and nothing waits for a press, and a faint stops at "Use next Pokémon?" where the bot can see it.
5. **An escape that fails at the battle menu** parks the hunt at the first failure, as the wild hunt does today. Trying again is #1514, which this feature does not start.
6. **The warning on the Run form** (question 7): with Train Type on Standard or Switch, one amber line under it when the hunting spot has no way to a Pokémon Center and back: `No way on foot to a Pokémon Center and back from <place>. When a heal is due, the hunt stops and waits for you.` The spot is the milestone's anchor, or the tile the player stands on when it has none. It warns and does not refuse. HeartGold, SoulSilver, Ruby and Sapphire show nothing new.
7. **The places on the way.** The walk already runs from one warp to the next on the generated graph; the heal trip is the walk to the nearest center's entrance and one more leg to (8, 6), then the walk home that exists.

### What a check on the emulator settles before a plan rests on it

One research round before the battle, level-up and nurse plans are approved, with the results in the [research doc](../research/dppt-training.md): who learns (`GET + 0x48` is where the game's search for the learner starts, not the learner: seen in round 2) and the scene's offered move (`EVO + 0x6C`, from the source); the evolution's printer gate on Diamond and Pearl; the Flee at "Use next Pokémon?" on Diamond and Pearl, its earliest frame, and what a failed one leaves on screen; the nurse's wait functions on Pearl; the prompts on text speed SLOW.

### Tasks

Epic #1548. In this order, one build at a time.

| Task | What | Satisfies | Main files | Depends on |
|---|---|---|---|---|
| T1 (#1549) | The state reader tells the battle's screens, the evolution scene, the field script (its id, both contexts) and the printer apart | FR-2 | `DpptPointerService.cs`, `DpptStateReader.cs` | none |
| T2 (#1550) | The battle state from the battlers and the party, the learner and the offered move | FR-3 | `DpptBattleReader.cs` (new), `DpptPointerService.cs` | T1 |
| T3 (#1551) | Level-up, move learning and evolution | FR-6, FR-7 | `DpptLevelUp.cs` (new) | T2 |
| T4 (#1552) | The fight: Standard, Switch, the faint, the stops in a battle | FR-4, FR-5, FR-11, FR-14 | `DpptBattleEvent.cs`, the switch macros in `Macro/Configs/DP` and `Pt` | T3 |
| T5 (#1553) | The heal trip, the nurse, poison and a trainer on a walk, no route | FR-8, FR-9, FR-10, FR-11 | `DpptNavigatorEvent.cs`, `DpptFieldScript.cs` (new) | T1 |
| T6 (#1554) | Poison and a trainer in the Spin and Run hunts | FR-10, FR-11 | `RunEncounterEvent.cs`, `GameProfile.cs`, `DpptProfile.cs` | T5 |
| T7 (#1555) | Training switched on, Pickup's own reason, the warning on the Run form | FR-1 | `DpptProfile.cs`, `WildStart.cs`, `BotService.cs`, `BotController.cs`, the dashboard's Run form | T4, T6 |
| T8 (#1556) | The QA scenarios, their cheats and saves | the QA column | `ShinyBotHunter.Qa/`, `Scripts/qa.ps1`, `docs/specs/qa-automation.md` | T7 |
| T9 (#1557) | The guide, the architecture doc, the game session spec, the wild hunt specs' stop on poison | FR-13 | `docs/` | T7 |

Emulator QA runs once, on the feature branch tip, through the Emulator gate.

## Questions for the owner, all answered

1. **The party screen's two touches.** Answered 2026-12-30: "same as HGSS for both." One macro, checked on the active personality value (FR-5). No exception is needed.
2. **The forget list in battle.** Answered 2026-12-30, the same words: the move's cell and (32, 172) are sent as one pair, as HGSS sends them, with 20 frames between (15 is the least that worked), and checked by the experience task's state leaving 23 (FR-6).
3. **B during a fight.** Answered 2026-12-30: "yes until the menu is detected. same as HGSS/ wild encounters." B is pressed through the opening until the battle menu reads, at the wild hunt's declared site, and nowhere after it.
4. **Our Pokémon faints.** Answered 2026-12-30: "one attempt at flee; if fail or another faint on navigating after park with resume." It is FR-14.
5. **Poison in the Spin and Run hunts without training.** Answered 2026-12-30: "yes do it in this feature." It is in FR-10; the wild-hunt spec's stop on poison goes with it.
6. **Pickup.** Answered 2026-12-30: "pickup wll be a followup." Out of this feature.
7. **No way to a Pokémon Center.** Answered 2026-12-30: "yes thats good. as long as resume button exists." When a heal is due and no route exists, the hunt parks with a message naming the place and waits for Resume; the Run form warns before the start when the hunting spot has no route to a center. Places without a walk stay with #28.
8. **A trainer on the heal walk.** Answered 2026-12-30: "yes park." Routing around sight lines stays with #28.

## Accepted limits

- Text speeds FAST and SLOW were run (round 2); NORMAL was not. Only FAST is supported and covered by QA (owner, 2027-01-01: "i only care about fast text speed").
- Battle Style is always SHIFT (owner, 2026-12-30: "no. battle style is always shift."). Nothing is built or tested for SET.
- Once the Target Level is reached and the hunt goes on for its milestone, it only runs from battles: a faint there is fled, and no heal trip follows, as on HeartGold and SoulSilver (told to the owner on 2026-12-30).
- A save that has not met Oreburgh City's guide is walked to the gym by him once; a heal trip he interrupts parks.
- Until the story hides him in Oreburgh Mine, the rival stands on Oreburgh City (282, 757), in front of the Gym and on the way from Oreburgh Gate to the Pokémon Center. The maps leave out a person with a hide flag, so a heal trip from the Gate parks there with the stuck message (seen on Platinum, 2026-12-31; Diamond's data has him on the same tile). Routes by story flag are epic #28.
- No double battles, no Safari, no fishing or surfing training.
- A shiny met while training is treated as the wild hunt treats it: a target parks the hunt at the menu, any other is fought.
- Struggle (no PP) is not handled: the heal trip leaves at fewer than 3 PP, before it can happen.

## Not verified by the spike

Round 2 of the research (2026-12-30) has since seen the nurse on Pearl, the evolution's printer gate on Diamond, the Flee at "Use next Pokémon?" on all three games and text speed SLOW. Still open after it: the gate on Pearl, "Use next Pokémon" answered with the top button, B at the animation, a held item, the Bicycle, and the last two lines below.


- The nurse's wait functions on Pearl. Its printer and printing function read at Diamond's addresses.
- The evolution's printer gate on Diamond and Pearl (swept on Platinum; Diamond's timed waits match Platinum's to a few frames).
- "Use next Pokémon", B at the evolution's animation, a held item, the Bicycle.
- A heal trip planned by the bot's pathfinder, and a cave with more than one floor between the hunting spot and the center.

## End QA, 2027-01-01

Run through `Scripts\qa.ps1` on `feature/dppt-training`, one emulator at a time. The training scenarios up to `dp-train-form` ran on `23cf9798` (two of them with the scenario corrections that merged as `268eee7d`, which changed no bot code); the rest ran on `268eee7d`. The run folders are under `ShinyBotHunter.Qa/dashboard/qa-runs/` in the feature worktree, named in `qa.log`; none is committed.

Passed, 19 training runs:

- `dp-train`, `:p`, `:pt`: Standard to the Target Level from Oreburgh Gate 1F, with the heal trip by the bot's own pathfinder to Oreburgh City's nurse and back (Pearl's nurse included).
- `dp-train-switch`, `:p`, `:pt`: Switch with the Battler in slots 2, 3, 5 and 6.
- `dp-train-poison`, `:pt`: the poison message passed with training and without, and the heal trip from Route 201's grass.
- `dp-train-faint`, `:pt`, `:lost`: the Flee at "Use next Pokémon?" on Diamond and Platinum, the failed Flee parking with one Discord message, Resume, and a lost battle.
- `dp-train-trainer`, `:pt`: the park at a trainer, in a Run hunt on Diamond and on the heal walk on Platinum.
- `dp-train-form`, `:pt`: the Run form's warning.
- `dp-train-learn`, `:pt`: four levels in one battle (three on Platinum), a move learned over another and one declined, by Discord. First run at text speed SLOW; run again at FAST the same day after the owner's ruling, and passed.
- `dp-train-evolve`, `:pt`: two evolutions after one battle, a move learned by the first and declined by the second.

Passed, 10 regression runs: `dp-wild-run`, `dp-wild-spin:pt`, `dp-wild-shiny:pt`, `dp-walk`, `dp-walk:pt`, `dppt-starter-cycle:dp`, `hgss-route33-train`, `hgss-nav-heal-return`, `rs-train`, `rs-wild-run`.

What the runs changed, all in the scenarios and none in the bot:

- `dp-train:pt` first parked on the heal walk at the rival in front of Oreburgh's Gym (Accepted limits); the scenarios now set his hide flag.
- `dp-train-poison` read the HP one homeward line too early.
- `dp-train-trainer` on Diamond found no trainer: the save was made by moving the player, so the cave's people load only once it is entered by its door. The scenario walks out to the city first.
- `hgss-route33-train` failed once because nobody answered its Discord prompt, and passed with the answer. In that failed run the scenario's Cancel during the Discord wait did not end within 60 s; the feature changed no HGSS code, and this was not looked into.

Every heal trip in those runs got the nurse's plain greeting. Her morning, Pokérus and gold Trainer Card conversations (first visit and later ones) were added the same day as `dp-train-nurse` and `dp-train-nurse:pt` (#1608) and passed on Diamond and Platinum: 6, 7, 9 and 2 presses of A after the first, each sent once. Platinum's first run failed on the scenario's own line counting after a battle fled on a walk home (#1610).

Not verified by the end QA: an evolution on Pearl, the Flee at "Use next Pokémon?" on Pearl, the nurse's other conversations on Pearl, a heal trip through a cave with more than one floor, B at the evolution's animation, a held item, the Bicycle.
