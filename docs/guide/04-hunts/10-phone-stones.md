<!-- Derived from: docs/specs/phone-stones.md (Non-goals, FR-1 to FR-10, FR-13, FR-16), docs/research/phone-stones.md (The rule, How long it takes, Gina's trip, A story call goes first, Anchors), docs/specs/navigator-cut.md (QA scenario), ShinyBotHunter/Games/Hgss/HgssPhoneStonesEvent.cs, ShinyBotHunter/Games/Hgss/HgssPhoneCall.cs (AnswerAsync), ShinyBotHunter/Games/Hgss/HgssPhoneStonesEstimate.cs, ShinyBotHunter/Games/Hgss/HgssStaticStart.cs (TurnAsync, SaveAsync), ShinyBotHunter/Games/Hgss/HgssNavigatorEvent.cs (StopForTrainerAsync), ShinyBotHunter/Games/Hgss/HgssFieldScript.cs (ScriptStale), ShinyBotHunter/BotControl/BotEventRunner.cs (RunEventAsync), ShinyBotHunter/BotControl/BotService.cs (EstimatePhoneStonesAsync), ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs (CheckForCatchAsync, TellAsync), ShinyBotHunter/Persistence/PokemonPersistenceService.cs (AddCounts), PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx (the stones' rows), PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (stonesAsked, estimateText), PokemonDashboard/src/renderer/src/components/admin/EmulatorCard.tsx (PhoneStonesLine), PokemonDashboard/src/renderer/src/components/PhaseCard.tsx (Game Encounters) -->
# Phone Stones

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

It collects Leaf Stones and Fire Stones in HeartGold and SoulSilver. Two trainers give them away over the phone: Gina, on Route 34, gives Leaf Stones, and Alan, on Route 36, gives Fire Stones.

The bot stands at a spot and waits for the phone to ring. When Gina or Alan calls with a stone, the bot answers, walks to that trainer, takes the stone, saves the game, walks back and waits again. It stops when your bag holds the number you asked for of every stone you ticked.

