<!-- Derived from: ShinyBotHunter/Games/Dppt/DpptBattleEvent.cs (RunAsync, StopAsync), ShinyBotHunter/Games/Dppt/DpptNavigatorEvent.cs (StopAsync), ShinyBotHunter/Games/Dppt/DpptProfile.cs (TellsSeekStops), ShinyBotHunter/Discord/DiscordBotService.cs, ShinyBotHunter/Discord/ShinyAlertService.cs, ShinyBotHunter/Games/Hgss/LevelUpFlow.cs, ShinyBotHunter/ApplicationSettings.cs, ShinyBotHunter/Startup.cs, ShinyBotHunter/Discord/Interactions/PingModule.cs, ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs (HandOverAsync, WaitForMoveEnd), ShinyBotHunter/Games/Hgss/HgssTogepiEggEvent.cs, ShinyBotHunter/Games/Hgss/HgssPrimoEggEvent.cs, ShinyBotHunter/Games/Hgss/HgssStaticEncounterEvent.cs (HuntAsync, SaveShinyAsync, TellParkedAsync), ShinyBotHunter/Games/Rs/WishmakerJirachiEvent.cs, ShinyBotHunter/Games/Rs/RsBattleEvent.cs (TrainerSentence, AskMoveAsync), ShinyBotHunter/Games/Hgss/HgssNavigatorEvent.cs (StopForTrainerAsync), ShinyBotHunter/Games/Hgss/HgssPhoneStonesEvent.cs (StopAsync, HuntAsync, WalkTarget), ShinyBotHunter/BotEvents/WildEncounter/RunEncounterEvent.cs (ExecuteWithResultAsync), ShinyBotHunter/BotEvents/WildEncounter/SpinEncounterEvent.cs (ExecuteWithResultAsync), ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs (BuildEncounter, UpdateMilestoneState, TellIfCompleteAsync, TellAsync, CheckForCatchAsync, ResumeAfterBotCatchAsync), ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs, ShinyBotHunter/BotEvents/StarterHunt/MultiStarterHuntEvent.cs (AlertParkedAsync), ShinyBotHunter/Games/Hgss/MultiShinyHunterEvent.cs (AlertAsync, OutcomeAsync, ParkAsync, ResumeParkedAsync, LeaveParkedAsync), ShinyBotHunter/BotControl/BotEventRunner.cs (RunEventAsync), ShinyBotHunter/ShinyBotHunter.csproj (Discord.Net 3.19.1), discord-net/Discord.Net@3.19.1:src/Discord.Net.Rest/BaseDiscordClient.cs (LoginInternalAsync), discord-net/Discord.Net@3.19.1:src/Discord.Net.Core/Utils/TokenUtils.cs (ValidateToken), https://docs.discord.com/developers/quick-start/getting-started (Create App, Bot page, Reset Token, privileged intents on the Bot page, Installation page, Default Install Settings, Install Link, Add to server, MANAGE_GUILD), https://docs.discord.com/developers/events/gateway (Privileged Gateway Intents section, close code 4014), https://docs.discord.com/developers/topics/opcodes-and-status-codes (close codes 4004 and 4014), https://docs.discord.com/developers/topics/permissions (MANAGE_GUILD, VIEW_CHANNEL, SEND_MESSAGES, EMBED_LINKS, ATTACH_FILES), https://docs.discord.com/developers/topics/oauth2 (bot authorization flow: says only "proper permissions"), https://support.discord.com/hc/en-us/articles/206346498-Where-can-I-find-my-User-Server-Message-ID (read through https://support.discord.com/api/v2/help_center/en-us/articles/206346498.json, since the article page refuses automated reads; it does not cover role ids), https://support.discord.com/hc/en-us/articles/214836687-Role-Management-101 (read through https://support.discord.com/api/v2/help_center/en-us/articles/214836687.json; Server Settings > Roles), the owner's answers of 2026-10-27 -->
# Discord

Part of the [ShinyBotHunter guide](README.md)

## What does the bot post in Discord?

Discord is optional. The bot hunts the same way without it; see "How do I run without Discord?" below.

When Discord is set up, the bot posts seven kinds of message:

