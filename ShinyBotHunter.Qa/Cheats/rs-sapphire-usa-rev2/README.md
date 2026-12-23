# Sapphire (USA, Europe) rev 2: Wishmaker seed freeze

No `.cht` is stored here. `rs-jirachi-shiny.spec.ts` generates the file for each run with `cheatFile()` in `dashboard/jirachi-seed.ts`. It installs the file as `C:\BizHawk-2.11\GBA\Cheats\Pokemon - Sapphire Version (USA, Europe) (Rev 2).cht`, so BizHawk loads it when the ROM opens on every cycle, disabled (see Arming). The file is deleted in the scenario's `finally` block, and a copy is kept in the run folder.

## What it does

The Bonus Disc seeds Jirachi's PID from the checksum of section 0 in the save's first block. `craftSeed()` sets play time in the hunt save's live section 0 so that this checksum is `ECDD`, which gives PID `987ED636`, shiny for OT WISHMKR 20043/0. The bot saves in-game twice per cycle, and the game copies `gSaveBlock2` into section 0 on each save. The cheat therefore freezes, in RAM, every section-0 field that moves between saves. The first block the bot writes then keeps the crafted checksum.

| Offset in `gSaveBlock2` | Field | Size | Why it is frozen |
|---|---|---|---|
| `0x0E` | play time hours | `w` | moves every hour; the solver searches it |
| `0x10` | play time minutes | `b` | moves; the solver searches it |
| `0x11` | play time seconds | `b` | moves; the solver searches it |
| `0x12` | play time frames | `b` | moves; the solver searches it |
| `0xA0` | `lastBerryTreeUpdate` day (s16) | `w` | can move; kept at the saved value |
| `0xA2` | `lastBerryTreeUpdate` hours | `b` | moved across the soak's saves; kept at the saved value |
| `0xA3` | `lastBerryTreeUpdate` minutes | `b` | as above |
| `0xA4` | `lastBerryTreeUpdate` seconds | `b` | as above |

Every line is in the `hgss-usa-rev0/wild-shiny.cht` column order: address, value, compare `N`, domain `System Bus`, enabled `1`, name, size, display `h`, big-endian `0`, compare type `None`. Lines end in LF. There is no compare value, because these are data fields, not code.

## Arming

- **Loads disabled.** The QA install has `DisableOnLoad`, so the enabled `1` in each line does not arm it; the Toggle All Cheats hotkey (Ctrl+Shift+F12) does. The scenario sends it once, on the hunt's EmuHawk, when the start menu is open for the first save. The result EmuHawk loads the same file, disabled, and never gets the hotkey.
- **Not in the free field.** The QA install binds the GBA's Select to Shift. In the free field Select opens "An item in the BAG can be registered on SELECT", which locks the field until A and would crash the hunt. In the start menu and the save dialog Select does nothing: read from the pokeruby decompilation, and seen on the emulator on 2026-12-23, when the save after the hotkey went through.
- **The deadline.** For a first save into the first block, the cheat must be on before the game writes the save, about 3 s after the `SaveGame` post (0.27 s after the START line in run `20261223-023757`). A later hotkey shows as a seed other than `ECDD` at the scenario's hold point. When the first save goes to the second block, the bot saves again into the first, so there is more time.
- **The check.** Before the hotkey the fields must have moved off the crafted values, which are in RAM from the load. After it, two reads 1.5 s apart must return them exactly.

The hotkey arming passed on 2026-12-23 (run `20261223-082605`): the fields had moved before it and read the crafted values twice after it, the save had seed `ECDD`, and the disc returned `987ED636`. The 2026-10-26 run below did not use it.

## Verified (2026-10-26, run `20261026-090332-rs-jirachi-shiny`)

- `gSaveBlock2` is at `0x02024EA4` on the `System Bus` domain of BizHawk's mGBA core. Through the ApiHawk memory port, `+0x00` read `CA DC DD E0` ("Phil") and `+0x0A` read TID 39541.
- Once the save loaded, two reads 1.5 s apart returned the crafted values: hours 43, minutes 59, seconds 19, frames 59, berry stamp day 47 at 08:13:30. Play time only runs after CONTINUE, so these reads do not show that the cheat holds the fields; the next two lines do.
- The first cycle logged `Seed ECDD predicts PID 987ED636`, so the frames byte was saved as crafted. The `+1 frames` allowance was not used.
- After the bot's saves, the hunt save's first block had seed `ECDD`.
