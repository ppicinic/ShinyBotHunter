# Spec: Phone Stones (HeartGold): Leaf and Fire Stones from Gina's and Alan's calls

Status: Implemented, 2026-12-28 (epic #1408), on `feature/phone-stones`; not on `main` until the owner says so.
Last updated: 2026-12-28
Owner: Phil
Related: [research: the spike](../research/phone-stones.md) (the source for every address, press, timing and rate here), [HGSS state reader spec](hgss-state-reader.md) (the field, script and text-printer reads this reuses), [pickup mode spec](pickup-mode.md) (the start-menu visit this follows), [Cut on navigator walks](navigator-cut.md) (draft; this hunt needs it first), [QA automation](qa-automation.md), [feature workflow](feature-workflow.md)

## Summary

A new HGSS action, **Phone Stones**, on HeartGold and SoulSilver. The operator ticks which stones to hunt, Leaf, Fire or both, and says how many of each ticked one should be in the bag. A stone that is not ticked is not hunted. The bot walks to an anchor, stands there and waits for the phone to ring. When Gina or Alan calls it answers and plays the call, and only then reads whether a stone is waiting. If one is, it walks to that trainer, talks to them, takes the stone, saves the game, walks back to the anchor and waits again. When the bag holds the amount of every ticked stone it pings Discord and stops.

The game tries for a call once per 10 minutes of its clock and a try gives a stone 1.1 % of the time, so one stone takes about 15 hours with one giver registered. The hunt runs at normal speed. The launch form shows a rough estimate in hours, and says whether it is quicker to collect with one giver first or with both.

The spike ran the whole cycle on the game for both trainers: ring, answer, walk, talk, stone in the bag, walk back.

## Goals

- G1: the bag ends with the asked amount of each stone, counted in the bag, not as stones collected by this run.
- G2: every press is confirmed by the value it changes (the spike's tables); nothing is timed.
- G3: the walks obey the rules of the training walks: wild battles are fled, a trainer battle pauses the hunt with a Discord ping and Resume carries on, a shiny met on the way is alerted and kept as on any hunt.
- G4: the bot acts before it knows. Whether a stone is waiting is read only after the giver's call has played on screen, and the bag is counted only after the handover has shown the stone going in.
- G5: a stone in the bag is a stone on the save file, and a hunt that stops says so on Discord.
- G6: the operator sees a rough number of hours before starting, and which order of registering is quicker.

## Non-goals

- Registering a number. The operator has Gina's and Alan's numbers before the hunt; the hunt refuses a stone whose giver is not registered.
- Speeding the clock. Hunts act as a human would; no launch setting changes.
- Saves past the Radio Tower story event (Team Rocket's takeover in Goldenrod, after the seventh badge). From then on these trainers also call to ask for rematches, which lowers the stone rate (decompilation only). Start refuses such a save (FR-2).
- A full Items pocket. It has 165 slots; a stone handed over with no slot free is lost (decompilation only). The guide says to keep a slot free.
- Finding a stone that was already waiting when the hunt starts. It is found on that giver's next answered call (Gina's is then her reminder call).
- Collecting from other gift callers (Wade's berries, and the rest). Only items 85 and 82 from contacts 49 and 50. Their calls are answered (FR-4), nothing more.
- A step of a hunt plan. Not added to the plan's step actions.
- A save with Walt's number (contact 58). He is in the same call group and lives on Route 35, where he cannot call, so at the Route 35 anchor the group is never answered in full and the calls stop (decompilation only). The owner does not register him; the guide says so.
- Calling anyone. A stone only comes from a call the game makes.

## Requirements

| ID | Requirement | Priority | Acceptance |
|---|---|---|---|
| FR-1 | `EventRegistry` gains **Phone Stones**: optional `LeafStones`, `FireStones` (new `int?` fields on `NewEventArguments`). A field that is left out means that stone is not hunted; one that is sent is 1 to 99, and at least one must be sent. 0 is refused: it never stands for "not hunted". It has no milestone: wild Pokémon met on a walk are filed under the fixed name `Other`, as the HGSS starter hunt files its own under `1-1 Starters`. Rows are kept by name and game file, so every game file has its own `Other` with nothing created or chosen, and no list shows it; a follows-the-hunt card on the dashboard stays on the milestone it shows. It needs a new capability `HasPhoneStones`, true on HGSS (both versions). The start method is `HgssPhoneStonesEvent.StartPhoneStonesAsync` in `Games/Hgss/`. | Must | `EventRegistryTests`: an idle HGSS bot lists it; a bot of another flavor does not. |
| FR-2 | Start validates from RAM, as the Pickup start validates the party: the registered contacts and the two stones' counts in the Items pocket (save data `+0x654`, 165 slots of item and count). It refuses with one sentence each: a stone asked for whose giver is not registered ("Gina's number is not registered: she gives the Leaf Stones."; the same for Alan and Fire); every stone asked for already in the bag in its amount; a save past the Radio Tower ("Phone Stones runs before the Radio Tower is cleared: after it these trainers call for rematches instead.", flag 0xC6 of the flag array at save data `+0x10D4`, read 0 on the spike's save). The gift entries are not read at start. There is no milestone to check. | Must | Unit tests on the refusals over `FakeMemoryClient`. |
| FR-3 | The anchor: Route 35 (378, 261) when Fire Stones are still wanted, else Goldenrod (358, 382). The hunt walks there first, from wherever the player stands, and returns there after every trip. | Must | Unit test on the choice; QA walks to each. |
| FR-4 | Waiting: at the anchor with the field free, read the ring manager once a second (`[FS + 0x114]`: flags `+0x00`, caller `+0x02`). Every ring is answered (FR-5) but the friend's, Lyra (contact 4) or Ethan (3) for a female player, which is left to end by itself after 30 s: the game does not let the wanted giver ring again until every registered caller of the giver's group has been answered, and a pending story call (Elm, Oak, Mother, the Day-Care Man) rings before anyone else until it is answered. The wait for a ring has no stale-timeout: it ends in a ring, cancellation, an unreadable chain, or a field that is no longer free and stays so (a few story calls pick themselves up and start a script); the last two are stops naming what was read. | Must | Unit tests: a Gina ring is answered, and so are an Alan ring with only Leaf wanted, and an Elm ring; a Lyra ring is not; a field that stays busy stops. |
| FR-5 | Answering, each press at its gate and confirmed by the value in the research doc's table: X (the start-menu task appears); touch POKéGEAR `S.40.160` (the Pokégear app appears and the ring manager reads idle); A at each printer arrow (the printer's character changes or the printer goes); A at call state 2 (state 3); touch the close icon `S.232.180` at phone app state 1 (the state leaves 1); then the field is free by itself, with a B only if the start menu is left idle. A single press is sent again only while its value proves it was dropped. Each wait is a stale-timeout that stops the hunt naming the step and what it saw. | Must | Unit tests over scripted reads: a four-box and a six-box call; a dropped A is sent once more; a stuck step stops. QA: `hgss-phone-stones-call`. |
| FR-6 | After the call has played and the field is free, and at no other time, read the caller's gift entry (Pokégear block `+0x4B8 + 4 × id`), when the caller is a giver whose stone is still wanted. Bit 1 set with item 85 (Gina) or 82 (Alan) means a stone is waiting: go to FR-7. Otherwise back to FR-4. | Must | Unit tests on both branches; a test that no gift entry is read before a call is answered. |
| FR-7 | Collecting: walk (FR-8) to the tile beside the giver, turn to them, start the talk with A (gate: the script task appears), press through the script with the existing script press loop until the field is free, then read the Items pocket and confirm the stone's count is one higher than the last count. A count that did not rise is a stop. Then, and only when a Leaf or Fire Stone has gone into the bag, save the game there with `HgssStaticStart.SaveAsync`, before the walk back; a save that stops is a stop, and Resume runs the save first (FR-9). Gina: stand on Route 34 (367, 429) facing left. Alan: stand on Route 36 (400, 248) facing right. | Must | Unit tests on the count check, and on a stopped save: Resume saves before it walks. QA: `hgss-phone-stones-gina`, `-alan` read the save counter one higher per stone. |
| FR-8 | Walks (to the anchor, to a giver, back) are the wild hunt's own walk to its anchor: a fresh `OrchestratorEvent` per walk, ended on arrival, which drives the navigator and hands a wild battle to the HGSS battle event in flee mode, under a target that takes any shiny and has no milestone, and the name `Other`, so the encounter is logged, a shiny is alerted on Discord and parks the hunt as on a wild hunt. A trainer battle is the navigator's existing stop: the hunt parks in Waiting, Discord gets "A trainer battle started on <map>.", and Resume replans from where the player stands. The hunt checks the tile on arrival; a walk that ends elsewhere is a stop. A phone ringing during a walk is ignored. | Must | Unit tests over a fake navigator outcome for each case. QA: a wild battle on Gina's grass is fled and the walk ends on her tile. |
| FR-9 | Resume after a stop on a walk carries on with that walk: the event keeps which giver it was going to, or that it was returning to the anchor, and replans from where the player stands. A Resume after anything but a trainer or a shiny first reads the bag: a stone the player took by hand in the meantime is saved and its trip dropped. Resume with a collected stone not saved yet runs the save first, however often it stops. Resume after any other stop walks to the anchor and waits. A hunt started fresh knows of no waiting stone until that giver's next answered call (FR-6). | Must | Unit tests: Resume during a trip to Gina ends at her tile; a fresh start walks to the anchor. |
| FR-10 | When the bag holds the amount of every stone asked for: one Discord ping through the existing stop notice, "Phone Stones: N Leaf Stones and M Fire Stones are in the bag on <game file>." with only the asked stones named and one stone in the singular ("1 Fire Stone is in the bag"), and the hunt completes. The check runs after every collect, on the count read there. Once one kind is complete its giver's stone is no longer collected, and the anchor is chosen again by FR-3. | Must | Unit test: one ping, once. |
| FR-16 | Every stop parks the hunt in Waiting and sends one Discord message through the existing stop notice, naming the game file, the step and what was seen: a stale-timeout, a walk that ended elsewhere, a count that did not rise, a save that stopped, an unreadable chain, an emulator that stops answering. A trainer battle and a shiny already send their own message and get no second one. Cancel sends nothing, with one exception: Cancel during a talk takes effect after the save, and any stop from the talk's A to the end of that save still sends its message, the only record of a stone that may be in the bag and not on the file. | Must | Unit tests: one message per stop; none added on a trainer stop, a shiny or a Cancel. |
| FR-11 | New reads go on `HgssPointerService`, each with its symbol, chain and "observed" in the address-table comment format, and are read directly, outside the snapshot (the snapshot is at its 16-block limit): the ring manager, the Pokégear save block, the registered list, the gift entries, the Items pocket, the Pokégear app, the phone app state and the call context and state. The research doc's address table is the source. | Must | Reviewer check against the table; `CommentRulesTests` baseline for the file rises by these members (accepted by the owner). |
| FR-12 | The estimate. `GET api/bot/phoneStonesEstimate/{position}?leaf=&fire=` reads the registered contacts and the bag from the bot and returns hours of game clock for: collecting with the contacts as they are now; and, when both kinds are asked for (a kind left out is not hunted), "one giver alone for the surplus, then both" against "both from the start", with which is lower; the order is advice only while the second giver is not registered, since a number cannot be unregistered. It plays the research doc's rule (one try per 10 minutes, 51 %, group 2 at 20 %, the registered group-2 callers sharing with the two-caller memory, 11 % per answered giver call) as a simulation with a fixed seed. A giver that is not registered is treated as registered for the comparison and named in the answer. | Should | Unit tests against the research doc's table within 10 %: 1 Leaf with Gina alone about 15 h; 3 Leaf and 3 Fire with both about 116 h. |
| FR-13 | Dashboard: the Phone Stones form has a tick box for each stone, "Leaf Stones" and "Fire Stones", both unticked at first. A ticked one shows its number input (1 to 99, starting at 1) followed by "in the bag"; an unticked one shows no number and sends no field. Under them one line from FR-12, fetched when a tick or an amount changes: "About 74 hours. Quicker: Gina alone for 2 Leaf Stones, then register Alan." Run is disabled while nothing is ticked or a ticked amount is not 1 to 99. `types/api.ts` gains the estimate's shape; it has no type for a flat Start body. | Must | Vitest on the line's text and the disabled Run; `ApiContractTests` passes. |
| FR-14 | Logging: one `[PhoneStones]` line per answered call (caller, script id, stone waiting or not, ms), per collect (the stone, the bag count after, ms from the A to the script), per walk (from, to, seconds, battles fled) and per stop. No line per poll. | Should | QA logs. |
| FR-15 | A guide page `docs/guide/04-hunts/10-phone-stones.md` in the same PR as the dashboard change: what the save needs (the numbers, the trainers on the way beaten, a free Items slot, not past the Radio Tower), the two amounts and that they mean the bag, how long it takes, the anchors, what a trip looks like, the stops and Resume. A line in `guide/README.md`. | Must | Reviewer check. |
| NFR-1 | An answered call under 12 s (spike: 7.6 to 9.4 s). Goldenrod anchor to Gina and back with the talk under 60 s without a battle (spike: 17 s each way, 5.6 s talk). | Should | QA timings. |

## Depends on

**Cut in the navigator**, built first (owner, 2026-12-27). With both stones wanted the walk between the Route 35 anchor and Gina goes through the Cut tree at Route 35 (380, 265), as the spike walked it: about 230 tiles, 11 of them grass, then the gatehouse and Goldenrod. The navigator plans with no field move today. The [Cut spec](navigator-cut.md) (draft; Cut only, by the owner's ruling) gives it Cut from the party's moves and the Hive Badge, with a gated use at the tree. This hunt is built after that feature. A cut tree is back whenever its map loads again (seen), so every crossing cuts it. A hunt for one kind of stone never crosses the tree.

## Design

### The cycle

```mermaid
stateDiagram-v2
  [*] --> Check: Start or Resume
  Check --> Done: every asked amount in the bag
  Check --> ToGiver: the answered call left a stone waiting
  Check --> ToAnchor: nothing known to be waiting
  ToAnchor --> Waiting: on the anchor tile
  Waiting --> Answer: the phone rings
  Answer --> Parked: stop
  Answer --> Check: call over, field free
  ToGiver --> Talk: on the tile beside the giver
  Talk --> Save: field free, count one higher
  Save --> Check: the save is written
  Talk --> Parked: stop
  Save --> Parked: stop
  ToAnchor --> Parked: trainer battle, shiny, stop
  ToGiver --> Parked: trainer battle, shiny, stop
  Parked --> Save: Resume, a stone not saved
  Parked --> Check: Resume, otherwise
  Done --> [*]: Discord ping
```

### Where it lives

- `Games/Hgss/HgssPhoneStonesEvent.cs`: the cycle, start and refusals. One flavor, so it lives with HGSS.
- `Games/Hgss/HgssPhoneCall.cs`: the answer (FR-5), one static method as `HgssStaticStart.SaveAsync` is.
- `Games/Hgss/HgssPhoneStonesEstimate.cs`: the simulation (FR-12), pure, no memory.
- `HgssPointerService`, `HgssSession`: the addresses and the direct reads (FR-11).
- `BotController`, `BotService`: the estimate endpoint.
- Dashboard: the two inputs and the estimate line.

### Why these choices

- **The gift entry decides, not the call's text.** The call plays on screen first, as a player would hear it; the entry is the value the collect depends on. It is read only after the call (owner, 2026-12-27: no memory read until the action on screen is taken), so a stone that was waiting before the hunt started is found on that giver's next call, not at start.
- **Amounts mean the bag.** A hunt stopped and started again needs no memory of what it collected, and the operator's number is the thing they can see in the game. The count is read at start as a validation, like the party read behind the Pickup refusal, and after each handover.
- **A save after each stone.** A stone is about 15 hours of play and exists only in the running game until it is saved. The save is the one the catches and eggs already use.
- **Every ring but the friend's is answered.** The game remembers whom the player answered and skips them until their whole call group has been answered, so with both givers registered an ignored Alan silences Gina ([seen](../research/phone-stones.md#leaving-alans-rings-alone)). A story call goes before the random ones and stays pending until it is answered ([seen](../research/phone-stones.md#a-story-call-goes-first) for Elm's). The friend's call is neither: Lyra and Ethan are in another group, which has a memory of its own, and place no story call.
- **The walk is the training walk.** The one-shot walk the egg hunts use does not flee a wild battle, and Gina's clearing cannot be reached without crossing grass (3 tiles at best). So the hunt needs the loop the wild hunt has: navigator, battle event in flee mode, trainer stop. The plan decides whether that loop is shared or repeated; a third user of the same loop would justify sharing it.
- **Two anchors.** A giver never calls while the player is on their own map. Route 35 (378, 261) is 38 tiles from Alan; Goldenrod (358, 382) is 90 from Gina. With both wanted the anchor is Alan's, because his is the one-map hop with no grass.
- **The estimate is a simulation on the backend.** With both givers registered the pairing memory has no short formula; the spike's simulation is 30 lines and runs in milliseconds. It reads the save so that another group-2 trainer on the phone (Wade) shows in the number.

## QA scenarios

Saves, in `../shinybothunterqasaves/hgss/`: `qa-phone-stones.SaveRAM`, a copy of the spike's `hg-gina-alan-goldenrod.SaveRAM` (HeartGold, both numbers registered by the game, player at the Goldenrod anchor), and `qa-ss-phone-stones.SaveRAM`, a copy of its `ss-gina-alan-goldenrod.SaveRAM`, the same save run and saved once on SoulSilver (the HeartGold save loads there as it is; the spike answered three calls on it with the same addresses). A stone call cannot be waited for in QA, so the scenarios write RAM on the staged copy: 10 into the ring manager's minute counter to force a try, a gift entry to make a stone wait, Elm's pending bit, the Radio Tower bit for its refusal, and the contact list without Lyra, whose 30 s rings would only cost time.

| Scenario | Steps | Pass when |
|---|---|---|
| `hgss-phone-stones-call` | Start with 1 Leaf; a Lyra ring; then a pending Elm call; then force tries until Gina rings | Lyra's ring is left to end; Elm's and Gina's calls are answered and closed on their gates, field free, the hunt is waiting again after each |
| `hgss-phone-stones-gina` | Gina's gift entry set to a waiting Leaf Stone; start with 2 Leaf; force tries until she rings; the same again; then a second start with 2 Leaf | the hunt stays at the anchor until her call, answers it, walks to (367, 429), takes the stone, saves, walks back and waits for the second; the bag count is 2, one done ping, the hunt completes; the second start is refused because the bag holds them |
| `hgss-phone-stones-alan` | Alan's entry set; start with 1 Fire; force tries until he rings | the same at (400, 248), from the Route 35 anchor |
| `hgss-phone-stones-refused` | Start with 1 Leaf on a save without Gina; start with the Radio Tower flag set | the two refusal sentences |
| `hgss-phone-stones-soulsilver` | one hunt for 1 Leaf and 1 Fire on the SoulSilver save | both trips, the tree cut whenever it stands and walked through with no A when it is still gone, one done ping naming both; it reads every address of FR-11 on SoulSilver |

## Evidence

QA on 2026-12-28 on `ed15af17`, all six on their first run:

| Scenario | Result |
|---|---|
| `hgss-phone-stones-call` | passed: Lyra's ring left to end (30.9 s), Elm's and Gina's calls answered, the save file untouched. Gina's was by chance the game's own stone call (script 257), and the hunt read it as one |
| `hgss-phone-stones-gina` | passed: 2 Leaf Stones in two trips, a save after each, one done message, the second start refused |
| `hgss-phone-stones-alan` | passed: 1 Fire Stone, the tree cut on the way from Goldenrod |
| `hgss-phone-stones-soulsilver` | passed: both stones in one hunt, the tree cut twice and met gone once |
| `hgss-phone-stones-refused` | passed: both sentences |

- An answered call took 6.9 to 8.8 s over 11 calls (NFR-1: 12 s). No press of any call, talk or save was sent twice.
- The talk's script was up 0.4 s after the A in all 5 talks; the 3 s wait stands.
- Walks to Gina: 9.4 s without a battle. Eight wild battles were met on the walks, all fled and filed under `Other`, two of them on the way to Gina. The rings were forced and the waiting stones written on the staged copies, as the table above says.

Not seen on the emulator: a trainer's challenge, a shiny or a stop on one of this hunt's walks, a save that stops, and Resume; a natural wait of hours; Oak's, Mother's and the Day-Care Man's calls (the owner: Elm's is enough). Unit tests hold the first four.

## Open questions

None.

## Decided by the owner

- 2026-12-27: Cut is built into the navigator first; this hunt does not route around the tree or limit a hunt to one stone.
- 2026-12-27: a save past the Radio Tower is refused.
- 2026-12-27: start may read memory to refuse a hunt that cannot work (the numbers, the amounts, the Radio Tower).
- 2026-12-27: the SoulSilver QA save is the HeartGold save on a SoulSilver ROM.
- 2026-12-27: SoulSilver is offered and proven by QA, not by a spike.
- 2026-12-27: no memory read until the action on screen is taken: the waiting stone is read only after the call.
- 2026-12-27: the rise in the address table's comment count is accepted.
- 2026-12-27: the game is saved after each stone (FR-7), every stop is told on Discord (FR-16), and the estimate for a giver not yet registered assumes no other group-2 trainer will be registered (FR-12).
- 2026-12-27: a call that is not needed is not answered; "ok then answer alan too when both are registered", after the probe showed Gina silent while Alan was ignored. For Wade and the rest of that group: "wade and walt shouldn't be registered. i guess we need to answer any calls in that group though to be complete" (FR-4).
- 2026-12-27: "answer the rest of these as well. just to be safe": every ring is answered, Lyra's and the story calls too. This replaces the two rulings before it on which calls to leave alone. Then "nah skip lyra": the friend's calls are left alone.
- 2026-12-27: "only save on receiving a fire or leaf stone in the bag": the hunt saves at no other time. The save after a caught shiny is the wild hunt's own (FR-8) and is unchanged.
- 2026-12-27: "can the milestone be empty? like some generic other throwaway?": then "i think auto create a hidden other milestone for each gamefile? then i dont even have to select one?": the form has no milestone, and encounters on a walk are filed under `Other`, which is each game file's own without a record being made.
- 2026-12-27: "i think i want a checkbox to check for which stones to "hunt" for. i do not want this to be like a 0 it doesn't check": a tick box per stone, and 0 is no amount (FR-1, FR-13).
- The rulings in the [research doc](../research/phone-stones.md#decided-by-the-owner): amounts mean the bag, the numbers are registered beforehand, Goldenrod is the Gina-only anchor, no speed-up.

## Changelog

- 2026-12-28: implemented; the evidence; FR-5: no B is needed after the Pokégear closes by touch.
- 2026-12-27: FR-1, FR-2, FR-13: a tick box per stone; an amount is 1 to 99.
- 2026-12-27: FR-1, FR-8: no milestone.
- 2026-12-27: FR-4: every ring but Lyra's or Ethan's is answered. FR-8: the walk is the orchestrator's.
- 2026-12-27: approved, with the owner's three answers: a save after each stone, FR-16, the estimate's assumption.
- 2026-12-27: first draft, from the spike and the owner's rulings in the research doc.
