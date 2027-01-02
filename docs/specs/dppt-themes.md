# Spec: dashboard themes for Diamond, Pearl and Platinum

Status: Approved for build by the owner on 2027-01-01 ("go ahead and build them"), after picking the looks from mocks.
Last updated: 2027-01-01
Owner: Phil
Related: [Livelier dashboard](dashboard-alive.md) (FR-11, the themes; FR-18, the night list), [Dashboard animation cost](dashboard-animation-cost.md) (the Admin animation levels), [the dashboard guide page](../guide/03-dashboard.md) (the theme list).

## Summary

Five themes join the eight the dashboard has, in the shape the HGSS and Ruby and Sapphire sets have: a two-game drift, one theme per game, and a night theme.

## Requirements

| ID | Requirement | Check |
|---|---|---|
| FR-1 | Five themes are added after Sapphire and before Christmas Pine in every theme selector: `dp-drift` "Diamond and Pearl", `diamond` "Diamond", `pearl` "Pearl", `platinum` "Platinum", `distortion` "Distortion World". | `theme.test.ts`; the Admin selectors in QA. |
| FR-2 | Each is a set of the same custom properties the existing themes set in `themes.css` (the table below), with no new property, rule, overlay or animation. | The reviewer reads the diff. |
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

## Files

`PokemonDashboard/src/renderer/src/assets/themes.css`, `utils/theme.ts`, `utils/theme.test.ts`; `docs/guide/03-dashboard.md`; `docs/specs/dashboard-alive.md` (FR-11's count and list, by a dated note, not a rewrite); `docs/specs/qa-automation.md` if the `dashboard-themes` row names the themes. One task.

## QA

`dashboard-themes`, which needs no emulator and no backend: its screenshot and contrast line per theme, and the animation levels. The owner looks at the five screenshots before the merge.

## Decided

- Platinum is the "frost" look, not silver and gold (owner, 2027-01-01: "platinum looks too much like HGSS", then "platinum frost").
- Built as mocked where the owner gave no answer: Platinum and Diamond both stay as drawn although they are the closest pair, the night theme is named "Distortion World", and there is one night theme for the three games.
