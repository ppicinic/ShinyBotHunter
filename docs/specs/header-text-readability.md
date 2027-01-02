# Spec: readable header text on every dashboard theme

Status: Approved for build by the owner on 2027-01-01 ("Go ahead"). The owner asked for it the same day ("some of the dashboard themes the game name or milestone name isn't very visible. we should consider improving the font readability of all themes").
Last updated: 2027-01-01
Owner: Phil
Related: [Livelier dashboard](dashboard-alive.md) (FR-11, the themes; FR-14, the 4.5:1 contrast rule), [DPPt themes](dppt-themes.md) (the four light headers, which already draw header text in the title colour), [the dashboard guide page](../guide/03-dashboard.md).

## Summary

In a window's header, the game name, the labels and the icons are drawn in the greys chosen for the dark card body. On a gold, red or blue header those greys nearly vanish. This makes all header text follow the header's own title colour on all thirteen themes, and strengthens the milestone name where the header is bright or moving.

## Why: the measurements

Contrast of each header text against the header, at the worst colour of its gradient, calculated from `themes.css` on `main` on 2027-01-01. The rule is 4.5:1 (FR-14 of the dashboard spec).

| Theme | Milestone name | Game name | "Encounters:" label |
|---|---|---|---|
| Midnight | 6.20 | 3.34 | 6.20 |
| HGSS Gold and Silver | 5.52 | 1.14 | 1.06 |
| HGSS Dusk | 12.27 | 5.64 | 6.96 |
| Ruby and Sapphire | 4.61 | 1.23 | 1.91 |
| Ruby | 4.63 | 1.16 | 1.86 |
| Sapphire | 4.61 | 1.18 | 1.87 |
| Diamond and Pearl | 5.17 | 5.17 | 5.17 |
| Diamond | 5.00 | 5.00 | 5.00 |
| Pearl | 5.31 | 5.31 | 5.31 |
| Platinum | 5.53 | 5.53 | 5.53 |
| Distortion World | 12.70 | 5.80 | 7.15 |
| Christmas Pine | 8.23 | 2.63 | 4.04 |
| Christmas Night | 7.34 | 3.07 | 3.72 |

The game name fails on seven themes and the label on six. The milestone name passes everywhere, by little on the three moving Ruby and Sapphire headers.

## Requirements

| ID | Requirement | Check |
|---|---|---|
| FR-1 | On every theme, in every window's header (milestone, Recent Encounters, Pickup, Admin), the game name, the labels ("Encounters:", "6 shown"), and the close and refresh icons are drawn in the header's title colour. Numbers keep the theme's main text colour on a dark header and take the title colour on a light one. | `dashboard-themes`: the new contrast rows (FR-5) and the screenshots. |
| FR-2 | Every header text meets 4.5:1 against every colour of its header on every theme. | `dashboard-themes` asserts it from FR-5's rows. |
| FR-3 | Where the header is bright and the title is light (Ruby and Sapphire, Ruby, Sapphire, Christmas Pine), header text has a soft dark shadow. Where the header is light and the title is dark (the four DPPt themes and HGSS Gold and Silver), the milestone name is one step bolder. | The screenshots. |
| FR-4 | The close and refresh icons still show a hover: they rest slightly dimmed and go to full strength under the pointer, on every theme. The shiny count stays gold on a dark header and takes the title colour on a light one. The red connection dot has a thin light ring where the header itself is red or gold. | The screenshots; a hover is checked by hand. |
| FR-5 | `dashboard-themes` reads the drawn colours of the game name, the label and the title inside the header of a milestone window and writes their ratio against each header colour to `contrast.md`, and fails under 4.5. Today it reads the root values, which the header no longer uses. | The scenario itself. |
| FR-6 | Nothing outside a header changes on any theme: the rows, the footer, the Admin tabs and forms. | The screenshots below the header are pixel-equal to the base on Midnight; the reviewer reads the selectors. |

## Design

- One rule for all themes replaces the four-theme rule the DPPt themes added: inside `.card-header`, the two greys the header text uses resolve to the title colour. Midnight gets a title colour of its own (its current label grey), so the rule has a value on every theme.
- The shadow, the bolder title, the light-header number colour and the dot's ring are theme values read by that one rule, set only on the themes FR-3 and FR-4 name. They are new custom properties; nothing else reads them.
- The connection pill in the Admin header keeps a readable label on every theme, as it does on the four light themes today.

## What changes for the owner

- Midnight's game name gets brighter, so Midnight is no longer pixel-identical to today. `dashboard-themes` compares Midnight with `main`: for this feature its comparison covers the windows below the header only (FR-6).
- On the themes where the icons changed colour on hover, they now change strength instead.

## Files

`PokemonDashboard/src/renderer/src/assets/themes.css`, `assets/index.css` (the header rule and the title), `ShinyBotHunter.Qa/dashboard/dashboard-themes.spec.ts`, `docs/guide/03-dashboard.md` if it describes the header, `docs/specs/dashboard-alive.md` and `docs/specs/dppt-themes.md` (dated notes), `docs/specs/qa-automation.md` (the scenario's row), this spec. No component file, unless the planner finds a header text that the rule cannot reach. One task.

## QA

`dashboard-themes`, no emulator and no backend. Then screenshots of all thirteen themes with the real sprite folder, as made for the DPPt themes, for the owner to look at before the merge.

## Decided

Built as proposed where the owner gave no other answer with the go-ahead of 2027-01-01: Midnight changes (its game name, 3.34 today), and the four bright headers get the shadow, not darker reds and blues.
