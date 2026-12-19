# ShinyBotHunter/BotEvents: instructions for agents

Hunts that run on more than one flavor: `WildEncounter/` (the orchestrator, the Run and Spin seeks, the wild start), `StarterHunt/` (the soft-reset starter hunt for RS, DP and Pt) and `Plans/`, with the shared targets in `Target/`. The root holds `AbstractBotEvent`, `BattleReadiness`, `EncounterParams` and `NewEventArguments`. A hunt for one flavor lives in `Games/<flavor>/`. A new hunt of either kind gets its entry in `EventRegistry` (`BotControl/EventRegistry.cs`).

- Shared only. Nothing here names a flavor type (R11 in `DependencyRulesTests`) or reads memory (R20). Ask `bot.State`, `bot.Overworld` or a `GameProfile` delegate; when the answer differs by flavor, add the delegate and fill it in each profile.
- The only inputs sent here are the two seeks, `GameStateWait.SeekAsync` in `RunEncounterEvent` and `SpinEncounterEvent`; the raw sends are banned (R2) and no file here is allowed one. The starter hunt's presses are in each flavor's `IStarterHuntSteps`. Every other wait here polls through `UntilAsync` or `TryUntilAsync`.
- Which operation sends an input, the gate byte, frame waits and the two declared lists are in `ShinyBotHunter/Games/AGENTS.md`, and apply here as there.
