# Spec: training in Diamond, Pearl and Platinum

Status: **Draft, not approved.** Written from the spike of 2026-12-30; the owner answered its questions on 2026-12-30 (below). No code until his go-ahead.
Last updated: 2026-12-30
Owner: Phil
Related: [research: the training spike](../research/dppt-training.md) (the source for every value here), the [Diamond and Pearl wild hunt](dp-wild-hunt.md) and [Platinum wild hunt](pt-wild-hunt.md) specs, the HGSS training this copies ([state reader](hgss-state-reader.md), the [Wild Encounter guide page](../guide/04-hunts/01-wild-encounter.md)), [game session](game-session.md) for the press rules.

## Summary

The owner asked (2026-12-30): "i want to add training for DPPt. all 3 games. switch and standard. probably should add support for poison and caves as well."

Diamond, Pearl and Platinum bots get the Train Type choices of the Wild Encounter action that HeartGold and SoulSilver have: **Standard** (the first party slot fights every battle) and **Switch** (the first slot is sent out, the Battler is switched in and fights), with Target Level, the level-up and move-learning flow, evolution, and the heal trip to a Pokémon Center. Poison stops neither the walk nor the hunt. Training works on cave floor as on grass.

The spike found the three games' battles to be HGSS's battle with other numbers: the same menu byte, command, experience task and evolution scene, at offsets that are the same on all three games but for five values. So this spec is "what HGSS training does, on `GameFlavor.DP` and `GameFlavor.Pt`", and the differences below.

## Requirements

| # | Requirement | How it is checked |
|---|---|---|
| FR-1 | `HasTraining` is true on DP and Pt. The Train Type, Target Level and Battler fields are no longer greyed out, and `trainingRefusal` no longer refuses them. No Target becomes selectable with a train mode. | Profile tests; the dashboard form on a DP and a Pt emulator entry. |
| FR-2 | The state reader tells the battle's screens apart as HGSS's does: the menu, the move list, a script running (with its file), the experience task's prompt states 11, 13, 21, 23 and 34, the battle over, the evolution with its state, its printer and the summary's state and cursor. The numbers that differ by game come from `DpptPointerService` (research, "Diamond and Pearl"). | Reader tests over recorded blocks for each screen, on both tables. |
| FR-3 | The battle state (the active Pokémon's HP, moves and PP, the wild Pokémon's HP, the party) is read from the battle context's battlers at `ctx + 0x2D40` and from the party, through the pointer chain from the field system. No offset from a heap base. | Parser test over the dumps in the run folder; a QA battle. |
| FR-4 | **Standard.** At the menu: FIGHT, checked by the menu byte leaving 1; the move the damage calculator picks, checked by the menu byte leaving the move list's value; then the wait for the turn's end. The first touch of a battle is sent 25 frames after the menu first reads, a later turn's 12 frames after. | QA: a battle fought to the faint on each game. |
| FR-5 | **Switch**, as on HGSS: one macro for the Battler's slot (POKéMON, the Battler's cell, SHIFT, with the measured waits inside it), sent once at the menu and checked by battler 0's personality value being the Battler's. When the menu comes back without the switch, the macro is sent again, three times at most, then the bot flees, as HGSS does. | QA: a switch on each game, with the Battler in slot 2 and in another slot. |
| FR-6 | **Level-up.** A at state 11 and at 13, each checked by the state leaving it. A move into an open slot needs no press. With four moves the Discord question is asked at state 21, as on HGSS; Keep is the bottom button then the top button at state 34; Forget is the top button, then the move's cell and (32, 172) at state 23. The waits before the buttons are 35 frames at 21 and 62 at 34; a touch is sent again only while the state still reads 21 or 34. | QA: a level-up, a learn into an open slot, a declined move and a replaced move. |
| FR-7 | **Evolution.** A at each waiting state of the scene (3, 12, 15, 17, 26, 28, 30, 37, 36), sent once the scene's printer reads its arrow state, and checked by the state leaving. At 21 A accepts and B declines; at 35 A. In the list (state 23, summary state 9) Down is pressed until the cursor byte reads the slot, each press checked on the cursor, then A. | QA: an evolution with a declined and with a replaced move, on Diamond and on Platinum. |
| FR-8 | **The heal trip**, as on HGSS: before an encounter, when the fighter is at a quarter of its HP or less, or has fewer than 3 PP on damaging moves, the bot walks to the nearest Pokémon Center, heals and walks back. At the nurse: A from the free field, A at each arrow (printer state 2), A at the Yes/No wait function, A at the last wait, each checked by the state it leaves. The 17 standard centers share the tile (8, 6) below the nurse. | QA: a heal trip from grass and one from a cave. |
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

New `DpptPointerService` members (the battlers, the experience task, the evolution scene, the summary cursor, the printer table and its state offset, the script wait functions, the script id's offset); `GameScreen` values are HGSS's, none new; macros under `Macro/Configs/DP/` and `Macro/Configs/Pt/` for the party slots; a DPPt battle event that fights, and the heal walk, the nurse and the poison script in `DpptNavigatorEvent`; QA scenarios with their cheats (experience, moves, HP and status set in memory, as the spike did). Whether the level-up and evolution flow is shared with HGSS's `LevelUpFlow` or written beside it is for the plan: the states are the same numbers, the presses are not.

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

- Text speed FAST was the only one run. Every wait ends on a state, so a slower speed takes longer and should not break; it is not verified.
- No double battles, no Safari, no fishing or surfing training.
- A shiny met while training is treated as the wild hunt treats it: a target parks the hunt at the menu, any other is fought.
- Struggle (no PP) is not handled: the heal trip leaves at fewer than 3 PP, before it can happen.

## Not verified by the spike

- The nurse's wait functions on Pearl. Its printer and printing function read at Diamond's addresses.
- The evolution's printer gate on Diamond and Pearl (swept on Platinum; Diamond's timed waits match Platinum's to a few frames).
- "Use next Pokémon", B at the evolution's animation, a held item, the Bicycle.
- A heal trip planned by the bot's pathfinder, and a cave with more than one floor between the hunting spot and the center.
