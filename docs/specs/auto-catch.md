# Spec: Auto-catch (HGSS)

Status: Implemented, 2027-01-01, branch `feature/auto-catch`; not yet merged to `main`. Written from the owner's decisions of 2026-12-31 and 2027-01-01; he gave the go-ahead to build it on 2027-01-01.
Owner: Phil
Related: [research: the Bug-Catching Contest spike](../research/bug-contest.md) (the source for every address, press and timing here: "The battle reads for auto-catch", "The last ball" and "The battle bag, the catch and the faint"), [Bug-Catching Contest spec](bug-contest.md) (the first hunt that uses this), [game session](game-session.md) (how a press is gated).

## Summary

Today a shiny parks the hunt and the owner catches it by hand. Auto-catch is what the bot does in that battle when it is switched on: weaken the wild Pokémon without ever fainting it, give it a status, then throw balls until it is caught or the battle is over.

It is a broad feature for wild battles on HeartGold and SoulSilver, not shaped by the contest. It has two throws, chosen by the hunt that calls it:

- **The bag throw**: the best ball in the bag that is not a Master Ball, through the battle's bag screen.
- **The contest throw**: the one BALL button, which throws a Sport Ball.

It is switched on by a tick box on HGSS Wild Encounter, off unless ticked (owner, 2027-01-01), and it is always on in the Bug-Catching Contest hunt.

## Goals

