# Spec: dashboard themes for Diamond, Pearl and Platinum

Status: Implemented (epic #1613). Approved for build by the owner on 2027-01-01 ("go ahead and build them") after picking the looks from mocks; the owner saw the screenshots, with and without sprites, and confirmed the look and the FR-2 exception the same day ("looks good", "Yes, merge it").
Last updated: 2027-01-01
Owner: Phil
Related: [Livelier dashboard](dashboard-alive.md) (FR-11, the themes; FR-18, the night list), [Dashboard animation cost](dashboard-animation-cost.md) (the Admin animation levels), [the dashboard guide page](../guide/03-dashboard.md) (the theme list).

## Summary

Five themes join the eight the dashboard has, in the shape the HGSS and Ruby and Sapphire sets have: a two-game drift, one theme per game, and a night theme.

## Requirements

| ID | Requirement | Check |
|---|---|---|
| FR-1 | Five themes are added after Sapphire and before Christmas Pine in every theme selector: `dp-drift` "Diamond and Pearl", `diamond` "Diamond", `pearl` "Pearl", `platinum` "Platinum", `distortion` "Distortion World". | `theme.test.ts`; the Admin selectors in QA. |
| FR-2 | Each is a set of the same custom properties the existing themes set in `themes.css` (the table below), with no new property, rule, overlay or animation. One exception, 2027-01-01: the scoped rule for the four light headers, under [As built](#as-built-2027-01-01). | The reviewer reads the diff. |
| FR-3 | "Distortion World" is a night theme: the Night selector lists it with HGSS Dusk and Christmas Night before the rest (FR-18 of the dashboard spec). | `theme.test.ts`. |
| FR-4 | Accent text and header title text meet the contrast the existing themes are held to. | `dashboard-themes` writes `contrast.md` for every theme. |
| FR-5 | The Admin animation levels treat the new gradients and glows as they treat the existing ones. | `dashboard-themes`, which checks each level on each theme. |
| FR-6 | The guide's theme list names the five. | The reviewer reads the page against `theme.ts`. |

## The looks

From the owner's mocks of 2027-01-01. The colour values are the mocks' and are tuned for contrast in the build.

| Theme | Header | Card | Accent |
|---|---|---|---|
| Diamond and Pearl | a wide gradient drifting between diamond blue (`#2f7fc0`, `#9fdcff`) and pearl pink (`#ff9ec4`, `#d9679a`) through white and lavender; dark title | dark (`#16171d`) with a blue and a rose corner, drifting | `#8fd3ff`, second `#ff9ec4` |
| Diamond | ice blue to white (`#1c6aa6`, `#7cc8f5`, `#eaf8ff`); dark title | deep blue (`#061a2b` to `#0e3a5c`), drifting | `#7fd0ff` |
| Pearl | pink with a pale sheen (`#b5487c`, `#ff9fc6`, `#fff1f6`, `#e8c7f2`); dark title | deep rose (`#2a0b1c` to `#5a1d3d`), drifting | `#ffa9cb` |
| Platinum | icy teal and lavender (`#3f7f8c`, `#bfeef0`, `#f5fdff`, `#c9c6f2`); dark title. The owner chose this "frost" look over silver and gold ("platinum looks too much like HGSS") | deep teal to indigo (`#08171c`, `#123640`, `#1c2748`), drifting | `#7fe3e0` |
| Distortion World | near-black (`#18141d`) with a 2 px line of gold, red and violet under it, as HGSS Dusk has its line; pale gold title | near-black (`#120f16`) with two slow glows, red and violet, as HGSS Dusk has its two | `#c0392b` |

### As built (2027-01-01)

Colours that differ from the table, each for the 4.5:1 of FR-4:

- **Header ends.** The dark ends fail under the dark titles, so each is lighter: `#2f7fc0` is `#3f8fd0`, `#1c6aa6` is `#3f8ecb`, `#b5487c` is `#d06a98`, `#3f7f8c` is `#4f9fac`.
- **Accents.** Buttons draw near-white text on the accent, where the mocks' pale accents give 1.4 to 1.7. `--accent-500` is a deeper shade of the same hue: Diamond and Pearl `#1473b9`, Diamond `#0a75b2`, Pearl `#cc3270`, Platinum `#0c7c80`. The mock accent of Diamond, Pearl and Platinum is the end of the progress bar (`--accent-2`). Diamond and Pearl keeps its pink there, so its `#8fd3ff` is not used.
- **Distortion World** keeps `#c0392b`.

FR-2 has one exception: a rule for the four light headers (Diamond and Pearl, Diamond, Pearl, Platinum), scoped to `.card-header`. The mocks draw all header text in the dark title colour, but the themes' properties reach only the title, and the light text beside it vanished on the pale gradient. Inside those headers the counts, labels, buttons and the shiny count take the title colour, and the Admin connection pill is pale (`--card-header` `244 247 251`). The close and refresh buttons do not change colour on hover there. The owner confirms this from the screenshots before the merge to `main`.

| Theme | Button text on accent 500 / 600 / 700 | Title, lowest on the header | Connection pill label |
|---|---|---|---|
| Diamond and Pearl | 4.71 / 5.65 / 7.61 | 5.17 | 16.70 |
| Diamond | 4.69 / 5.70 / 7.65 | 5.00 | 16.43 |
| Pearl | 4.59 / 5.72 / 7.75 | 5.31 | 16.74 |
| Platinum | 4.78 / 5.76 / 7.62 | 5.53 | 15.70 |
| Distortion World | 4.83 / 5.99 / 7.85 | 12.70 | 7.15 |

Calculated from `themes.css`. `dashboard-themes` passed on the feature branch on 2027-01-01 (run `20270102-003839-dashboard-themes`): Midnight byte-equal to the base, a screenshot of the Recent, Admin and milestone windows per theme, and the animation levels. Its `contrast.md` reads `--card-header` from the root, so its "title on card-header" row will show about 1.6 on the four light themes. No text is drawn with that pair: the gradient covers the header, and the pill has its own pale ground.

Dated note, 2027-01-01: [header-text-readability](header-text-readability.md) replaced the rule for the four light headers with one rule for all themes. In these four headers the milestone name is bolder and the close and refresh icons change strength on hover; the other header colours are as above. `contrast.md` no longer has the "title on card-header" row: it is read from the colours drawn inside the header.

## Files

`PokemonDashboard/src/renderer/src/assets/themes.css`, `utils/theme.ts`, `utils/theme.test.ts`; `ShinyBotHunter/Dashboard/AdminService.cs` (its own theme list: an id not in it is loaded as Midnight after a restart) and `ShinyBotHunter.Tests/AdminServiceTests.cs`; `ShinyBotHunter.Qa/dashboard/dashboard-themes.spec.ts`; `docs/guide/03-dashboard.md`; `docs/specs/dashboard-alive.md` (FR-11's count and list, by a dated note, not a rewrite); `docs/specs/qa-automation.md` if the `dashboard-themes` row names the themes. One task.

## QA

`dashboard-themes`, which needs no emulator and no backend: its screenshot and contrast line per theme, and the animation levels. The owner looks at the five screenshots before the merge.

## Decided

- Platinum is the "frost" look, not silver and gold (owner, 2027-01-01: "platinum looks too much like HGSS", then "platinum frost").
- Built as mocked where the owner gave no answer: Platinum and Diamond both stay as drawn although they are the closest pair, the night theme is named "Distortion World", and there is one night theme for the three games.