It is slow: about 15 hours for one stone (see [How long does it take?](#how-long-does-it-take)).

## What does your save need?

1. **An emulator that is already running with your save loaded, and your character free to walk.** This action does not start an emulator. Start one first with **Launch Bot + Continue**, as [the dashboard page](../03-dashboard.md) describes.
2. **The phone number of the trainer who gives the stone.** Gina's for Leaf Stones, Alan's for Fire Stones. Register it yourself before you start. A stone you do not tick needs no number.
3. **Walt's number not registered.** Calls from his group, which Gina and Alan are in, can stop while the bot stands on Route 35.
4. **The Radio Tower not cleared.** After you clear it these trainers also call for rematches, and the hunt is refused.
5. **The trainers on the way beaten.** The bot walks between Route 34, Goldenrod City, Route 35 and Route 36. It does not fight trainers: one who challenges your character stops the hunt.
6. **A free slot in the Items pocket.** With the pocket full, the stone is lost.

If you hunt both stones, a Pokémon in your party that knows Cut, and the Hive Badge, make the walk to Gina from the Route 35 spot shorter. Without them the bot goes round through National Park.

## Start the hunt

1. On the dashboard, find the card for the emulator you started.
2. Pick **Phone Stones**.
   You see two boxes, **Leaf Stones** and **Fire Stones**, both unticked.
3. Tick **Leaf Stones**, **Fire Stones** or both.
   A number, starting at 1, and "in the bag" appear beside each one you tick. A stone you do not tick is not hunted.
4. Beside each ticked stone, type how many should be in the bag, from 1 to 99.
5. Read the line under them. It says about how many hours the hunt takes, such as `About 44 hours.`
6. Press **Run**. It stays grey until a stone is ticked and the number of each ticked one is 1 to 99.
   The card names the hunt, such as `Phone Stones: 3 Leaf, 1 Fire`.

There is no milestone to pick. Wild Pokémon met on a walk are filed under `Other`, still count in the game's own totals (**Game Encounters** on a counts window), and a shiny is alerted as always.

**The number is what the bag should hold, not how many to collect.** With 1 Leaf Stone in the bag, 3 fetches 2 more.

## How long does it take?

About 15 hours for each stone with one of the two trainers registered. The hours are the game's clock, and the hunt runs at normal speed, so an hour there is about an hour for you.

- **With both registered from the start, a hunt for one kind takes about twice as long,** because the two trainers share the calls. Register the second one only when you want its stone.
- **Other numbers in their call group, such as Wade's, make it slower.** The line under the boxes counts them in.

What the line can say:

| The line | It means |
|---|---|
| `About 88 hours.` | The hours with the numbers your phone has now. |
| `About 88 hours, once Gina's number is registered.` | **Run** is refused until you register the number it names. |
| `About 71 hours. Quicker: Gina alone for 2 Leaf Stones, then register Alan.` | You want more of one stone, and the other trainer is not registered yet. Follow the steps below to get there in these hours. `Not registered yet: Gina and Alan.` after it means you have neither number. |
| `The bag already holds enough.` | There is nothing left to collect. **Run** is refused. |

### Follow the "Quicker" line

The number in the line is stones still to collect, not what the bag should hold. For `Quicker: Gina alone for 2 Leaf Stones, then register Alan.`:

1. If Gina's number is not registered, register it. Do not register Alan's yet.
2. Tick only **Leaf Stones**.
3. Type what the bag holds now plus the number in the line: 2 with none in the bag, 3 with one.
4. Press **Run**, and wait until the hunt is done.
5. Register Alan's number.
6. Tick both stones, and type the amounts you want in the bag at the end.
7. Press **Run**.

**Run** with both ticked before Alan is registered is refused. When the line names Alan first, swap the two trainers and the two stones.

## What happens during the hunt?

1. The bot walks to its spot from wherever your character stands: on Route 35 while Fire Stones are still wanted, otherwise in Goldenrod City.
2. It stands there until the phone rings. This is not a stall: hours can pass without a stone.
3. It answers every call but Lyra's (Ethan's, if you play as a girl), and presses through it. Lyra's ring ends by itself. The other calls have to be answered, or Gina and Alan stop calling.
4. After a call from Gina or Alan it checks whether a stone you want is waiting. If not, it waits for the next call.
5. If one is, it walks to that trainer, talks to them and takes the stone.
6. It saves the game beside the trainer. **It saves as soon as a stone is in the bag, and only then**, so your save file changes with each stone.
7. It walks back to its spot, and waits again.

A stone that was already waiting when the hunt starts is found on that trainer's next answered call, not at once.

On a walk the bot runs from wild Pokémon. A call that comes during a walk is ignored.

**A shiny on a walk** stops the hunt, with a shiny alert on [Discord](../05-discord.md). Catch it yourself in the emulator, then press **Resume** once your character stands in the field. The bot looks for it in your party and boxes. If it finds it, it saves the game, as on a wild hunt, and records it as caught. Then the hunt goes on.

## How does it stop?

- **It is done** when the bag holds the number of every ticked stone. The bot posts on Discord, for example, `Phone Stones: 3 Leaf Stones and 1 Fire Stone are in the bag on <game file>.`
- **It waits for you** when something goes wrong. Every stop pings Discord and waits for **Resume**. A trainer battle and a shiny send their own message instead.
- **You cancel it** from the dashboard, as [the dashboard page](../03-dashboard.md#stop-an-action-or-close-an-emulator) describes. Cancel sends no message, except the "not recorded" notice when a **Resume** is still looking for or saving a shiny you caught. During a talk with Gina or Alan it takes effect only after the save. If that talk or save then stops, the message still comes.

A stop's message reads `<game file>: Phone Stones stopped <where>. <what the bot saw> The hunt is waiting: press Resume once the game stands in the field.` The backend's window shows the same as `[PhoneStones] stopped <where>: <what the bot saw>`.

**When the message says a stone may be, or is, in the bag and not on the save file,** the stone is lost if the game closes now. Press **Resume**, and the bot saves first. Or save by hand in the emulator. Do one of the two before you press **Cancel** or close the emulator.

**Resume** carries on. A walk that stopped goes on from where your character stands. After any other stop the bot walks to its spot and waits; a stone it had not taken yet is found again on that trainer's next call. If you took the stone by hand in the meantime, the bot saves it first and drops that trip.

## If it stops early

### Run is refused, or the line shows a sentence

**You see** "Gina's number is not registered: she gives the Leaf Stones." or "Alan's number is not registered: he gives the Fire Stones."
**It means** you ticked a stone whose trainer is not in your phone.
**Do** register the number in the game, or untick that stone.

**You see** "The bag already holds ..." with the stones it holds.
**It means** every stone you ticked is already in the bag in the number you typed. The number is what the bag should hold.
**Do** type a higher number.

**You see** "Phone Stones runs before the Radio Tower is cleared: after it these trainers call for rematches instead."
**It means** this save is past Team Rocket's takeover of the Radio Tower.
**Do** use a save from before it. This hunt does not run on this one.

**You see** `<game file>: the phone contacts and the bag could not be read. Try again once the game is in the field.` at **Run**, or as the line under the boxes.
**It means** the game is not in the field, for example on the title screen.
**Do** load the save so your character stands in the field. Then press **Run** again. To see the hours again, change a tick or a number, or pick another action and come back.

**You see** no line under the boxes, though a stone is ticked with a number from 1 to 99.
**It means** the bot could not work out the hours. The hunt does not need the line.
**Do** press **Run**. If that fails too, see [When something goes wrong](../07-when-something-goes-wrong.md).

### The hunt stopped and waits

**You see** `A trainer battle started on <map>.` on Discord.
**It means** a trainer who has not been beaten challenged your character on a walk. The bot pressed nothing.
**Do** win the battle yourself. Once your character stands in the field, press **Resume**.

**You see** "stopped on the walk to ..." and "The player stands on map ..., tile (..., ...), and the game reads ...; the log says what the walk waited for."
**It means** the walk ended somewhere else than it should, for example because something was in the way or the bot found no path.
**Do** look at the emulator, close anything on screen, and read the lines above the stop in the backend's window. Then press **Resume**.

**You see** "stopped at the wait for a call" and "The field was not free for 20 s; the game reads ..., and nobody rings." (or "contact ... rings").
**It means** a message, a menu or a call that picks itself up is on screen, and the bot does not press through it.
**Do** close it in the emulator, then press **Resume**.

**You see** "stopped in the call from contact ..." and a sentence that starts "Waited for".
**It means** one press of the call was not taken, or the call did not go on. Contact 49 is Gina, and 50 is Alan.
**Do** finish the call by hand and close the Pokégear and the menu. Then press **Resume**. If it was the call about a stone, the bot finds the stone on that trainer's next call.

**You see** "stopped at the talk with Gina." or "stopped at the talk with Alan." with "The turn to face ...", "Waited for ..." or "The bag holds ... after the talk and held ... before it."
**It means** your character did not turn to the trainer, the talk did not start or end, or no stone went into the bag.
**Do** finish the talk by hand if it is still open. Check the Items pocket has a free slot. Then press **Resume**.

**You see** "stopped at the save" and a sentence that starts "Waited for".
**It means** one press of the save was not taken. The stone is in the bag and not on the save file.
**Do** close the save screen in the emulator so your character stands in the field. Then press **Resume**, and the bot saves first.

**You see** a sentence with "did not read", such as "The Items pocket did not read.", "The ring manager did not read; the game reads ..." or "InvalidOperationException: The position at ... did not read: ...".
**It means** the bot could not read that value from the game's memory. The game may have been reset or may not be in the field.
**Do** get your character back into the field, then press **Resume**.

**You see** a sentence that starts with "HttpRequestException:", "TaskCanceledException:" or "IOException:".
**It means** the emulator stopped answering.
**Do** look at the emulator. If it still runs, press **Resume**. If it has closed, **Cancel** the hunt and start the emulator again. The stones saved so far are still in the bag.

For anything else, see [When something goes wrong](../07-when-something-goes-wrong.md).

Next: [Diamond, Pearl and Platinum wild encounters](11-dp-wild-encounter.md)