- G1: the wild Pokémon never faints by the bot's own move. An attack is used only when it cannot faint it even with a critical hit.
- G2: every press is confirmed by the value it changes (the research doc's tables); nothing is timed. Each turn is decided from what the game reads at the menu, never from what the bot sent.
- G3: a shiny that is not caught stays on record as one, and the owner is told.
- G4: when the wild Pokémon could end the battle by itself, or the bot has nothing left to act with, it parks, as a shiny parks today, and the owner takes over by hand.

## Non-goals

- Ruby, Sapphire, Diamond, Pearl and Platinum.
- Trainer battles, double battles, the Safari Zone, roaming Pokémon.
- A Master Ball. It is never thrown.
- Using items on the party (potions, PP restores) in the battle.
- Giving a nickname. The question is always answered No (decision 17).
- A heal. Whether the party is fit to catch is the calling hunt's check before it starts (decision 7).

## Requirements

| ID | Requirement | Acceptance |
|---|---|---|
| FR-1 | Auto-catch starts where the battle event today parks for a target found: the encounter is already logged and the Discord alert already sent, unchanged. It runs only in a wild single battle on HGSS and only when switched on: a tick box "Catch shinies automatically" on Wild Encounter, on a Chained Encounter leg and on a plan's Wild Encounter step, unticked at first (a new `bool` on `NewEventArguments`) | With it off, a shiny parks exactly as today; `ApiContractTests` passes |
| FR-1b | **Moves it will not fight.** At the first menu, a wild Pokémon that knows Teleport, Roar, Whirlwind, Memento, Healing Wish or Perish Song parks the hunt at once, as a shiny parks today, with the move named in the Discord message: the owner catches by hand (owner, 2027-01-01). In the contest the same | Unit test for each move: no press is sent |
| FR-2 | At every battle menu (`ctx.sel` 1, command 5) it reads both battlers from the battle structs the bot already reads (`BattlePokemon`, `BattleEnemyPokemon`): HP, max HP, status (`+0x6C`), the four moves (`+0x0C`) and their PP (`+0x2C`), level, species. `Gen4BattlePokemonParser` gains status and PP. One action is chosen from that read alone | Unit tests: the same read gives the same action; nothing carries over from the turn before but the counters FR-6 and FR-7 name |
| FR-3 | **No damage at all** to a wild Pokémon that knows a recoil move, Explosion or Self-Destruct (its own four moves, decision 10): the damage step is skipped for the whole battle | Unit test over a wild move list with Take Down: the first action is the status move |
| FR-4 | **Damage.** A damaging move is safe when the damage service's highest roll with a critical hit is below the wild Pokémon's current HP; False Swipe is always safe and is skipped only on a wild Pokémon immune to it (Ghost types, decision 9). On the active Pokémon: False Swipe when it has it and the wild Pokémon is above 1 HP; else its safe move with the highest roll; a move the service cannot calculate is never used. The step ends when no safe move is left or HP is 1 | Unit tests: a move that could faint with a critical hit is not picked; False Swipe is picked over a stronger safe move; a Ghost type skips it |
| FR-5 | **Switching** (bag throw only, decision 8). When the active Pokémon has nothing for the step at hand, the bot switches with its existing gated switch, in this order of roles: a Pokémon with a safe damaging move, then one with False Swipe, then one with a status move, sleep before paralysis. A Pokémon with 0 HP or no PP for the role is not a candidate. In the contest throw there is no switching: the lead does each role it has a move for and a role it lacks is skipped (decision 11) | Unit tests on the order; the contest throw never sends a switch |
| FR-6 | **Status.** When the wild Pokémon's status reads 0: a sleep move, else a paralysis move. The turn is judged by the status read at the next menu, not by the move having been chosen: a miss and a "failed" both read as PP down by one and the status unchanged (seen). There is no limit: while the status reads 0 the move is tried again, until its PP is gone (owner, 2027-01-01). A move the wild Pokémon is immune to is not tried at all: by its type (Thunder Wave on a Ground type) or its ability (Insomnia and Vital Spirit for sleep, Limber for paralysis), from the game's data; the ability is in the battle struct (the game's code; its read was not run). No poison or burn move is ever used | Unit tests: a miss repeats the move with no count; an immune Pokémon is never given the move; a paralysed Pokémon is never given a sleep move |
| FR-7 | **Throw** once the damage and status steps have nothing left to do. Before each later throw the status is read again: at 0, with a sleep or paralysis move still available, that move goes first (sleep doubles the catch value, paralysis gives one and a half, the game's code). The bot counts turns itself for the ball choice | Unit test: a Pokémon that woke is put back to sleep before the next ball |
| FR-8 | **The contest throw**: touch BALL at the menu, confirmed as in the research doc (`ctx.sel` 14, command 22, script file 11). The bot counts its own throws against the 20 Sport Balls read at entry, since the game writes the count only when the battle ends | QA: a caught shiny in the contest |
| FR-9 | **The bag throw.** The ball is chosen by FR-10, then thrown through the bag screen, each touch at its gate and confirmed by the bag's state, page and slot (research doc, "The battle bag"): BAG (`ctx.sel` 8 and state 1), POKé BALLS (state 2, pocket 2), the ball's slot (state 3 and the slot at arguments `+0x29`), USE (the bag's task gone). The item at the chosen slot is read from the pocket's table before USE and must be the chosen ball; if it is not, the bot backs out and parks. When the bag's last used item is the chosen ball, the last-used button replaces the two middle touches. A ball on a later page is reached with the next arrow (`S.58.172`), confirmed by the pocket's scroll (arguments `+0x2C + pocket`); the ball is then the table's entry `6 * scroll + slot` (seen with nine kinds, two pages; more than two pages was not run) | QA: a catch through the full path and one through the last-used button |
| FR-10 | **The best ball** is the one with the highest catch value by the game's own formula (`BattleSystem_CalculateBallShakes`, decompilation), computed for each kind of ball in the bag: the species' catch rate, the ball's multiplier and its condition (type, level, turn, night or cave, water, fishing, already caught, base speed, weight, gender and species of the lead, the Moon Ball list), the HP term, the status term. A tie goes to the kind the bag holds most of. A Master Ball is left out. No ball left but a Master Ball parks the hunt | Unit tests against hand-calculated values for each ball with a condition; the Heavy Ball's penalty included, as the game has it |
| FR-11 | **A ball that fails** returns to the menu (getter states 30 to 32, then the wild Pokémon's turn): the next turn is decided by FR-2 again. In the contest the last ball failing ends the battle with no menu (seen): that is FR-14 | Unit test on both |
| FR-12 | **A catch.** A at the Pokédex page when it shows (getter state 13; it does not show for a species already caught), No at the nickname question (state 19, `S.128.142`; it does not come in the contest), then the field. Each is one press at its gate, confirmed by the getter's state leaving it | QA: a new species and one already caught |
| FR-13 | **After the catch, bag throw**: the hunt goes on (owner, 2027-01-01). It does what Resume does today after a catch by hand, by the same code: the catch check, the save, then on or stopped by the target's rules. An unconfirmed save parks and stays retryable, as today. **Contest throw**: the hunt stops on the field and sends nothing more (the contest spec) | QA: a caught shiny is recorded and saved and the hunt goes on |
| FR-14 | **A shiny not caught.** When the battle ends without a catch (the wild Pokémon fainted or fled, the last Sport Ball failed, the lead fainted in the contest), the encounter row stays as logged, a shiny with no caught row, and one Discord message says so through the existing stop notice: the species, the game file and how the battle ended. Then the hunt goes on: a wild hunt carries on hunting (owner, 2027-01-01), the contest soft resets (decision 13) | Unit test: one message; the encounter row is untouched |
| FR-15 | **The active Pokémon faints** (bag throw). The game asks "Use next Pokémon?" (lead HP 0, script file 231). The bot answers Use next Pokémon, picks the tankiest Pokémon left (below) in the party list and touches SHIFT, each touch at its gate: the party list's task and its state 1, then state 2 with the chosen slot at the arguments' `+0x11`, then the task gone and the battle struct holding the new Pokémon (research doc). Auto-catch then goes on with that Pokémon. With no Pokémon left the game has ended the battle: FR-14. This replaces the park of decision 16 (owner, 2027-01-01) | Unit tests on the choice; QA: a faint, the switch, then the catch |
| FR-15b | **Parking.** The bot parks in Waiting with one Discord message naming what it saw, and sends nothing more, when: the wild Pokémon knows a move of FR-1b; no ball is left to throw; the bag shows another item than the chosen ball; a read or a press goes stale. The owner catches by hand and Resume works as today | Unit tests: one message per stop |
| FR-16 | **The active Pokémon in danger** (owner, 2027-01-01: "throw is fine"): when the wild Pokémon's strongest move could faint the active Pokémon this turn (the damage service, with a critical hit), auto-catch stops weakening and only throws. In the contest a fainted lead ends the contest and loses the shiny (seen), so there this is the only protection once the battle has begun | Unit test on the switch to throwing |
| FR-17 | New reads go on `HgssPointerService` in its address-table format, from the research doc: the main task queue (`0x021D1124`) and its task array (read whole in one frame; the linked list can look empty between two reads), the bag task's function (`0x02222671`) and data (state, page, pocket, the pocket tables, the arguments with the slot and scroll), the party list's task (`0x0221BE99`), its state and the chosen slot, and the status, moves and PP offsets of the battle struct. `[BattleSystem + 0x19C]` is not used: it only looked like the bag (research doc) | Reviewer check against the research doc |
| FR-18 | Every wait goes through `GameStateWait` and ends in its state, cancellation or a stale-timeout naming what it saw. A single press is sent again only when its own value proves it was dropped | `ci-local` passes with no new banned-symbol count |
| FR-19 | Logging: one `[AutoCatch]` line per turn (the read, the action, why) and per throw (the ball, its catch value, caught or not). The guide's Wild Encounter page gains what auto-catch does and when it parks | QA logs; reviewer check |

## How a turn is decided

The steps, in order, each from the read at the menu:

1. The battle is over: caught (FR-12) or not (FR-14).
2. First menu only: the wild Pokémon knows a move of FR-1b: park.
3. The active Pokémon has 0 HP: switch to the tankiest left (FR-15); in the contest the battle has already ended.
4. The active Pokémon is in danger (FR-16): throw.
5. Damage is allowed (FR-3) and a safe move lowers HP further: use it (FR-4), switching for it if the throw allows (FR-5).
6. The status is 0 and a status move is left: use it (FR-6), switching for it if the throw allows.
7. Throw (FR-8 or FR-9).

**The tankiest** (owner, 2027-01-01): of the party's Pokémon that can still fight, the one that loses the smallest share of its current HP to the wild Pokémon's strongest move, by the damage service. The party list's six slot touches and the read that proves each are in the research doc (launch 6).

A Pokémon holds one status: once paralysed it cannot be put to sleep (seen, three times). Sleep is tried first for that reason, and because it is worth more to the catch.

Sleep does not last: the counter the game sets read 2 to 5, it falls on each of the wild Pokémon's turns including the one it fell asleep in, and the Pokémon wakes and attacks in the turn it reaches 0 (seen). So the status is read at every menu and never assumed.

## Depends on

- The damage service answering "highest roll with a critical hit" for a move. `SmogonDamageService` passes options through to the calculator today; the planner confirms the critical-hit option and the data it needs.
- The catch rate, base speed and weight of a species, and a move's effect (recoil, Explosion, Self-Destruct, sleep, paralysis, False Swipe). Where the bot's metadata lacks one, it is added as generated data from the decompilation and listed in the PR.
- Whether the species is already caught: the Pokédex read the bot has, or a new one.

## Code

| Where | What |
|---|---|
| `Games/Hgss/HgssCatchTurn.cs` | new: the turn decision, no presses |
| `Games/Hgss/HgssAutoCatch.cs` | new: the loop, the two throws, the switch, the presses after a catch |
| `Games/Hgss/HgssBattleOrchestratorEvent.cs` | hands a found target to auto-catch when it is on |
| `Games/Hgss/HgssPointerService.cs`, `HgssSession.cs` | the task array scan, the bag, party list and catch reads, the ball conditions |
| `Games/Gen4BattlePokemonParser.cs`, `Pokemon/BattlePokemon.cs` | status, moves, types, ability, item, live stats, stages and the locks on a move |
| a catch-value calculator beside the damage service | the game's formula and the ball table |
| `BotEvents/NewEventArguments.cs`, `BotControl/EventRegistry.cs`, the dashboard's Wild Encounter form and `types/api.ts` | the tick box |
| `docs/guide/04-hunts/01-wild-encounter.md` | what it does and when it parks |

New names to list in the PR: the auto-catch class, the catch-value calculator, any generated data file, the argument for the switch. No new package or config key.

## QA

Once, on the feature tip, HeartGold and SoulSilver (the spike ran HeartGold only):

- A forced shiny caught through the bag: weakened, put to sleep, caught, recorded, saved.
- The same with a lead that knows only a status move, and with one that knows neither.
- A wild Pokémon with a recoil move: no damage done.
- A switch to the False Swipe user and to the status user.
- The lead fainting: the switch to the tankiest, then the catch.
- A wild Pokémon that knows Teleport: the hunt parks with its message.
- A ball from the pocket's second page.
- A ball that fails, then one that catches; a species already in the Pokédex.
- The contest throw is covered by the contest's QA.

## Tasks

| Task | What | Depends on |
|---|---|---|
| A | The battle reads: status, moves and PP, the bag, the party list and the getter's state (FR-2, FR-17) | |
| B | The data and the damage question: highest roll with a critical hit, move effects, species catch data (FR-1b, FR-3, FR-4, FR-6) | |
| C | The catch value of each ball and the choice (FR-10) | B |
| D | The turn decision, no presses (FR-1b to FR-7, the tankiest of FR-15, FR-16) | A, B |
| E | The presses: both throws, the switch, the faint, the catch, parking, the log (FR-5, FR-8, FR-9, FR-11, FR-12, FR-15, FR-15b, FR-18, FR-19) | A, C, D |
| F | The tick box in the backend and the hand-over, going on after a catch or a loss (FR-1, FR-13, FR-14) | E |
| G | The dashboard's tick box and the guide (FR-1, FR-19) | F |
| H | The QA scenarios, HeartGold and SoulSilver | F, G |

## Rulings during the build

Made by the orchestrator where the requirements did not say, 2027-01-01. Those marked **owner confirmed** he accepted as built, 2027-01-01.

- **Which attacks are safe (FR-4), owner confirmed.** Besides the critical roll, the move's own effect must be on a short list: plain hits, high critical, priority, flinch and stat changes. Burn, poison, trapping, confusion, several hits, several turns, U-turn and our own Explosion are never used.
- **Wild moves that stop all damage (FR-3), owner confirmed.** Besides recoil, Explosion and Self-Destruct: Jump Kick, High Jump Kick, a Ghost's Curse, and Thrash, Petal Dance and Outrage.
- **Wild moves that stop ordinary attacks only.** When the wild Pokémon could act first and make the roll too low (Transform, Belly Drum, Swagger, Roost, Encore and the like), only False Swipe is used.
- **Known limit: our own Pokémon's ability.** A wild Pokémon at low HP that hits a Pokémon with Rough Skin, Poison Point, Flame Body or Effect Spore, or one holding a Jaboca or Rowap Berry, can faint from it. Nothing in the bot prevents that; do not lead with one. The same for a wild Metronome that calls Explosion.
- **Known limit: a Pokémon that does not obey.** A traded one above the badges' level can use another of its moves instead of the chosen one. The bot does not read this; do not bring one.
- **Sand Stream and Snow Warning** on the bench are never switched in for a role, since their weather would faint the wild Pokémon; after a faint they come last.
- **The roll** uses both battlers' live stats, types, ability, held item, stages and the weather. What cannot be calculated is not safe to use, and counts as danger when it is the wild Pokémon's.
- **No Pokémon left (FR-15), owner confirmed.** The hunt parks with the lost-shiny message; it does not go on from a blackout.
- **A ball's condition that does not read** counts as not met, and the log says so.
- **A move the game refuses** (Disable) is left out, and the turn is decided again. Encore, Taunt, Torment and a Choice item are read, since there FIGHT can attack at once, or with Struggle.
- **Damage is done (FR-4)** at HP of 1 plus a sixteenth of the max or less, so that Leftovers do not keep False Swipe going. None is done while the wild Pokémon is poisoned or burned, or loses HP to sandstorm or hail, **owner confirmed**.
- **The moves of FR-1b** are looked for at every menu, not only the first.
- **Switching (FR-5)** is one new switch for the menu and the faint question, each touch gated on the party list; the training hunts keep their macros.
- **The contest throw (FR-8)** does not count against the 20 Sport Balls: the last one failing ends the battle, which is the loss.
- **What it covers:** whatever parks as a target today. A shiny the milestone does not need is passed, as today.
- **Caught, but the check does not find it:** the hunt parks with one message and keeps looking for it at Resume.

## Results

QA on the feature branch, 2027-01-01, through `Scripts\qa.ps1`; the runs are on [#1592](https://github.com/ppicinic/ShinyBotHunter/issues/1592).

| Scenario | Result |
|---|---|
| `hgss-auto-catch` (HeartGold) | pass |
| `hgss-auto-catch:ss` (SoulSilver) | pass |
| `hgss-auto-catch-parks` (Teleport; the box on Ruby) | pass |
| `hgss-auto-catch-faint` (the faint and the switch, a lost shiny, Stop) | pass on the tip; its parts passed in all seven runs of the day |
| `hgss-auto-catch-faint:last` (no Pokémon left) | pass |
| The box off: `hgss-wild-catch-resume`, `:ss`, `hgss-wild-trainer`, `hgss-route33-train-free`, `rs-wild-catch-resume` | pass |
| `dp-wild-shiny:pt` | pass |

The first scenarios ran at `43f29b7d`, Platinum at `120ce3c2`, the last two at `a82c2945`; only the QA folder, `qa.ps1` and docs changed between them. `dp-wild-shiny` was not run: a milestone of another session was in the local stores.

Not shown by any run: the contest throw (the contest's own QA), a cave's terrain and time values, a wild Pokémon that flees in the middle of a battle, a move the game refuses, Encore and the other locks on a move, a status move that misses, battle style Set, the switch and the faint on SoulSilver. Most ball conditions are held by unit tests; the reads behind them were seen except in a cave.

For the contest feature: `HgssAutoCatch.RunAsync` with `CatchThrow.Contest` answers a catch at the "Caught!" screen, whose own press belongs to the contest hunt, and a lost shiny or a fainted lead as `Lost` or `NoneLeft`. It does not count against the 20 Sport Balls.

## Open questions

None.

## Answered by the owner, 2027-01-01

- A tick box on Wild Encounter switches it on.
- After an auto-catch in a wild hunt the hunt goes on.
- After a shiny is lost in a wild hunt the hunt goes on.
- A status move is tried for as long as there is no status, with no count, unless the Pokémon is immune.
- In danger, throwing only is fine. On a faint, switch to the tankiest.
- A wild Pokémon with Teleport, Roar, Whirlwind, Memento, Healing Wish or Perish Song: park.
- The tankiest is the Pokémon that loses the smallest share of its current HP to the wild Pokémon's strongest move.
- The ball pocket's second page is to be spiked, not left out. Done the same day: launch 6.

## Decided by the owner

Listed in the [research doc](../research/bug-contest.md#decisions): decisions 4, 6, 8, 9, 10, 11, 12, 17, 18 to 24 and 30. Decision 16 is replaced by 22.
