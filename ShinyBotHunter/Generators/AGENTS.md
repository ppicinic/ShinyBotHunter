# ShinyBotHunter/Generators: instructions for agents

Offline tools. `SetupCommands` runs one from a command-line switch before the host starts. Runtime code never uses this folder: R9 in `DependencyRulesTests` fails the build if it does.

- `--parsepokeapi` writes the Pokedex to the Mongo that the backend's user secrets name, then fetches the item sprites; `--parseitemsprites` fetches only the sprites. Run neither unless the owner asks: the secrets may name production.
- The map and milestone switches write to the output folder they are given. The bot reads that output from `ShinyBotHunter/Data/<flavor>/`.
- The files here print with `Console`, since they run before logging exists. The files allowed it are listed in `Scripts/warning-baseline.json`; any other file, a new one here included, is allowed none.
- `docs/guide/01-install.md` names `--parsepokeapi` and `--parseitemsprites`: change it in the same PR as either switch.
