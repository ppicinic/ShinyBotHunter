# Spec: game session surface (D1)

Status: Approved by the owner on 2026-12-15 (T0, #1114, epic #1113); T3 to T10 built and on `main`; T11 to T14b built on `feature/agent-readiness-3b-presses`, not yet on `main`; the emulator pass on the feature tip is still to come
Last updated: 2026-12-31
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md) ("Module design", D1, tasks 3.0 to 3.2), [Phase 3 feature doc](agent-readiness-3-modules.md) (M0 to M3, open questions 1, 8, 9, 10, "Withdrawn 2026-12-15, reinstated the same day"), [game profile spec](game-profile.md), [HGSS state reader spec](hgss-state-reader.md), [engineering principles](../engineering-principles.md) (2.19, rule 16)

Every line number below was read on the feature tip `f0f094da` (T1 and T2 merged). The downcast list is the measures test's own printout on that tip; the raw-press list is the RS0030 R2 warnings of the same build. The operations table, the two declared lists, the raw-press inventory and `RunRepeatMacro`'s sites are restated on `fc4f0a81`, with T14b done. The stable-macro list is closed (Phase 7, #1234). Its four files' rows, the operations' counts, the tokens and R2's total are restated on `df618568`, and each restated row says so.

## Summary

A hunt today is handed `IBot`, which is the emulator's command client, its memory client and its launcher in one, plus a general address table that each flavor event casts back to its own type. This spec gives the hunt one surface for reads and presses:

- Each flavor has a session type (`HgssSession`, `RsSession`) holding its typed table, its typed readers and the questions only that flavor answers, so a flavor event never casts.
- Shared code asks the profile questions every flavor answers, along axis 1.
- `IBot` stops being an `ICommandClient`. A hunt presses through the operations on `GameStateWait`, statics that take the bot. Macros are primary: a whole macro is sent and then checked, never split to insert gates.
- One declared list is the only place a press goes without a check after it: "repeat until", at six sites.
- Memory reads stay on `IBot`, banned outside `Games/` and `Emulators/` by an analyzer error.

The spec lists every downcast and every raw-press site with what replaces it and the task that does it.

## Goals

- No flavor downcast outside the three profile files (M2).
- No raw press outside `Bot`, `GameStateWait` and the declared list (M3), or R2 a ratchet at its new low with each remaining site named. Outcome: a ratchet at 33 calls in 9 files after T14b, and at 8 in 5 since Phase 7 closed the stable-macro list (#1234) and at 10 in 6 since #1513, each named in the raw-press inventory; the one site off the list is `W.60`, a frame wait with no key.
- No memory read outside `Games/` and `Emulators/` (T14, feature doc open question 10).
- The same `FakeBot` serves the tests; no new fake.

## Non-goals

- Any change to what a hunt does, other than a macro that gains a check after it.
- Splitting a macro to gate inside it.
- Staging saves for the Togepi egg, the older HGSS starter hunt or Wishmaker, or touching their presses. [Phase 7](agent-readiness-7-old-hunts.md) gave their presses checks.
- Phase 5 and 6, #961, the `BotService` split (T18) and its four type tests (feature doc open question 7).
- The per-site evidence table of T11. This spec states the rule; T11's plan comment carries a row per site.

## Requirements

| ID | Requirement | Task |
|---|---|---|
| S1 | No flavor downcast outside the three profile files; the six inside stay | T3 to T10 |
| S2 | Shared code asks the profile; it names no flavor type | T3 to T6 |
| S3 | A flavor event receives its flavor's session; it does not cast `bot.Addresses` | T8 to T10 |
| S4 | A hunt presses through the `GameStateWait` operations only, statics that take the bot (owner, 2026-12-17). `RepeatUntilAsync` is R2-banned from the task that adds it (T14b), with per-file counts as its allowed sites (`RunStableMacroAsync`, banned with it, was deleted in Phase 7, #1234); `ICommandClient` goes from `IBot` | T11 to T14 |
| S5 | The press primitive sends a single press again only on the evidence that it was dropped; a whole macro is sent once | T11 |
| S6 | `RunRepeatMacro` and `RunMacros` are classified: three seeks, six declared "repeat until" sites (four until 2026-12-29), `RunMacros` deleted | T13, T14 |
| S7 | `FakeBot` and `FakeMemoryClient` stand in; no new fake | every task |
| S8 | Every row of both inventories names its task | this spec |

## Design

### The general session: `IBot` and its gated operations

`IBot` stays the type every hunt gets. There is no new general session type and no new interface.

- It stops inheriting `ICommandClient` (T14b). `Bot` keeps its command client private. `IBot` declares the two raw sends, `RunMacroString` and `RunRepeatMacro`, which R2 bans; the compiler does not stop a hunt calling them, the R2 ratchet does. They are called only in `Bot` (forwarding), in `GameStateWait` (under the operations) and at `W.60` (the raw-press inventory).
- It keeps `IMemoryClient`. A build error bans the memory methods outside `Games/` and `Emulators/`, as R2 bans presses (owner, 2026-12-15, feature doc open question 10). `bot.Overworld` and `bot.State` are readers and are not banned.
- The non-press members of `ICommandClient` used through the bot today (`WaitForMacroAsync`, `ClearMacro`, `FlushSave`, and the three recording calls `MacroRecordingService` makes) become members of `IBot` itself, forwarded by `Bot`. `Connect` stays on `ICommandClient` only. `Tap`, `Hold`, `HoldFrames`, both `Release` overloads, `RunMacros` and `MacroStruct` had no caller left and are deleted (T14b).
- `Save` and `SoftReset` stay where each flavor already implements them: `GameProfile.SaveGame` and `WaitForIntro`, and `IStarterHuntSteps` (`SoftResetAsync`, `SaveAfterShinyAsync`). HGSS's soft reset becomes two halves on `HgssSession` (below).

The operations are statics on `GameStateWait` that take the bot, not `IBot` members (owner, 2026-12-17, #1190 Q1): there is one implementation, and `FakeBot` runs the same code with no copy. Each count is of `GameStateWait.<operation>(` calls outside `GameStateWait.cs` on `df618568`; the lines named in the table are on `fc4f0a81`.

| Operation | What it does | Callers by count | Replaces |
|---|---|---|---|
| `TryPressUntilAsync`, `PressUntilAsync` (the `IBot` forms), `PressConfirmedAsync`, `PressThenUntilAsync` | Sends one press or one whole macro, waits for it to end, then waits on the byte that shows it landed. A single press is sent again only on the evidence that it was dropped (the rule below). A whole macro is sent once; the wait ends in the awaited state or a stale-timeout naming what it saw, and on a failed check the caller decides | 21 of the `IBot` forms in 11 files (7 `TryPressUntilAsync` in 7, 14 `PressUntilAsync` in 5); 20 `PressConfirmedAsync` in 5 files; 19 `PressThenUntilAsync` in 3 files | the `Func<Task>` press closures; `PressAsync`, private since T12; the hand-rolled loops at `RunEncounterEvent.cs:178`, `RsStartMenuService.cs:109` |
| `PressThenAsync` | Sends a whole macro once, waits for it to end, then runs the caller's own check (a ready wait, a save-file poll, a `TryUntilAsync`) and returns its result. Nothing is sent again. The "macro, then check" kind where the check is not a snapshot wait | 30 in 13 files | the `RunMacroString`, `WaitForMacroAsync` and check at the macro-then-check sites; `RsStarterHuntSteps.RunMacro` and `HgssStaticStart.PressAsync` |
| `WaitUntilAsync` | Waits on a read with a stale-timeout; nothing is pressed | 52 calls of `GameStateWait.UntilAsync` in 16 files outside `GameStateWait.cs` | It is `GameStateWait.UntilAsync` over the bot's own `State` |
| `WalkAsync` | Sends a route macro and hands the caller's race the macro-end task. It does not clear: each site clears and waits the macro out itself, as before (#1190 Q3), since RS keeps B held across segments and the six differ. Static's two walks clear and then await the macro end on every path but cancellation | 6: `HgssSegmentWalk.cs:25`, `RsNavigatorEvent.cs:200`, `HgssStaticEncounterEvent.cs:318` and `:338`, `DpptStarterHuntSteps.cs:176`, the Headbutt return walk (`HgssHeadbuttEncounterEvent.cs:148`) | the six hand-rolled races |
| `SeekAsync` | Repeats a movement macro until a battle or a stop, then clears, on a match, a timeout or cancellation. It does not wait the macro out; each site still does | 3: `RunEncounterEvent.cs:91`, `SpinEncounterEvent.cs:75`, `HgssEggHatch.cs:38` | `RunRepeatMacro` with `SpinEncounterEvent.SeekAsync` and the egg pacing |
| `RepeatUntilAsync` | The declared "repeat until" operation: repeats a press macro until a read says the screen left, then clears. Allowed only at the six sites in its list | 5 in 3 files, the declared list (3 in 2 until the two of 2026-12-29, #1513); Headbutt's B, the one other site, is a `PressUntilAsync` | `RunRepeatMacro` at the three older sites; the two in `DpptBattleEvent.cs` are new |
| `GameCode` | The ROM's game code, which `Bot` reads from its `GameContext` | 1: `RsSession`'s constructor (option 1 below) | nothing; new |

`SeekAsync` and `RepeatUntilAsync` are the same mechanism (repeat, read, clear). They are two operations so that the declared list stays short: a seek moves the player and is stopped by the battle it finds; a repeat-until presses a button and is on the exception list. Both run over one private method in `GameStateWait`.

`WaitUntilAsync` was not built: reads still call `GameStateWait.UntilAsync`, which T14b left out of scope, since a read is not a press. The `Func<Task>` forms of `TryPressUntilAsync` and `PressUntilAsync` stay public; the `IBot` forms run on them, and no hunt calls them.

**Tokens.** An operation that waits for a macro end hands the caller's token to `WaitForMacroAsync`; `PressThenAsync` and `WalkAsync` take none by default. Each site keeps the token it waited with before T14b (#1190, must-change 1). The save path's sites take no token or `CancellationToken.None`, so a Stop never cancels a save partway. On `df618568` these are the older starter hunt's cursor, take and save (`ShinyStarterEvent.cs:221`, `:229`, `:155`, `:237`) and its flush (`:121`), the save the Togepi egg shares with Primo (`HgssPrimoEggEvent.cs:323`), and Wishmaker's start menu, save macro and save-file poll (`WishmakerJirachiEvent.cs:242`, `:243`, `:164`). The gated forms take one token for the macro wait and the poll. `SeekAsync` and `RepeatUntilAsync` take none, as they do not wait for the macro end.

`GameCode` is a member on an existing interface, not a new abstraction, so rule 2 does not decide it; by the count it has one caller. Open question 2 has the alternative.

#### The one resend rule

A single press is sent again only when a read after it shows the evidence that it was dropped: the byte it changes still holds the value it held before the press, past the window the research doc measured for that byte. A read that shows anything else gets no second press, and a wall clock alone never sends one.

A whole macro of more than one press is sent once. An unchanged byte after it proves nothing, since earlier inputs in it may have landed. On a failed check its caller decides, as each does today: it resets and tries again by a reset it already owns (DPPt's continue, `DpptStarterHuntSteps.cs:273`, soft resets and continues again), or it stops with a message naming what it saw.

A site with no evidence byte stays on today's rule (press again after `confirm` has passed on the wall clock) as a counted, named exception, and goes to the plan session with its row in T11's plan; it is not given an invented byte.

`TryPressUntilAsync` and `PressUntilAsync` keep the rule through an optional `dropped` predicate: after the first press, a window of `confirm` presses again only when the read that ended the window before it is the dropped value; a read in between gets no press, and when the attempts run out the stop names the state it last saw. A call that passes no predicate keeps the old rule and is one of the named exceptions listed in T11's PR (#1175). The nurse's `T.Up;W.5;T.A` is a two-press macro sent again while the field is free, by the plan session's ruling on #1175. `PressConfirmedAsync` keeps the rule: it presses once more only when the whole snapshot still equals the one taken before the press.

#### Macros are primary

The rule this spec states, by the plan session's ruling from the owner's words of 2026-12-15:

> Macros are primary. A predetermined macro is never split to insert gates; the gate goes between macros, after a macro, on the byte that shows it landed, before the next input.

Per-press gates stay only where the game waits on a menu or a message and frames do not matter, which is where they are today (the closures in the raw-press inventory). Every other raw press gets its check in this phase, or is on the declared list.

#### The declared list

**Repeat until.** The owner chose the option "Declared 'repeat until'" on 2026-12-15 (feature doc open question 9): one named operation, allowed only where an extra press is harmless, the exception to rule 16, with no emulator research. A new site needs his ruling; Headbutt's B is the fourth, by his ruling of 2026-12-17. The two B sites in the Diamond and Pearl battle are the fifth and sixth, by his ruling of 2026-12-29: asked whether to press B after Run as well, until the player can move again, he said "Yes, both" (#1513). The same two sites serve Platinum, by his ruling of the same day (#1519), so the list stays at six. His first ruling named the sites as `HgssBattleOrchestratorEvent.cs:149, 378`; T2 moved them to `:141` and `:370`, and T14b's PR 2 to `:141` and `:362`.

| Site | Macro | Repeats until | Why a surplus press is harmless, and where that comes from |
|---|---|---|---|
| `HgssBattleOrchestratorEvent.cs:141` (`Flee`), through `RepeatUntilAsync` | `W.10;S.Run.3` (a touch on Run, every 13 frames) | the screen leaves `BattleMenu` | The code's comment: the menu takes input 10 frames to about 1 s after its first snapshot and nothing readable says when, one press at `W.10` was lost two times in three, and the repeat is "harmless on later screens". The repeat starts only after the menu's message was seen printed and cleared. Read from the code; not measured |
| `HgssBattleOrchestratorEvent.cs:362` (`PokemonDataPending`), through `RepeatUntilAsync` | `T.B;W.5` | the screen is `BattleMenu` | B advances the battle's opening messages; the repeat is cleared on the first `BattleMenu` snapshot. Every next input the bot sends at the battle menu is an absolute touch, so a cursor a surplus B moved cannot matter: Fight is `S.MoveOne` to `S.MoveFour` (`:253`), Run is `S.Run.3` (`:141`), and the switch starts with `SwitchPokemonInit` (`W.30`, then `S.BattlePokemonMenu`); a shiny parks in `Waiting` with no input, unless auto-catch is on. Fight and Run also wait for the menu's message to print and clear first. What B itself does on the HGSS battle menu is not measured |
| `RsStarterHuntSteps.cs:271` (`AdvanceUntilStarterIsOutAsync`), through `RepeatUntilAsync` | `MashB` (`Macro/Configs/RS/mash_b.yaml`: `T.B`, `W.30`) | the starter's species is seen in battle and `gBattleCommunication[1]` is 4, the action menu | The macro file's own note: it is meant for `RunRepeatMacro`, stopped by `ClearMacro` once memory shows the battle far enough along, and a fixed-length mash "would desync" with load timing. The bot sends no later input at that menu: `StarterHuntEvent` (`:73` to `:94`) either soft resets (`steps.SoftResetAsync`, `:77`) or parks the shiny in `Waiting` for the operator to play out the battle. What B itself does at the RS action menu is not measured |
| `HgssHeadbuttEncounterEvent.cs:69` (the thing in front is not a headbutt tree), through `PressUntilAsync(bot, …)` | `T.B;W.20`, sent again every `PressConfirm` (1 s after the macro, about 1.35 s apart), up to 20 times | the field is free | Added by the owner on 2026-12-17, "Leave headbutt as is and record it". B advances text, answers No at a question and closes a sign or a plain message, which the checked script presses cannot. The hunt then parks, naming the script. It is reached only when the anchor does not face a tree, and a milestone anchor is walked to by the pathfinder, so it is rare. Not measured: no Headbutt save can be staged |
| `DpptBattleEvent.cs:84` (the opening), through `RepeatUntilAsync` | `MashB` (`Macro/Configs/DP/mash_b.yaml` and `Macro/Configs/Pt/mash_b.yaml`: `H.B.3`, `W.1`; B down for 2 frames in 4) | the screen is `BattleMenu` | Added by the owner on 2026-12-29, "Yes, both". B passes the battle's opening messages: the menu came 138 to 140 frames sooner. The repeat is cleared on the first `BattleMenu` snapshot and its end awaited, before the wild Pokémon is read. One or two presses can still reach the menu, a target's too: B there did nothing for 90 frames, in three battles of three, and the touch on RUN was taken from frame 18 as without B. Measured on Diamond, [research](../research/dp-wild-hunt.md), "B through the opening and after Run". On Platinum by his ruling of 2026-12-29, "you may press b where diamond pearl did for speed up in platinum": the menu came 126 to 128 frames sooner, B at it did nothing for 90 frames in four battles of four, and the touch on RUN was taken from frame 19, [research](../research/pt-wild-hunt.md), the section of the same name |
| `DpptBattleEvent.cs:130` (after a taken touch on RUN, in a hunt without training), through `RepeatUntilAsync` | `MashB`, as above | the field is free, or the screen is `BattleMenu` again (a failed escape) | Added by the owner on 2026-12-29, "Yes, both". It starts only once the menu byte has left 1. B passes the escape's message: the field was free 138 frames sooner, and 128 on Platinum, where the ruling above covers this site too. In the free field B alone does nothing on foot, and the Run hunt and the walk hold it anyway; on the Bicycle it changes gear (Platinum's source, `player_move.c`; not measured). If the escape failed, B does nothing at the menu that comes back, and the hunt stops there. If the lead faints, B answers "Use next POKéMON?" with no; if the whole party faints, B passes the blackout. The Pokémon in front is logged and not a target, so nothing is lost. The time and the menu are measured, as above. A failed escape and a faint were since seen on the three games with nothing pressed, not under this B ([research](../research/dppt-training.md), "Round 2"; #1514). A hunt with training presses no B here |

**How the list is held.** `RepeatUntilAsync` is a banned symbol under R2 from the task that adds it (T14b), with per-file counts in `Scripts/warning-baseline.json` as its allowed sites: 5 calls in 3 files. Headbutt's B is a `PressUntilAsync` with its 20 attempts and 1 s confirm unchanged (#1190 Q4), so the spec holds it on the list, not R2. The limit: the baseline is per file, so a macro swapped for another inside a listed file keeps the count. R2 also cannot see a `PressThenAsync` whose check proves nothing, or a press macro sent through `SeekAsync` or `WalkAsync`. Catching those is the reviewer's check.

### Flavor session types and their questions

A session is a class in the flavor's folder, built over one bot. It holds the typed table and the typed readers, so the 22 table casts and the three reader casts have nothing to cast from. Each member answers one question.

**`HgssSession`** (`Games/Hgss/`): `HgssPointerService`, `HgssFieldSystemStateReader`, `HgssOverworldReader`, and:

| Question | Replaces |
|---|---|
| The clock and Repel steps now | `HgssSession.ReadClockAndRepelAsync`, over the session's own `HgssFieldSystemStateReader`, for `HgssPlanEvent` and `HgssPrimoEggEvent` (T8b; T3's static on the reader, the cast of `bot.State`, is deleted). The HGSS half of the profile's `RateInputs` asks the bot's own reader through one cast of `bot.State` in the profile, so the roamer offset is learned once per launch and a wild decision stays at one chain read (below). The call that learns the offset reads the Repel steps with one more request, so the first call on any reader has them |
| Is the Repel message up, and close it | Not a session member: `HgssFieldScript.IsRepelMessage` and `CloseRepelMessageAsync` (moved from `RunEncounterEvent` in T4, then out of the navigator in #1243) stay statics that take the typed table, and the navigator passes `session.Addresses` where it passed its cast of `bot.Addresses` (T8). Moving them removes no cast and rewrites the tests' calls and the profile's two Repel delegates |
| The foe's count and block request | `PokemonStateReader.cs:179` and `HgssBattleOrchestratorEvent.cs:355`, one place |
| The trainer ID | `BotService.ReadTrainerIdAsync` (`uint?`, 4 bytes, null when the chain does not read, as at the title screen) and `HgssPrimoEggEvent.ReadTrainerIdAsync` (`ushort`, 2 bytes, throws). Same chain, different width and failure shape, so not copies. Proposed: one `uint?` read; Primo takes the low half and throws on null (open question 3) |
| Close a sign | Not a session member: `HgssFieldScript.CloseSignAsync`, like `IsSign`, `IsTrainerChallenge`, `WaitForFieldFreeOrSignAsync` and `PressThroughScriptAsync`, stays a static that takes the typed table (T8; out of the navigator in #1243) |
| Soft reset (macro, intro wait, continue, ready wait) | The shared part of `HgssPrimoEggEvent.SoftResetAsync` (`:210`) and `HgssStaticEncounterEvent.ResetAsync` (`:361`). Not copies: Static also waits for the summary to leave between the macro and the intro wait, takes its checks as a delegate and returns its stop as a string; Primo throws. Those stay with their callers (open question 4) |
| `GetPokemonBattleState` | `PokemonStateReader.GetPokemonBattleState`: its product callers are `HgssBattleOrchestratorEvent` (3) and `LevelUpFlow` (3), both HGSS; no profile member names it. `PokemonStateReaderTests` calls the overload that takes a memory client (2), so its subject moves too |

As built in T8 (#1138, first PR): `HgssSession(IBot bot)` holds the one `Table`, `Addresses` (the typed table), `FoeBlocks` and `GetPokemonBattleState` (an instance member over its bot, and the static that takes a memory client). `HgssNavigatorEvent` builds one at the top of its run and threads it down. In T9 (#1140) the battle event does the same and hands its session to `LevelUpFlow`, and Headbutt, Pickup, Togepi and the old starter take their table from `new HgssSession(bot).Addresses`. T9's second commit adds the static `ReadTrainerIdAsync(IMemoryClient, ct)` (`uint?`, 4 bytes, null when the chain does not read), the one trainer-ID read: `BotService`'s Headbutt start calls it, and Primo takes the low half and throws on null. Primo holds one session from its constructor and the plan one per run, so each asks the clock through one reader. T9's soft-reset PR splits the soft reset into two halves on the session, by open question 4's fallback: `SoftResetAsync(macro, ct)` (the macro and its end) and `ContinueFromIntroAsync(macro, logger, ct)` (the intro wait, the continue, its end and the ready wait, returning the intro's stop). Primo calls both and throws the stop; Static waits for the summary to leave between them and returns the stop. T8's second PR adds the session's own `HgssFieldSystemStateReader` and `ReadClockAndRepelAsync`, asked by `HgssPlanEvent` and `HgssPrimoEggEvent`; the other readers, the trainer ID and the soft reset come with their callers in T9 and T18. In T18 (#1149) `BotService`'s Headbutt start asks the profile's `ReadTrainerId`, which `HgssProfile` fills with `HgssSession.ReadTrainerIdAsync`, so `BotService` no longer names `HgssSession`. In T14b (#1190) each half checks its own macro: `SoftResetAsync(macro, beforeIntro, ct)` runs Static's summary wait when one is given, then the intro wait, and returns the intro's stop; `ContinueAsync(macro, logger, ct)` is the continue checked by the ready wait. The order is unchanged.

**`RsSession`** (`Games/Rs/`): `RsPointerService`, `RsStateReader`, `RsOverworldReader`, and:

| Question | Replaces |
|---|---|
| The Repel step count | the RS half of `RateInputs`, `OrchestratorEvent.cs:425, 427` |
| The Repel message: is it up, and close it | `ReadRsScriptAsync`, `IsRsRepelMessage`, `CloseRsRepelMessageAsync` in `RsNavigatorEvent` (moved from `RunEncounterEvent` in T4), and its one recursive pattern on `bot.Addresses` |
| The script state | `RsNavigatorEvent.cs:134`, `((RsOverworldReader)bot.Overworld).ReadScriptStateAsync` |
| The player's object ID | `BotService.cs:1022`, `bot.Overworld is RsOverworldReader rs` |

As built in T10 (#1141): `RsSession(IBot bot)` has two members, `Addresses` (`RsPointerService.For(bot.GameCode)`) and `ReadScriptStateAsync` (over a new `RsOverworldReader` on the bot). The other three rows stay where they are, since moving them removes no cast: the Repel step count stays the profile's `RateInputs` over its own table (T3), the Repel message stays `RsNavigatorEvent` statics given `session.Addresses` (T4), and the player's object ID stays in `BotService` for T18's `WildStartRefusal`. The navigator builds a session per method from `state.Bot`, and `CloseRepelMessageAsync` builds one from its bot argument. The battle event, the Pickup visit, the starter steps (in their constructor and in `WaitForIntroAsync`) and Wishmaker (per bot it launches) take their table from `new RsSession(bot).Addresses`. T18 (#1149) adds `ReadPlayerObjectIdAsync` (over a new `RsOverworldReader` on the bot, as `ReadScriptStateAsync`), and `RsProfile` fills `WildStartRefusal` with it and the sentence, now `RsProfile.NotTheFirstObject`; the cast in `BotService` goes.

**DPPt: none.** `DpptStarterHuntSteps` and `DpptNewGame` take `DpptPointerService` from the profile's closure (`DpptProfile.cs:35`), and nothing in DPPt casts outside the profile.

### How a flavor event receives its session

Two options. The recommendation is option 1; the decision is the owner's (open question 1).

**Option 1 (recommended): the flavor builds its session from the bot.** `new HgssSession(bot)` or `new RsSession(bot)` is written where the event is built today, so nothing about who builds events changes:

- `new` in `BotService`: Wishmaker (`:248`, which launches its own bot and builds the session there), plan (`:404`), Togepi (`:658`), Primo (`:682`), static (`:775`).
- Profile factories: the Pickup visit (`HgssProfile.cs:58`, `RsProfile.cs:77`), the starter steps (`RsProfile.cs:80`), and the Headbutt part after T6.
- Events building events: `HgssPlanEvent.cs:43` builds `HgssPrimoEggEvent`, which builds `HgssNavigatorEvent` (`:58`); `MultiShinyHunterEvent.cs:52` (on `df618568`) builds `HgssCreateSaveEvent`; `HgssShinyStarterEventFactory` builds the older starter event.
- The four events built with no bot (`HgssBattleOrchestratorEvent` and `HgssNavigatorEvent` from DI, `RsBattleEvent` and `RsNavigatorEvent` from the profile's factory) build the session from `state.Bot` at the top of the run, where they read it today.

The typed table: HGSS's one table is `HgssSession.Table`, and the profile reads it from there (T8). The session using `HgssProfile.Table` would add the type cycle `HgssProfile -> HgssNavigatorEvent -> HgssSession -> HgssProfile`, through the profile's two Repel delegates. RS uses `RsPointerService.For(bot.GameCode)`, which is why `IBot` gains `GameCode`; `FakeBot`'s null gives the `Shared` table, as `FakeBot.Addresses` gives today.

The session builds its own typed readers over the bot's memory, which is a second reader instance per bot. That would be harmful if a reader cached something a hunt changes, since the two instances could then disagree. None does today: the one cache in the four readers is `HgssFieldSystemStateReader.roamerSectionOffset`, the roamer section's offset past the sections' start, which the reader's own comment says is an offset because the save data moves across a soft reset. It is learned on the instance. Since T8b the call that learns it also reads the Repel steps, with one more request, so a new session's reader loses nothing but that request. The wild decision still asks the bot's own reader (`bot.State`), through one cast in `HgssProfile`, because a session per decision would read the 672-byte section table again before every encounter; the plan and Primo's egg hunt, which ask rarely, use the session.

Cost of the profiles' six casts: they stay. `GameProfile.CreateOverworldReader` and `CreateStateReader` take an `IPointerService`, and typing them per flavor is a type parameter, which M2 names as the cost at which they stay. M2's target reads "0 outside the three profile files, 6 inside"; since T8b it is 7 inside, the seventh `HgssProfile`'s `RateInputs` casting `bot.State` to `HgssFieldSystemStateReader` (above). Three of the six (`HgssProfile.cs:47`, `:51`, `DpptProfile.cs:32`) could close over the typed table already in scope instead of casting; the spec says not to, because the delegate would then ignore its argument and RS cannot follow.

**Option 2: the session is the bot.** `HgssBot`, `RsBot` and `DpptBot` derive from `Bot` (three implementations, so rule 2 holds). The profile's `Addresses` and its two reader factories become one `CreateBot` delegate, each subclass builds its readers from its typed table, and the six casts go. The cost:

- The per-bot factories on `GameProfile` take `IBot` and would cast. Seven move off the profile onto the subclasses as overrides: battle, navigator, Pickup visit, save, starter steps, wait for intro, training refusal.
- `BotService`'s `new Hgss…Event(bot)` would cast (`BotControl/` is shared code for the measure), so T8 to T10 wait on T18.
- `FakeBot` cannot be an `HgssBot`, so flavor-event tests need a fake command client and launcher: a mock per interface, against rule 13.

Option 2 moves the composition off the profile to reach a zero, which M2 rules out ("The profile composes; it is not bent to reach a zero").

### Questions shared code asks the profile

New delegates on `GameProfile`, along axis 1, where R11's message says they go:

| Delegate | Flavors | Replaces | Task |
|---|---|---|---|
| `RateInputs` | HGSS, RS | `OrchestratorEvent.cs:420, 422, 425` and the read at `:427` | T3 |
| `IsRepelMessage` (is it up, over one snapshot; the seek's `stopAt`) | HGSS; DP and Pt, where it means the poison message (#1554) | `RunEncounterEvent.cs:58`; null on RS, whose snapshot cannot show the message | T4 |
| `CloseRepelMessage` (is the snapshot the seek stopped on the message; close it) | HGSS, RS; DP and Pt, where it closes the poison message only and a Repel message still ends in the seek's stop (#1554) | `RunEncounterEvent.cs:105`, its four statics, its two raw presses (`:142`, `:178`) and its read (`:153`) | T4 |
| `WildStartRefusal` | RS | `BotService.cs:1022` | T6 or T18 |
| `CreateHeadbuttEncounter` | HGSS | the `new` at `OrchestratorEvent.cs:168`, beside the battle, navigator and Pickup slots | T6 |
| `ReadTrainerId` | HGSS | `HgssSession.ReadTrainerIdAsync` in `BotService`'s Headbutt tree code | T18 |

`WildStartRefusal`, `CreateHeadbuttEncounter` and `ReadTrainerId` have one implementation each; they are profile slots on the flavor axis (rule 3), as `TrainingRefusal` is.

`BotService.cs:230` (`is WishmakerJirachiEvent`) and `:1376` (`is HgssPlanEvent`) are slot control's type tests; T18 and feature doc open question 7 own them.

### How `FakeBot` and `FakeMemoryClient` stand in

- `FakeBot` stays the `IBot` fake. It gains `GameCode`, null unless a test sets it (`init`): the two test helpers that put a per-game RS table on the bot set the code they use. The `GameStateWait` operations take the bot, so they run the same code over `FakeBot` as over `Bot`: `Pressed` is the send, `RunRepeatMacro` records `"RP:"` (the seek's and the repeat-until's), `ClearMacro` records `"clear"` and then runs `Cleared`, and `MacroDone` is the macro end. Tests assert on `Pressed` and `Macros`.
- Flavor-event tests build `new HgssSession(fakeBot)` or `new RsSession(fakeBot)`.
- `FakeMemoryClient` stays the reader tests' memory. In T18 (#1149) its `PlacedBytes` becomes internal and `FakeBot.Memory` settable, so `RsWildEncounterStartTests` reads the object ID the profile's `WildStartRefusal` asks the bot for from the memory it places.
- `HgssEasyChatInput` takes `(IMemoryClient, IBot, …)` (`HgssPrimoEggEvent` passes the bot twice) and presses through `TryPressUntilAsync(bot, …)` (T14b). The private `FakeEasyChatApp` in `HgssEasyChatInputTests.cs` implements `IMemoryClient` only; its `Press(string)` is the test's `FakeBot.Pressed`. No new fake.

### Downcast inventory

The measure (`Measures_ArePrinted`) printed 47 sites on `f0f094da`, 10 in shared code. The 47th was `Games/Rs/RsNavigatorEvent.cs:207`, `lockedFrom is not { } from`, where `lockedFrom` is a `WalkRead?`: `IsFlavorType` read `Nullable<T>`'s definition, which is not in a flavor file, and the pattern narrows to `WalkRead`, a record struct in `RsNavigatorEvent.cs`, which is. A null check on a nullable struct is not a downcast, so T0 made the measure unwrap `Nullable<T>` before the flavor test (ruling 1), with a test case. The count is 46: 10 in shared code, 36 in flavor files.

| # | Question | Sites (source type to target) | Replaced by | Task |
|---|---|---|---|---|
| D-a | Rate inputs now: clock and Repel | `OrchestratorEvent.cs:420` `IPointerService` to `HgssPointerService` (is), `:422` `IGameStateReader` to `HgssFieldSystemStateReader`, `:425` `IPointerService` to `RsPointerService` (is) | profile `RateInputs` | T3 |
| D-b | The clock alone | `HgssPlanEvent.cs:191`, `HgssPrimoEggEvent.cs:409`, `IGameStateReader` to `HgssFieldSystemStateReader` | `HgssSession` | T3 |
| D-c | Is the Repel message up, and close it | `RunEncounterEvent.cs:58` (as), `:105` (recursive pattern), `IPointerService` to `Hgss`/`RsPointerService`; the navigator's arguments to the statics, `HgssNavigatorEvent.cs:410, 457, 539, 608` | profile `RepelMessage`; `HgssSession.Addresses` for the navigator's arguments | T4, T8 |
| D-d | Where the foe's block is | `PokemonStateReader.cs:179`, `HgssBattleOrchestratorEvent.cs:355`, `IPointerService` to `HgssPointerService` | `HgssSession.FoeBlocks`; `GetPokemonBattleState` moves to HGSS, then to `HgssSession` | T5, T8 |
| D-e | Slot control and refusals in `BotService` | `:591` `IPointerService` to `HgssPointerService` (trainer ID), `:1022` `IOverworldReader` to `RsOverworldReader` (object ID), `:230` `IBotEvent` to `WishmakerJirachiEvent`, `:1376` `IBotEvent` to `HgssPlanEvent` (recursive) | `:591` `HgssSession`'s trainer ID from the Headbutt start; `:1022` profile `WildStartRefusal`; `:230`, `:1376` open question 7 | T6, T18 |
| D-f | The event's own table, in an event handed a general bot | `HgssNavigatorEvent.cs:164, 418, 462, 538, 550, 603, 606, 649`; `HgssHeadbuttEncounterEvent.cs:31`; `HgssPickupTakeEvent.cs:33`; `HgssPrimoEggEvent.cs:51`; `HgssStaticEncounterEvent.cs:130`; `HgssTogepiEggEvent.cs:46`; `ShinyStarterEvent.cs:37`; `RsBattleEvent.cs:90`; `RsNavigatorEvent.cs:119, 253`; `RsPickupTakeEvent.cs:48`; `RsStarterHuntSteps.cs:28, 69`; `WishmakerJirachiEvent.cs:156, 399`; all `IPointerService` to `Hgss`/`RsPointerService` | the session, from where the event is built | T8, T9, T10 |
| D-g | RS script state | `RsNavigatorEvent.cs:134` `IOverworldReader` to `RsOverworldReader` | `RsSession` | T10 |
| D-h | A profile building its own readers from its own table | `HgssProfile.cs:47, 51`; `RsProfile.cs:49, 51`; `RsProfile.cs:72` (training refusal, recursive pattern); `DpptProfile.cs:32` | stay (option 1) | none |

Counts: shared, D-a 3 + D-c 2 + D-d 1 + D-e 4 = 10. Flavor files, D-b 2 + D-c 4 + D-d 1 + D-f 22 + D-g 1 + D-h 6 = 36. Total 46.

### Raw-press inventory

On `fc4f0a81`, with T14b done, R2 counted 33 calls in 9 files. On `df618568`, with Phase 7's four hunts checked, it counted 8 in 5, and 10 in 6 since #1513 (`Scripts/warning-baseline.json`, whose note names each one). It is a ratchet at its low: every call left is forwarding, the declared list, or `W.60`, and `ci-local` fails on any rise. On `f0f094da` it was 69 calls in 23 files; each of those files, and `HgssSession.cs` since T9, is a row below, with the operation its sites now go through. Kinds, in the shape of M3:

- **gated**: a per-press gate where the game waits on a menu or a message, through `TryPressUntilAsync(bot, …)` or `PressUntilAsync(bot, …)` (T11's resend rule).
- **macro, then check**: a whole macro, then a wait on the byte that shows it landed, through `PressThenAsync` with its existing check, or `PressThenUntilAsync` where the check is a snapshot wait; no behaviour change.
- **walk**: a route macro raced against a stop, through `WalkAsync`.
- **gets a check**: a macro that was followed by the next input with no check between. T13 added one at three sites, on a byte read on the emulator first (rule 16).
- **forwarding**: inside `Bot`, or under the operations in `GameStateWait`.
- **named site**: `W.60` after a warp, a frame wait with no key, so there is no byte to check (#1190 Q2).

| File (R2 on `f0f094da` → `fc4f0a81`) | Sites on `fc4f0a81`: kind, operation | Task |
|---|---|---|
| `BotControl/BotService.cs` (1 → 0) | `:106` `ContinueGame` after launch: macro, then check, `PressThenAsync` (`Overworld.WaitForReadyAsync`, which runs when the profile has a state reader; all three do) | T13 names it, T14b |
| `BotEvents/WildEncounter/RunEncounterEvent.cs` (2 → 0) | The two Repel A presses moved with the code in T4: HGSS to `HgssFieldScript.cs:104`, RS to `RsNavigatorEvent.cs:445`. `:91` the seek: `SeekAsync` (`RunRepeatMacro`, not counted by R2 before T14b) | T4, T11, T14b |
| `Games/Bot.cs` (4 → 2) | `:191` `RunMacroString`, `:196` `RunRepeatMacro`: forwarding. `Hold`, `HoldFrames` and `Tap` are deleted | T14b |
| `Games/GameStateWait.cs` (1 → 2) | After #1234's deletion: `:186` `RunRepeatMacro`, in the private method under `SeekAsync` and `RepeatUntilAsync`; `:205` `RunMacroString`, in the private `SendAsync` under every other operation: forwarding. `PressAsync` is private since T12. The key rose by one in T14b, when `RunRepeatMacro` was banned | T12, T14b |
| `Games/Dppt/DpptBattleEvent.cs` (not there yet; 2 since #1513) | `:84` and `:130` `MashB`: repeat until, `RepeatUntilAsync`; `:290` the touch on RUN: gated, `TryPressUntilAsync(bot, …)`, 2 sends; with training, `:231` FIGHT, `:234` the move and `:272` Flee: gated, `PressConfirmedAsync`; `:226` the switch: macro, then check, `PressThenAsync` (the turn's end, then the active personality value) | #1513, #1552 |
| `Games/Dppt/DpptFieldScript.cs` (new in #1553) | `:32` A at the nurse's and the poison message's prompts: gated, `PressUntilAsync(bot, …)`, 2 sends | #1553 |
| `Games/Dppt/DpptLevelUp.cs` (new in #1551) | `:53` the prompts of a level-up and an evolution, `:113` Down and `:116` A on the evolution's forget list: gated, `PressConfirmedAsync`; `:102` the battle's forget pair: macro, then check, `PressThenUntilAsync` (the list closing) | #1551 |
| `Games/Dppt/DpptNavigatorEvent.cs` (the heal new in #1553) | `:124` the turn to the nurse: gated, `TryPressUntilAsync(bot, …)`, 2 sends; `:131` A at the nurse: gated, `PressUntilAsync(bot, …)`, 2 sends; `:183` the route: walk, `WalkAsync` | #1553 |
| `Games/Dppt/DpptNewGame.cs` (3 → 0) | `:126` `RivalToBedroom` (free on the bedroom map) and `:215` `MacroAsync`: macro, then check, `PressThenAsync`; `:221`: gated, `TryPressUntilAsync(bot, …)`, 2 sends | T11, T13 names them, T14b |
| `Games/Dppt/DpptStarterHuntSteps.cs` (8 → 0) | Macro, then check, `PressThenAsync`: `:95` `NewGameTitle` (the intro on top), `:208` `FirstSave` (free to move), `:280` continue (free on the anchor tile; a miss soft resets and continues again), `:315` the starter presses (the battle opens), `:358` soft reset (the party chain fails twice), `:414` `SaveConfirmMacro` (free to move). `:176` `NewGameWalk`: walk, `WalkAsync` (free on the anchor tile). `:235`: gated, `TryPressUntilAsync(bot, …)` | T11, T13 names them, T14b |
| `Games/Hgss/HgssBattleOrchestratorEvent.cs` (2 → 2) | `:141` Flee and `:362` the B: repeat until, `RepeatUntilAsync`; `:253` Fight and `:255` the move: gated, `PressUntilAsync(bot, …)`; `:274` the switch: macro, then check, `PressThenAsync` (`WaitForSwitchAsync` on the active PID) | T11, T13 names it, T14b |
| `Games/Hgss/HgssCreateSaveEvent.cs` (1 → 1; 0 since #1229) | On `df618568`: `:38` the intro wait before any input; `:42` `CreateNewSave`: macro, then check, `PressThenAsync` (`WaitForSavedAsync`: the field free, save counter 1 and last good sector 1, otherwise a stop naming the last read) | T14b, #1229 |
| `Games/Hgss/HgssEasyChatInput.cs` (1 → 0) | `:145`: gated, `TryPressUntilAsync(bot, …)`. It takes `(IMemoryClient, IBot, …)` | T11, T14b |
| `Games/Hgss/HgssEggHatch.cs` (1 → 0) | `:38` the pacing: `SeekAsync` (not counted by R2 before T14b); `:127`: gated, `TryPressUntilAsync(bot, …)` | T11, T14b |
| `Games/Hgss/HgssHeadbuttEncounterEvent.cs` (1 → 0) | `:58` the A: gated, `TryPressUntilAsync(bot, …)`; `:69` the B: `PressUntilAsync(bot, …)`, on the repeat-until list; the script through `PressThroughScriptAsync(bot, …)`; `:148` the return walk: `WalkAsync` | T11, T13, T14b |
| `Games/Hgss/HgssNavigatorEvent.cs` (2 → 1; 0 since #1243, its sites in `HgssPokemonCenter.cs`, `HgssFieldScript.cs` and `HgssSegmentWalk.cs`, which holds the 1) | Gated, `PressUntilAsync(bot, …)`: in `HgssPokemonCenter.cs`, `:35` the nurse; in `HgssFieldScript.cs`, `:104` the Repel A, `:136` the sign's B (`CloseSignAsync`), and in `PressThroughScriptAsync` `:59` the Yes and `:68` the box. Gated since T13, `HgssFieldScript.cs:78`, the third branch of `PressThroughScriptAsync`, which takes the wait-button natives, and `MenuChoiceNative` once `yesGiven` is set. It sends one press through `PressUntilAsync` (A before the Yes, B after, `MenuWait` + B at the menu) and expects the native to leave the value it held; it is sent again after `ScriptPressConfirm` (1 s) only while the native still holds, at most `ScriptPressAttempts` (3) sends, then `GameStateTimeoutException("{waitingFor} button")`. The log line gives the presses each wait took. Readings (press-readings.md): `WaitButton` (`0x02041075`) leaves in 1 frame, 15 of 15; the menu after `W.5;T.A` or `W.5;T.B` in 21 frames, 15 of 15, the B after the Yes not staged but the same native and byte. `WaitButtonOrDelay` and `WaitButtonOrDpad` are decomp only, never observed: named exceptions, given the same check. In `HgssSegmentWalk.cs`, `:25` the segment macro raced against battle, poison and stall: walk, `WalkAsync`. `:171` `W.60` at the end of `WaitForWarpAsync`: the named site, `RunMacroString` and `WaitForMacroAsync` | T11, T13, T14b, #1243 |
| `Games/Hgss/HgssPickupTakeEvent.cs` (1 → 0) | `:50`, `:53`, `:85`, `:88`, `:90`, `:93`, `:98`: macro, then check, `PressThenUntilAsync` (every touch or key is followed by a wait on the party menu's state) | T13 names it, T14b |
| `Games/Hgss/HgssPrimoEggEvent.cs` (1 → 0) | `:152` the start: gated, `PressUntilAsync(bot, …)`; the script through `PressThroughScriptAsync(bot, …)`; the soft reset and continue through `HgssSession` | T11, T14b |
| `Games/Hgss/HgssSession.cs` (2 after T9 → 0) | `:29` `SoftResetAsync`: macro, then check, `PressThenAsync`, checked by Static's summary wait when one is given and then the intro wait; `:39` `ContinueAsync`: `PressThenAsync`, checked by `WaitForReadyAsync` | T9, T14b |
| `Games/Hgss/HgssStaticEncounterEvent.cs` (3 → 0) | The script through `PressThroughScriptAsync(bot, …)`; single presses each followed by a wait, `PressThenUntilAsync`: `:377`, `:407`, `:421`, `:438`, `:441`, `:444`, `:493`, `:495`, `:497`; `:318` `WalkToAnchorAsync` (until the anchor tile) and `:338` `WalkAsync` (raced against the script start): walk, `WalkAsync`, cleared and then waited out | T11, T13, T14b |
| `Games/Hgss/HgssStaticStart.cs` (1 → 0) | `:91` the turn: gated, `TryPressUntilAsync(bot, …)`, with the free-field wait as `ready` before each send; `SaveAsync` `:132`, `:141`, `:151`, `:164`: macro, then check, `PressThenAsync` with the wait that follows each | T11, T13 names them, T14b |
| `Games/Hgss/HgssTogepiEggEvent.cs` (7 → 7; 0 since #1232) | On `df618568`: the walk, turn and save to the start tile through `HgssStaticStart.RunAsync` (`:190`); `:203` `ReceiveTogepiEgg`: macro, then check, `PressThenAsync` (a free field and a new egg of the species past the party count read before the macro); `:242`, `:246` the soft reset and continue through `HgssSession`; the shiny's save through `HgssPrimoEggEvent.SaveShinyAsync` | T14b, #1232 |
| `Games/Hgss/LevelUpFlow.cs` (1 → 0) | `:315`, `:324`, `:347`, `:369`: gated, `PressUntilAsync(bot, …)` | T11, T14b |
| `Games/Hgss/ShinyStarterEvent.cs` (5 → 5; 0 since #1230) | On `df618568`: macro, then check, `PressThenAsync`: `:65` `SelectStarterFull` (`WaitForStarterScreenAsync`), `:105` `SoftReset` (the intro wait), `:229` `TakeStarter` (the field free, party 1, slot 1 the shiny's PID); `:221` `T.Left` or `T.Right` to the shiny's ball: gated, `TryPressUntilAsync(bot, …)` on the starter cursor, sent again only while the cursor still reads where `SelectStarterFull` leaves it; `:155`, `:237` the save through `HgssStaticStart.SaveAsync` | T14b, #1230 |
| `Games/Rs/RsNavigatorEvent.cs` (2 → 0) | `:200` the walk macro with the lock hand-off: walk, `WalkAsync`; `:310` the nurse press and `:445` the Repel A: macro, then check, `PressThenAsync` (`TryUntilAsync(p.Confirmed)`; lock 0) | T13, T14b |
| `Games/Rs/RsStartMenuService.cs` (3 → 0) | Macro, then check, `PressThenAsync`: `:82` Start (`WaitForStartMenuAsync`), `:91` save confirm (the caller's save-file check, which `SaveViaStartMenuAsync` takes), `:107` the cursor step (the cursor read, re-read before each step) | T11, T13 names them, T14b |
| `Games/Rs/RsStarterHuntSteps.cs` (2 → 1) | `:271` `MashB`: repeat until, `RepeatUntilAsync`. Macro, then check, `PressThenAsync`: `:36` `CreateSaveMacro` (`Gen3SaveFile.TryUntilSavedAsync`), `:52` continue, `:65` starter and `:179` soft reset; `RunMacro` is deleted. The soft reset is macro, then check (the intro). Since T13 continue and starter are macro, then check, in one loop of `TakeStarterAsync` with one bound of three soft resets per take. Both checks poll one chain read of callback 2 (4 bytes), the field lock `0x030006A4` (1) and `PlayerPosition` `0x02025734` (6: x, y, map group and number) until it matches or is `FieldStale` (10 s) unchanged; a failed read is a failed poll. After the continue it waits for `OverworldCallback2`, lock 0 and map 0.16 at (7, 15). On a miss it reads the party count (`gPlayerPartyCount`, `0x03004350`): 0 soft resets and continues again; any other count, no read, or a miss after the third reset stops, naming the last read, the count and the game code, and nothing is reset. After the starter macro it waits for `BattleMainCallback2` (`0x0800F809`). A miss logs and reads the count: only 0 soft resets and starts again from the continue (a miss after the third reset stops); any other count, or no read, goes on to `MashB` and the caller's starter read. Between the starter macro and the return only cancellation throws. Readings (press-readings.md, Sapphire, 13 of 13): the continue's three values, and at the end of the starter macro `BattleMainCallback2` with party count 1. Ruby's `OverworldCallback2` (`0x080543C5`) was not read, and the value is null outside AXPE and AXVE, so on another ROM the continue never matches and the hunt stops after three resets. Count 0 has no emulator reading: it is from the decomp only (`gPlayerPartyCount` at `0x03004350`). A wrong value fails safe: no reset, so a stop after the continue and the starter read after the starter macro. By the macro files' own notes the checks cost no variance: `continue_game_with_random.yaml` says the starter's PID "is a function of how many frames elapse before the save loads", and each `select_starter_*.yaml` says its leading wait "is idle time in front of the bag and does not affect the starter's PID" | T13, T14b |
| `Games/Rs/WishmakerJirachiEvent.cs` (12 → 12; 0 since #1233) | On `df618568`: `:214` continue: macro, then check, `PressThenAsync` (callback 2 `CB2_Overworld` with lock 0); `:242` the start menu onto SAVE through `RsStartMenuService.OpenOnAsync`, then `:243` the save macro, `PressThenAsync` (the save-file poll); on the result side `:364` the start menu onto POKéMON through `OpenOnAsync`, then each A and Down through `PressConfirmedAsync` (`:353`) on the party list and the Pokémon menu, and the summary by a wait on callback 2 and the fade | T14b, #1233 |

The total on `fc4f0a81` was 33: forwarding 4 (`Bot.cs` 2, `GameStateWait.cs` 2), stable macro 25, repeat until 3, and `W.60` 1. On `df618568`, with the 25 checked in Phase 7, it is 8: forwarding 4, repeat until 3, and `W.60` 1. Since #1513 it is 10 in 6 files: forwarding 4, repeat until 5, and `W.60` 1. No file outside `Games/` and `Emulators/` sends a raw press, so the measure's 2 is 0.

The three sites that got a check in T13 are the third branch of the script presser (`HgssFieldScript.cs:78`) and the RS continue and starter macro (`RsStarterHuntSteps.cs:52` and `:65`). Each has its byte in press-readings.md and what a failed check does in its row above. Every other macro without a check is on the declared list, apart from `W.60`, which presses no key.

**The four `RsBattleEvent` presses** call `GameStateWait.PressAsync` and so are not R2 sites of their own: `:245` `BattleAdvance`, `:381` `BattleCursorToRun`, `:400` the missing steps, `:413` the A on RUN (`BattleRun` since #1374). The bytes their macro files name are in the feature doc's table; gating them is T12.

### `RunRepeatMacro` and `RunMacros`

Raw presses by the plan session's ruling. Banned under R2 since T14b, on `IBot`, `Bot`, `ICommandClient` and `BizHawkCommandClient`; `RunRepeatMacro` is called only in `Bot.cs` (forwarding) and in the private method under `SeekAsync` and `RepeatUntilAsync`. Lines are on `fc4f0a81`.

| Site | Repeats | Now |
|---|---|---|
| `RunEncounterEvent.cs:91` | the run-line macro until a battle or a stop | `SeekAsync` |
| `SpinEncounterEvent.cs:75` | the spin macro until a battle | `SeekAsync` |
| `HgssEggHatch.cs:38` | the pacing macro until script 2021 or a stale step counter (used by Primo and Togepi) | `SeekAsync` |
| `HgssBattleOrchestratorEvent.cs:141` | `W.10;S.Run.3` until the screen leaves the battle menu | `RepeatUntilAsync`, declared |
| `HgssBattleOrchestratorEvent.cs:362` | `T.B;W.5` until the battle menu | `RepeatUntilAsync`, declared |
| `RsStarterHuntSteps.cs:271` | `MashB` until the starter is out | `RepeatUntilAsync`, declared |
| `DpptBattleEvent.cs:84` (#1513) | Diamond, Pearl and Platinum's `MashB` until the battle menu | `RepeatUntilAsync`, declared |
| `DpptBattleEvent.cs:130` (#1513) | the same after a taken touch on RUN in a hunt without training, until the free field or the battle menu | `RepeatUntilAsync`, declared |

`RunMacros` had no product caller. T14b deleted it and `MacroStruct` from `ICommandClient` and `BizHawkCommandClient`, with `Bot`'s forwarder and `FakeBot`'s member; `FakeEasyChatApp` no longer implements `ICommandClient` (rule 7).

### Raw memory reads outside `Games/` and `Emulators/`

Calls of an `IMemoryClient` method by name, on `f0f094da`: 8 in 4 files, unchanged from the Phase 4 tip.

| Site | What it reads | Removed by |
|---|---|---|
| `BotControl/BotService.cs:607` | The HGSS trainer ID chain, for the Headbutt tree | T18 (`HgssSession`'s trainer ID) |
| `BotEvents/WildEncounter/OrchestratorEvent.cs:427` | RS Repel steps, for the rate inputs | T3 |
| `BotEvents/WildEncounter/RunEncounterEvent.cs:153` | The RS lock byte and script context, for the Repel message | T4 |
| `BotEvents/StarterHunt/StarterHuntEvent.cs:220, 297, 298, 302, 303` | The anchor, for launch-ready; the party count and head, for the log | T10b: the anchor is `IStarterHuntSteps.ProbeMemoryAsync`; the party is `PokemonStateReader.DescribePartyMemoryAsync(bot)`, asked as `GetPartyState(bot)` is |

## Migration order

As the feature doc orders the tasks:

1. T3 to T6 (S2, U9): `RateInputs`, `RepelMessage`, the foe block, the Headbutt part through the profile. The R11 lines go; T7 makes R10, R11 and R19 errors.
2. T8 to T10 (S1, S3): `HgssSession` with the navigator first, then the other HGSS events, then `RsSession`, `GameCode` and the RS events. T10b: `StarterHuntEvent`'s reads.
3. T11 (S5): `PressUntilAsync` with the one resend rule, each call with its evidence row. Moving its calls onto the bot is T14b: the `IBot` forms on `GameStateWait`.
4. T12: the four `RsBattleEvent` presses gated; `PressAsync` private.
5. T13 (S4, S6): `WalkAsync`, `SeekAsync`, `RepeatUntilAsync`, `RunStableMacroAsync`; the last two R2-banned as they are added, per-file counts as their allowed sites, the plan showing the R2 sum does not rise (or the task goes to the plan session); the macro-then-check sites named; the three sites that get a check, each with what a failed check does.
6. T14 (S4): `ICommandClient` off `IBot`; `RunRepeatMacro` and `RunMacros` banned, `RunMacros` deleted; R2 an error with the two lists' per-file counts as its allowed sites, or a ratchet at its low with the remaining sites named; the memory-read ban. Done: the memory-read ban in T14a; the rest in T14b (#1190), with the operations, `RepeatUntilAsync` and `RunStableMacroAsync` moved from T13, and R2 a ratchet at 33 calls in 9 files, `W.60` the one site off the lists.

## Test cases

- T0: `Downcast_FromNullableFlavorStruct_IsNotCounted` (a shared `S? x; x is { } s` over a `Games/Hgss/` record struct counts 0); `Downcast_ToFlavorType_IsCountedOnlyInSharedCode` asserts the printed sites.
- `PressUntilAsync`, single press: a read that still shows the before-value past the window sends once more; a read that shows anything else sends no second press.
- `PressUntilAsync`, whole macro: one send whatever the read shows; a check that fails ends in a stale-timeout naming the last read, and the caller's reset or stop follows.
- `RepeatUntilAsync` and `SeekAsync`: `FakeBot.Macros` holds `"RP:"` then `"clear"`; the clear runs on a timeout and on cancellation.
- Each session question: one test over `FakeMemoryClient` with the bytes the research doc names, as the readers' tests do today.
- Each task keeps the existing tests of the code it moves green; a moved test keeps its asserts.

## Rollout

The feature doc's QA section: one tip pass, the checkpoint after T10 on the owner's word, and the emulator readings before T11, T12 and T13's plans. This spec adds nothing to it.

## Risks

- A wrong "harmless" claim on a repeat-until row lands a press the game acts on. What B does at the HGSS battle menu and at the RS action menu is not measured; the owner chose no emulator research. The rows rest on what the code shows: every next HGSS input there is an absolute touch, and the RS hunt sends nothing more at that menu.
- The R2 per-file baseline cannot see a macro swapped inside a file on a declared list; that is the reviewer's check.
- Line numbers drift as T3 onward land. Each task restates its rows from its own tip.
- The second reader instance per bot becomes harmful the day a reader caches something a hunt changes; the reader that adds such a cache says so in its plan.
- Banning `RunRepeatMacro` before T14b would raise the R2 count; its ban waited for T14b, as ruled. It raised one key, `GameStateWait.cs` from 1 to 2, while the total fell to 33.

## Open questions

Put to the owner, each with the recommendation. Closed: asked by the plan session to approve the design and the rule 16 text, he answered "Yes on rule 16" and then "Yes to both" (2026-12-15), so each stands as recommended.

1. **How a flavor event receives its session.** Option 1 (the flavor builds its session from the bot; the six profile casts stay) or option 2 (a bot subclass per flavor). Recommended: option 1.
2. **Where `RsSession` gets its table (agreed by the plan session and the orchestrator as recommended; open only if the owner objects).** `IBot.GameCode` with one caller, or one cast of `bot.Addresses` in each session's constructor (two casts in flavor files, so M2 would read "0 outside the profiles and the two sessions"). Recommended: `GameCode`.
3. **The trainer ID's shape (agreed as recommended, as 2).** One `uint?` read on `HgssSession`; the Headbutt start keeps the null as its refusal, Primo takes the low half and throws on null. Recommended: yes.
4. **HGSS soft reset (agreed as recommended, as 2).** One operation on `HgssSession` (macro, intro wait, continue, ready wait), returning a stop string that Primo throws. Static's summary wait sits between the macro and the intro wait; T9's planner shows whether the intro wait already proves what it proves (the intro cannot start while the summary is up), and if not, the operation is two halves with Static's wait between. Recommended: as stated.
5. **Repeat until and seek as two operations (agreed as recommended, as 2)** over one implementation, so the declared list stays three sites. Recommended: two.
6. **The stable-macro list and its evidence.** The four files above, whole, with his evidence: asked whether these hunts have run reliably, he answered "All macros are stable." (2026-12-15, relayed by the plan session). Recommended: accept the list; Wishmaker's existing read-backs stay.
7. **The two repeat-until rows** (`HgssBattleOrchestratorEvent.cs:370`, B onto the HGSS battle menu; `RsStarterHuntSteps.cs:180`, B at the RS action menu). What B does there is not measured. The code shows every next HGSS input at that menu is an absolute touch, and the RS hunt sends no later input at its menu (it soft resets or parks). Accept the rows on that, or name a site for a reading. Recommended: accept, as he ruled no research.
8. **Rule 16.** Section 2.19 of `docs/engineering-principles.md` is rewritten in this PR as it would read in force; the PR body has the old and new text and a proposed line for `AGENTS.md` rule 16, which is his to change. Recommended: approve.

## Rulings recorded

- Plan session, 2026-12-15 (issue #1114): the measure unwraps `Nullable<T>`, 47 as first printed and 46 after; Option 1 put as the recommendation, with each operation's callers by count; `WildStartRefusal` and `CreateHeadbuttEncounter` are profile slots on the flavor axis; the second reader instance's harm condition stated; `PressUntilAsync`'s one resend rule and the no-evidence exception.
- Orchestrator's source checks: `GetPokemonBattleState` is HGSS's; `RunMacros` has two test fakes; the trainer-ID reads and the HGSS soft resets are not copies, and this spec does not say "delete one".
- Owner, 2026-12-15, relayed by the plan session: the three repeat presses, "Declared 'repeat until'"; memory reads, "Analyzer error".
- Owner, 2026-12-15, on the three hunts with ungated presses: "A raw button press maybe be fine if ghe macro is good. A predetermined macro may be fine if its known stable."
- Owner, 2026-12-15, on rule 16: "I need to think on rule 16." Then: "This is why its more reliable to make solid macros as a primary. But i think yes we can enact rule 16 and work on reducing the numbers."
- Owner, 2026-12-15, restoring the press work: "Go pretty hard on this in phase 3 or at least some phase now or after". The shape (macros primary, the gate between macros, two declared lists) is the plan session's ruling from his words, not his own text.

## Changelog

- 2026-12-15: first draft (T0, #1114), on `f0f094da`, for the owner to read.
- 2026-12-15: orchestrator's review of PR 1120: the two lists' R2 ban in T13 and its per-file limit; a single press is resent on evidence, a whole macro is sent once; the `:237` branch also presses B at the Yes/No menu; the RS starter's two checks cite the macro files; the repeat-until rows rest on the next inputs, B itself not measured; open questions 2 to 5 agreed.
- 2026-12-15: the owner's word on the stable macros recorded as the list's evidence.
- 2026-12-15: approved by the owner; the open questions are closed as recommended.
- 2026-12-15: T3 (#1130): the clock and Repel question is answered by the bot's own reader, not `HgssSession`, because the roamer offset is learned per reader instance.
- 2026-12-15: T8a (#1138): `HgssSession` with the table, the foe blocks and the battle read; the one HGSS table moves from the profile to the session (a type cycle otherwise), and the navigator's table questions stay navigator statics given `session.Addresses`.
- 2026-12-15: T8b (#1138): the clock and Repel question is `HgssSession.ReadClockAndRepelAsync` for the plan and Primo, and the bot's own reader through a cast in `HgssProfile` for the wild decision, M2's seventh profile cast; the call that learns the roamer offset reads the Repel steps, so the first read on any reader has them.
- 2026-12-15: T18 (#1149) groups 1 and 2: the profile slots `WildStartRefusal` (RS, `RsSession.ReadPlayerObjectIdAsync`) and `ReadTrainerId` (HGSS, `HgssSession.ReadTrainerIdAsync`) replace `BotService`'s object-ID cast and its `HgssSession` call; `FakeBot.Memory` settable and `FakeMemoryClient.PlacedBytes` internal for the RS start test.
- 2026-12-17: T14b (#1190): the operations are `GameStateWait` statics over the bot, with `PressThenAsync` for a macro and the caller's own check; `WalkAsync` leaves the clear to each site; each site keeps its token; `ICommandClient` is off `IBot`; the inventory, the two lists and `RunRepeatMacro`'s sites restated on `fc4f0a81`, R2 a ratchet at 33 calls in 9 files.
- 2026-12-20: Phase 7 (#1234): the stable-macro list closed and `RunStableMacroAsync` deleted; its four files' rows, the operations' counts, the tokens and R2's total (8 calls in 5 files) restated on `df618568`.
- 2026-12-29: #1513: the fifth and sixth "repeat until" sites, B through the Diamond and Pearl battle's opening and after Run, by the owner's ruling ("Yes, both"): 5 `RepeatUntilAsync` calls in 3 files, R2's total 10 in 6.
- 2026-12-31: #1557 (epic #1548): training on Diamond, Pearl and Platinum: the two B sites' lines, the B after RUN in a hunt without training only, the presses of `DpptBattleEvent.cs`, `DpptLevelUp.cs`, `DpptFieldScript.cs` and `DpptNavigatorEvent.cs` in the inventory, the Repel slots that mean the poison message there. No new "repeat until" site, and R2's total did not move.