- A **shiny alert**, in one channel, mentioning a role, when a hunt finds its shiny.
- A **trainer stop**, in the same channel and mentioning the same role, when a trainer challenges your character in a Ruby or Sapphire wild hunt, in a HeartGold or SoulSilver Run or Spin hunt, or on a HeartGold or SoulSilver walk (to the hunt's spot, to Gina or Alan in a Phone Stones hunt, to a Pokémon Center or back): the role mention and `A trainer battle started on <map>.`, with the game's name for the map, for example `Route102`, or `R30` in HeartGold and SoulSilver. See [Ruby and Sapphire wild encounters](04-hunts/08-rs-wild-encounter.md#when-a-trainer-stops-you-win-the-battle-and-press-resume) and, for HeartGold and SoulSilver, [When something goes wrong](07-when-something-goes-wrong.md#a-wild-hunt-stops-with-a-sentence-in-the-backends-window).
- A **run-failed stop**, in the same channel and mentioning the same role, when a Pokémon faints while training in Ruby or Sapphire and the bot cannot run from the battle: the role mention and `A Pokémon fainted, and running from the battle failed after the fastest Pokémon left was sent out.`, or `A Pokémon fainted, and the party menu read showed none able to battle.` when the bot's read of the party menu found no Pokémon able to battle. See [When a Pokémon faints](04-hunts/08-rs-wild-encounter.md#when-a-pokémon-faints).
- A **milestone complete**, in the same channel and mentioning the same role, when a milestone a wild or chained hunt, or a plan's step, is working on becomes complete on the game file: the role mention and `<milestone> is complete on <game file>.`, the same in a plan as outside one. There is one message per milestone per hunt, and none for a milestone that was already complete when the hunt started. In a plan each step is its own hunt, so a milestone told complete in one step is not told again by a later step of the same milestone, which starts with it already complete.
- A **stop notice**, in the same channel and mentioning the same role, when a hunt stops with a Pokémon in the game that is not recorded yet, when a HeartGold or SoulSilver wild hunt that catches shinies itself does not manage it, or when a Phone Stones hunt or a Diamond, Pearl or Platinum wild hunt stops:
  - a wild hunt's save after a catch stops: `<file>: the save after the catch stopped. <stop> The Pokémon is caught and still on the emulator; the catch is not recorded yet. The hunt is waiting: press Resume again once the game stands in the field, or save by hand and then press Resume.` See [Wild and chained encounters](04-hunts/01-wild-encounter.md#if-it-stops-early), [Ruby and Sapphire wild encounters](04-hunts/08-rs-wild-encounter.md#the-save-after-a-catch-is-not-confirmed) and [Diamond, Pearl and Platinum wild encounters](04-hunts/11-dp-wild-encounter.md#the-save-after-a-catch-stopped).
  - a HeartGold or SoulSilver wild hunt with **Catch shinies automatically** ticked does not catch the shiny, or needs you. [What the messages mean](04-hunts/01-wild-encounter.md#what-the-messages-mean) says what to do for each:
    - lost, and the hunt goes on: `<file>: the shiny <name> was not caught: <how the battle ended>. It stays on record as not caught. The hunt goes on.`
    - lost, and the hunt waits: `<file>: the shiny <name> was not caught: no Pokémon was left to fight. It stays on record as not caught. The hunt is waiting: take the game back to the hunting place, then press Resume.`
    - not caught yet, and the hunt waits: `<file>: the shiny <name> is waiting for you, auto-catch stopped: <reason>. Finish the battle by hand, then press Resume once the game stands in the field.`
    - caught but not found: `<file>: auto-catch caught the shiny <name>, but it was not found in the party or the boxes, or they could not be read. It is not saved and not recorded. The hunt is waiting: look for it in the game, then press Resume to check once more. If it is still not found then, the hunt goes on without recording it.`
  - a static, Primo egg or Togepi egg hunt's save of its shiny stops: `<file>: the hunt stopped before the shiny was saved. <stop> The shiny is in the party and still on the emulator; it is not recorded yet. The hunt is waiting: press Resume once the game stands in the field, or save by hand and then press Resume.` See [Static encounter hunt](04-hunts/07-static-encounter.md#when-the-shinys-save-fails), [Primo egg hunt](04-hunts/06-primo-egg.md#when-the-shinys-save-fails) and [Togepi egg hunt](04-hunts/04-togepi-egg.md#when-the-shinys-save-fails).
  - any hunt holding such a Pokémon crashes or is cancelled: `<file>: event '<name>' stopped with <Pokémon> in the game and not recorded. Press Resume once the game stands in the field to record it.`
  - a Phone Stones hunt stops for anything but a trainer battle or a shiny, which send their own message: `<file>: Phone Stones stopped <where>. <stop> The hunt is waiting: press Resume once the game stands in the field.` When a stone may not be on the save file yet, the message says so before its last sentence. See [Phone Stones](04-hunts/10-phone-stones.md#how-does-it-stop).
  - a Diamond, Pearl or Platinum wild hunt stops while it looks for a battle: `<file>: the hunt stopped. <what the bot saw, and what to do>`, for example when a trainer, a sign or an open menu keeps your character from walking. These games send no trainer stop of their own. See [Diamond, Pearl and Platinum wild encounters](04-hunts/11-dp-wild-encounter.md#when-it-stops-and-waits).
  - a Diamond, Pearl or Platinum wild hunt stops on the walk to its anchor or back to where it started: `<file>: the walk stopped. <what the bot saw, and what to do>`. See [The walk stopped](04-hunts/11-dp-wild-encounter.md#the-walk-stopped).
  - a Diamond, Pearl or Platinum wild hunt stops in a battle: `<file>: <what the bot saw> The hunt is waiting: finish the battle by hand, then press Resume.` When the message says the Pokémon was not logged, look at it before you run: it may be shiny.

  A Cancel that lands while a wild, static, Primo egg or Togepi egg hunt saves a Pokémon, and that save then stops, sends two notices: the hunt's and the one for the cancel.
- A **stones done** message, in the same channel and mentioning the same role, when a Phone Stones hunt has every stone it was asked for: the role mention and, for example, `Phone Stones: 3 Leaf Stones and 1 Fire Stone are in the bag on <game file>.`
- A **new-move question**, in a second channel, when a Pokémon in training wants to learn a fifth move. You answer it with buttons.

The two channels are separate settings. You can use one channel for both.

## What do you need?

- A Discord account.
- A Discord server you can add a bot to.

You need the `MANAGE_GUILD` permission on that server, which Discord describes as allowing management and editing of the server.

## How do I create the bot in Discord?

1. Open the Discord Developer Portal in your browser and sign in.
2. Open the app creation page (the **Create App** link on <https://docs.discord.com/developers/quick-start/getting-started>), enter a name for your app, and press **Create**.
3. Open your app's **Bot** page.
4. Under **Token**, click **Reset Token**, and copy the new token. Keep it secret: anyone with the token can act as your bot. Discord does not show it again unless you reset it once more. It goes in the secrets file, as [Configure](02-configure.md) shows.
5. On the same page, under **Privileged Gateway Intents**, turn on all three switches: presence, server members and message content (Discord's documents call them `GUILD_PRESENCES`, `GUILD_MEMBERS` and `MESSAGE_CONTENT`).

The bot asks Discord for every intent when it connects, so all three switches must be on. Discord closes the connection of a bot that asks for an intent that is not switched on, with close code 4014, "Disallowed intent(s)".

## How do I invite the bot to my server?

1. In the Developer Portal, open your app's **Installation** page.
2. Under **Installation Contexts**, make sure **Guild Install** is selected.
3. Under **Install Link**, select **Discord Provided Link** if it is not already selected. A **Default Install Settings** section then appears.
4. Under **Default Install Settings**, for **Guild Install**, add the scopes `applications.commands` and `bot`.
5. In the **Permissions** menu that appears, pick the four the bot needs to post what it posts: view channels, send messages, embed links and attach files (`VIEW_CHANNEL`, `SEND_MESSAGES`, `EMBED_LINKS` and `ATTACH_FILES` in Discord's documents). A shiny alert is a card with a picture of the Pokémon, which needs the last two.
6. Copy the **Install Link** and open it in your browser.
7. Choose **Add to server**, pick your server, and follow the prompt.

## Which channels and role do I make?

In your server, make:

1. A text channel for shiny alerts (trainer stops in HeartGold, SoulSilver, Ruby and Sapphire, the Ruby and Sapphire stops after a faint, a wild hunt's stopped save after a catch, the messages about a shiny the bot tried to catch itself, a static, Primo egg or Togepi egg hunt's stopped save after its shiny, the HeartGold and SoulSilver starter hunt's emulator stopped with its window left open, its shiny waiting for Resume, a Resume that did not save it and a hunt that ended while it waited, a hunt cancelled or crashed with a Pokémon not yet recorded, a Phone Stones hunt's stops and its stones done message, a Diamond, Pearl or Platinum wild hunt's stops, and milestone messages go there too).
2. A text channel for new-move questions, or use the shiny-alert channel for both.
3. A role for the bot to mention in each shiny alert. Give it to everyone who wants to be pinged. The mention is a role mention, so it has to be a role, not a person.

## How do I copy the ids?

1. In the Discord app, click the cogwheel at the bottom left to open your User Settings. Go to **Advanced** and turn on the **Developer Mode** switch.
2. Right-click your server's icon and choose **Copy Server ID**.
3. Right-click the shiny-alert channel and choose **Copy Channel ID**. Do the same for the new-move channel.
4. Under **Server Settings > Roles**, right-click the role and choose **Copy ID**.

The shipped settings already hold example numbers for these ids. Replace each one with the id you copied.

## Where do the token and the ids go?

The bot reads five Discord settings:

- The **bot token**: the secret you copied from the Developer Portal. It goes in the secrets file, not in the shared settings.
- The **server id**: the server the bot posts in.
- The **shiny-alert channel id**: where shiny alerts go.
- The **role to mention**: the role id each shiny alert mentions.
- The **new-move channel id**: where new-move questions go.

[Configure](02-configure.md) shows the name of each setting and how to enter it. Restart the backend after you change them.

## How do I check that it worked?

1. Start the backend. Its window shows, in this order:
   - `Discord client ready. Logged in as <bot name> (<id>)`
   - `Connected guild: <server name> (<id>)`
   - `Registered interaction commands to guild <id>`
2. In your server, type `/ping` and send it. The bot answers `pong`.

If you see something else, read "What if Discord does not work?" below.

## How do I read a shiny alert?

The bot posts a shiny alert when:

- a wild or chained encounter finds the Pokémon it is hunting;
- the Togepi egg hunt hatches a shiny;
- the Primo egg hunt hatches a shiny;
- the Static Encounter hunt finds a shiny;
- the Wishmaker Jirachi hunt gets a shiny Jirachi;
- the Phone Stones hunt meets a shiny on a walk;
- a starter hunt parks a shiny: one alert per parked shiny, sent when it parks;
- the HeartGold and SoulSilver starter hunt saves a shiny, parks a shiny whose pick or save did not go through until you press Resume, or one of its emulators stops with a shiny on screen and its window left open.

The alert mentions your role and shows a gold card:

- Title: `✨ Shiny <name> found on <copy>! ✨`, the same for every hunt. `<copy>` is the game you picked in the Game list; for a starter hunt it is the emulator's save copy, such as `Pt-Shiny1`. What to do next is never in the title.
- **Nature**: the Pokémon's nature.
- **Shiny Value**: the Pokémon's shiny value.
- **IVs (<total>)**: a small table of the six IVs, HP, ATK, DEF, SPA, SPD and SPE, with their total in the heading.
- A picture of the Pokémon, taken from the sprite folder.

## How do I answer a new-move question?

**When it is asked.** In any battle that trains a Pokémon, in HeartGold and SoulSilver or in Ruby and Sapphire. Also, in HeartGold and SoulSilver, when a shiny the bot was catching itself faints and your Pokémon gains a level from it. When a Pokémon that already knows four moves wants a new one, after a level-up or an evolution, the game asks which move to forget, and the bot asks you in Discord. A Pokémon with a free move slot learns the new move without a question.

**What you see.** A card titled `<name> - New Move` with the text `<name> is trying to learn a new move, <move>. Should <name> forget a move to learn <move>`. Below it there is one button per move the Pokémon knows, named after the move, and a **Do Not Learn** button.

**What to do.**

1. Click the move to forget, or **Do Not Learn**. The card changes to `⚠️ Are you sure you want <name> to forget <old move>, and learn <new move>?`, or `⚠️ Are you sure you want <name> to stop trying to learn <new move>?`, with **Confirm Choice** and **Cancel** buttons.
2. Click **Confirm Choice**. The card changes to `<name> forget <old move>, and learned <new move>!` (the wording is the bot's own) or `<name> did not learn <new move>!`, and the buttons go. The game forgets the move you chose, or declines the new one.
3. Or click **Cancel** to get the first buttons back and choose again.

The game waits on that screen for as long as nobody answers. There is no time limit.

Anyone who can see the channel can press the buttons. The bot checks which message a button belongs to, not who pressed it.

## How do I run without Discord?

1. Leave the bot token **empty** in the secrets file. The placeholder token in the shipped settings, `your-token-here`, does not count as empty: the bot skips Discord only when the token is empty (or is exactly `YOUR_BOT_TOKEN`), so you have to empty it, not leave it as shipped.
2. Leave the example ids in place. The bot reads the server id and the new-move channel id when it starts, even without a token.

If the token is left as `your-token-here`, the bot tries to log in with it. Discord's library writes the warning `A supplied token was invalid.` in the backend's window and tries anyway, and Discord refuses the login, so `Discord client ready` never appears. Empty the token as in step 1.

When the backend starts, its window shows `Discord bot token is not configured. Skipping Discord bot startup.`

From then on:

- Shiny alerts are dropped. The backend's window shows `Discord is not logged in; dropping message: <@&<role id>>`, where the number is the id of the role to mention. The line does not name the Pokémon.
- Trainer stops (Ruby and Sapphire hunts, and HeartGold and SoulSilver Run and Spin hunts and walks), run-failed stops, a wild hunt's stopped save after a catch, the messages about a shiny the bot tried to catch itself, a static, Primo egg or Togepi egg hunt's stopped save after its shiny, the HeartGold and SoulSilver starter hunt's window-left-open message, its waiting-for-Resume message, its Resume-did-not-save message and its message for a hunt that ended while a shiny waited, the notice of a hunt cancelled or crashed with a Pokémon not yet recorded, a Phone Stones hunt's stops and its stones done message, a Diamond, Pearl or Platinum wild hunt's stops, and milestone messages are dropped too; the bot still stops and waits, and the hunt goes on after a milestone message or a lost shiny. The backend's window shows `Discord is not logged in; dropping message: <@&<role id>> A trainer battle started on <map>.`, or the same with the run-failed, none-able-to-battle, stopped-save, not-caught, window-left-open, waiting-for-Resume, not-recorded, Phone Stones, Diamond, Pearl or Platinum, or milestone sentence.
- New-move questions are answered **Do Not Learn** for you. The backend's window shows `Discord is not logged in; <name> will not learn <move>.`, and the bot walks the game through declining the move.

## What if Discord does not work?

Each message below appears in the backend's window.

### The bot cannot reach your server

- **You see:** `Missing access to guild <id>. Ensure the bot is invited to this server with scopes 'bot' and 'applications.commands'.`
- **It means:** the bot is not in that server, or the server id is wrong.
- **Do:** invite the bot again with both scopes, or copy the server id again.

### The server id is not set

- **You see:** `Discord GuildId is not configured. Skipping interaction command registration.`
- **It means:** the server id is 0.
- **Do:** set the server id, as [Configure](02-configure.md) shows, and restart the backend.

### `/ping` is not registered

- **You see:** `Failed to register interaction commands.`, with the details in that line's `Exception` field.
- **It means:** the bot could not register its `/ping` command in your server. The details say why.
- **Do:** check that the bot was invited with the `applications.commands` scope, then restart the backend.

### A new-move question never appears

- **You see:** a new-move question never appears in Discord, while the backend's window shows `[LevelUp] asking Discord whether <name> learns <move>` (HeartGold and SoulSilver) or `[RsBattle] asking Discord: slot <n> <name> learning <move> (<move number>); nothing is pressed until the answer` (Ruby and Sapphire). In the Ruby and Sapphire line, the slot counts from 0: your first Pokémon is slot 0, the dashboard's Battler 2 is slot 1.
- **It means:** the bot asked, but posted somewhere you are not looking.
- **Do:** check the new-move channel id, and that the bot can see and post in that channel.

Next: [Your data](06-your-data.md)
