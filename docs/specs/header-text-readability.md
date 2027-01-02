# Spec: readable header text on every dashboard theme

Status: Implemented (epic #1619; #1620, and the card text in #1630). The owner saw the screenshots of all thirteen themes with sprites and said "Yes, merge it" on 2027-01-02. `dashboard-themes` passed on the feature branch on 2027-01-01 (run `20270102-041636-dashboard-themes`): 555 contrast rows with a limit, none under it; the lowest text ratio is 4.54, the lowest icon 3.24. Midnight differs from the base in all three windows, logged and not asserted, as this feature changes it. Recorded without a limit and under 4.5: the red "missed" text on HGSS Dusk (3.15), Christmas Night (4.19) and Diamond (4.27), and Midnight's button text on its accent (4.47, unchanged by this feature). Approved for build by the owner on 2027-01-01 ("Go ahead"). The owner asked for it the same day ("some of the dashboard themes the game name or milestone name isn't very visible. we should consider improving the font readability of all themes").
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

2027-01-01, as built in #1630: FR-6's pixel check on Midnight is not made. The card text below the header changes too, so the run only logs what differs (see "Card text", "As built").

## Design

- One rule for all themes replaces the four-theme rule the DPPt themes added: inside `.card-header`, the two greys the header text uses resolve to the title colour. Midnight gets a title colour of its own (its current label grey), so the rule has a value on every theme.
  - 2027-01-01, as built: three greys, not two. The connection pill's URL uses `--n-600`, so it resolves to the title colour too.
- The shadow, the bolder title, the light-header number colour and the dot's ring are theme values read by that one rule, set only on the themes FR-3 and FR-4 name. They are new custom properties; nothing else reads them.
- The connection pill in the Admin header keeps a readable label on every theme, as it does on the four light themes today. Its ground is a fifth property, `--header-pill`, set on the five light headers: their dark title is unreadable on the theme's own `--card-header`, and redefining `--card-header` inside the one rule in terms of itself would be a cycle.

### As built (2027-01-01)

The properties are `--header-shadow`, `--header-weight`, `--header-number`, `--header-pill` and `--header-dot-ring`. The orchestrator's readings of the requirements, each to be seen by the owner in the screenshots:

- **Shiny count and number on the Ruby and Sapphire, Ruby, and Sapphire themes.** Gold there is about 3.3:1 and the main text colour about 4.3:1, so FR-2 wins over FR-1 and FR-4: both are white. The ✨ stays.
- **Icons.** They rest at opacity 0.8 and are held to 3:1 at rest, the WCAG limit for icons, not 4.5:1.
- **Icon shadow** (#1630). The close and refresh icons take the header's shadow on the four themes that have one; a button does not inherit it by itself.
- **The connection pill's URL** takes the title colour too. It used a third, darker grey.

Lowest contrast over every colour of the header, read from the built CSS on a static page in a headless browser with the scenario's own `headerRows`, without the shadow:

| Theme | Milestone name, game name, labels | Number | Shiny count | Icon at rest | Pill label and URL |
|---|---|---|---|---|---|
| Midnight | 6.20 | 15.89 | 11.33 | 4.49 | 6.20 |
| HGSS Gold and Silver | 5.52 | 5.52 | 5.52 | 4.15 | 16.71 |
| HGSS Dusk | 12.27 | 15.54 | 12.51 | 8.21 | 12.27 |
| Ruby and Sapphire | 4.61 | 4.61 | 4.61 | 3.25 | 9.85 |
| Ruby | 4.63 | 4.63 | 4.63 | 3.24 | 10.82 |
| Sapphire | 4.61 | 4.61 | 4.61 | 3.47 | 12.66 |
| Diamond and Pearl | 5.17 | 5.17 | 5.17 | 3.95 | 16.70 |
| Diamond | 5.00 | 5.00 | 5.00 | 3.80 | 16.43 |
| Pearl | 5.31 | 5.31 | 5.31 | 4.02 | 16.74 |
| Platinum | 5.53 | 5.53 | 5.53 | 4.06 | 15.70 |
| Distortion World | 12.70 | 16.13 | 12.94 | 8.44 | 12.70 |
| Christmas Pine | 8.23 | 8.89 | 6.59 | 5.75 | 8.23 |
| Christmas Night | 7.34 | 8.33 | 6.26 | 5.30 | 10.19 |

## What changes for the owner

- Midnight's game name gets brighter, so Midnight is no longer pixel-identical to today. `dashboard-themes` compares Midnight with `main`: for this feature its comparison covers the windows below the header only (FR-6). 2027-01-01, as built in #1630: no part of Midnight is compared as an assertion on this feature's run.
- On the themes where the icons changed colour on hover, they now change strength instead.
- On the Ruby and Sapphire, Ruby, and Sapphire themes the encounter number and the shiny count are white; the count was gold.
- The address in the Admin connection pill is brighter on Midnight and readable on every theme.

## Card text (added 2027-01-01)

The owner, after the header proposal: "wait i would check the text inside the cards as well", then "Yes, add it" to the mock of lifted greys.

Contrast of card text against the card at its worst colour (the lightest point of the card's gradient or glow, with the row tint on top), calculated from `themes.css` on `main` on 2027-01-01:

| Theme | Names and counts | Column headings and labels | Small grey text |
|---|---|---|---|
| Midnight | 17.06 | 6.65 | 3.58 |
| HGSS Gold and Silver | 10.08 | 4.54 | 2.92 |
| HGSS Dusk | 6.38 | 2.86 | 2.32 |
| Ruby and Sapphire | 12.36 | 5.54 | 3.57 |
| Ruby | 10.67 | 4.62 | 2.88 |
| Sapphire | 10.00 | 4.36 | 2.76 |
| Diamond and Pearl | 10.90 | 4.94 | 3.19 |
| Diamond | 8.78 | 3.99 | 2.58 |
| Pearl | 9.35 | 4.16 | 2.67 |
| Platinum | 9.71 | 4.35 | 2.78 |
| Distortion World | 10.11 | 4.48 | 3.64 |
| Christmas Pine | 10.76 | 4.90 | 3.18 |
| Christmas Night | 8.36 | 3.73 | 3.08 |

The labels fall short on seven themes and the small grey text on all thirteen. The coloured texts (green progress, red warnings, the gold of a shiny row) were not measured.

| ID | Requirement | Check |
|---|---|---|
| FR-7 | On every theme the two greys card text is drawn in are lifted: the small grey text ("tracked", "SV:", natures, hints) reaches 4.5:1 and the labels (column headings, "Phase:", "Rate:", the share) stay clearly above it, at about 5.5:1 or the value they have today if that is higher, against the card at its worst colour, the glow's centre included. White text, layout and fonts do not change. | `dashboard-themes`: FR-8's rows. |
| FR-8 | `dashboard-themes` reads the drawn colours of a label and of a small grey text in a milestone window and a Recent Encounters window and writes their ratio against each card colour, with the row tint, to `contrast.md`, and fails under 4.5. It also writes the ratios of the coloured texts, without failing on them. | The scenario itself. |
| FR-9 | The Admin window's grey text is lifted with the same two values; its forms and buttons do not change otherwise. | The screenshots. |

What changes for the owner: grey text is brighter in every window of every theme, most on HGSS Dusk, whose worst spot is the centre of its gold glow. Midnight's small grey text changes, so Midnight differs from today below the header too; its labels stay. The Midnight comparison of `dashboard-themes` therefore cannot hold for this feature's run at all: the run records the difference and the screenshots are the evidence, and from the next run on `main` it holds again.

A second task, after the header task: it changes the same theme file.

### As built (2027-01-01, #1630)

Two greys were not enough on three themes: the lifted label grey would have reached the brighter shades, so those move as well, to keep each shade brighter than the one before. This goes past the mock:

- **HGSS Dusk:** five shades move. The body text, the active Admin tab and the brightest grey rise with the two greys, so labels, body text and white end close together and differ mostly by weight and size.
- **Diamond and Christmas Night:** the body text shade (`--n-300`) moves too.

Midnight's and Ruby and Sapphire's labels keep their value.

On a shiny row the IV labels take the label grey (`.shiny-row` in `themes.css`): on the gold tint the small grey would be under 4.5:1 on twelve themes.

Lowest contrast per ground, calculated from `themes.css` over every colour of the card's gradient and the centre of each glow on its own:

| Theme | Small grey: card | IV label: row | IV label: shiny row | Small grey: Admin panel and inputs | Small grey: Location panel box | Label: card | Label: IV cell tint | Label: shiny row | Label: Admin panel | Label: footer |
|---|---|---|---|---|---|---|---|---|---|---|
| Midnight | 5.89 | 4.54 | 5.13 | 4.54 | 5.05 | 6.65 | 5.13 | 5.62 | 5.13 | 6.41 |
| HGSS Gold and Silver | 5.84 | 4.58 | 4.86 | 8.85 | 4.97 | 7.56 | 5.93 | 6.16 | 11.45 | 4.57 |
| HGSS Dusk | 5.53 | 4.54 | 4.72 | 7.75 | 7.90 | 6.72 | 5.51 | 5.65 | 9.41 | 9.90 |
| Ruby and Sapphire | 6.38 | 5.11 | 4.61 | 8.03 | 4.55 | 6.94 | 5.56 | 5.91 | 8.72 | 5.54 |
| Ruby | 5.53 | 4.58 | 4.70 | 8.35 | 5.20 | 6.76 | 5.60 | 5.78 | 10.21 | 5.98 |
| Sapphire | 5.72 | 4.57 | 4.74 | 8.91 | 5.38 | 6.99 | 5.58 | 6.03 | 10.89 | 6.79 |
| Diamond and Pearl | 5.96 | 4.70 | 4.64 | 8.49 | 4.58 | 7.08 | 5.59 | 5.95 | 10.09 | 6.17 |
| Diamond | 5.77 | 4.57 | 4.70 | 10.27 | 5.49 | 7.01 | 5.55 | 5.95 | 12.47 | 6.70 |
| Pearl | 5.69 | 4.56 | 4.68 | 9.54 | 5.37 | 6.95 | 5.57 | 5.84 | 11.65 | 6.59 |
| Platinum | 5.80 | 4.56 | 4.68 | 9.43 | 5.29 | 7.08 | 5.58 | 5.93 | 11.53 | 6.54 |
| Distortion World | 5.75 | 4.58 | 4.62 | 5.07 | 5.21 | 6.81 | 5.59 | 5.65 | 6.01 | 8.01 |
| Christmas Pine | 5.87 | 4.58 | 4.61 | 8.65 | 4.54 | 7.10 | 5.54 | 5.91 | 10.45 | 6.46 |
| Christmas Night | 5.93 | 4.54 | 4.58 | 5.78 | 6.65 | 7.07 | 5.41 | 5.89 | 6.89 | 7.69 |

"IV label: row" is the lower of the cell on a Recent row and the cell straight on the card. "Label: IV cell tint" is the ground of the table above, except on Midnight: its cell is opaque, and its 6.65 above is the plain card. No label is drawn there.

Corrections to what is written above:

- **Which grey draws what (FR-7).** "SV:", the level and the natures are drawn in the label grey, not the small grey. The small grey of a Recent window is the IV labels (HP, Atk and so on).
- **The small grey before the change** was lower than the table above shows, because the IV labels sit on a cell. On Midnight that cell is opaque and the grey was 2.76, not 3.58; on a shiny row's cell it was 1.97 to 3.00 over the thirteen themes.
- **Labels under 5.5:1.** HGSS Gold and Silver's footer is a bright gold, so "Phase:" and "Rate:" reach 4.57 there. Christmas Night's labels are about 5.4 at the peak of its glow on the cell tint. Midnight's are 5.13 on its opaque Admin panel, as before.
- **FR-9 gives way for one button.** The Dev Mode tab's Stop button used the small grey as its hover ground, which would have left white text on it at 2.90 on Midnight and 1.40 on HGSS Dusk. Its hover is now a darker shade.
- **The Midnight comparison.** On a base without this feature the run asserts nothing about Midnight's pixels: it logs each window that differs, keeps both pictures and says "not asserted". On a later base the whole windows are asserted again.

Known limit, the two glows of HGSS Dusk and Distortion World. FR-7 is measured with each glow on its own, but they overlap. With Gradients Off or under reduced motion they rest stacked for good; while they circle, they come back to that overlap once in each 30 s orbit and linger there. At the brightest point of the card:

| | HGSS Dusk, at rest and nearest | HGSS Dusk, farthest apart | Distortion World, at rest and nearest | Distortion World, farthest apart |
|---|---|---|---|---|
| Small grey on the card | 3.75 | 5.26 | 4.79 | 5.60 |
| IV label on a row | 3.64 | 4.67 | 3.98 | 4.51 |
| IV label on a shiny row | 3.44 | 4.51 | 3.91 | 4.50 |
| IV cell straight on the card (not drawn) | 3.20 | 4.35 | 3.93 | 4.59 |
| Label on the card | 4.56 | 6.38 | 5.68 | 6.64 |
| White on the card | 5.24 | 7.33 | 10.31 | 12.04 |

On HGSS Dusk that point is under 4.5:1 for small grey on the card for about 60 % of each orbit, and for an IV label on a row for about three quarters of it or more; on Distortion World only the IV labels are, for most of it. Greys cannot solve this: only weaker or separated glows do, which is the owner's call.

What `dashboard-themes` does not see: the true peak of Christmas Night's glow, which lies over the card's gradient (62 63 58; lowest small grey 4.54 there, calculated only), because the scenario lays each glow on the card's flat colour; and the real overlap of the two glows. For the two glow themes it writes rows with both glows at full strength on one point, without a limit, which is a little worse than the card ever gets.

## Files

`PokemonDashboard/src/renderer/src/assets/themes.css`, `assets/index.css` (the header rule and the title), `ShinyBotHunter.Qa/dashboard/dashboard-themes.spec.ts`, `docs/guide/03-dashboard.md` if it describes the header, `docs/specs/dashboard-alive.md` and `docs/specs/dppt-themes.md` (dated notes), `docs/specs/qa-automation.md` (the scenario's row), this spec. No component file, unless the planner finds a header text that the rule cannot reach. One task.

## QA

`dashboard-themes`, no emulator and no backend. Then screenshots of all thirteen themes with the real sprite folder, as made for the DPPt themes, for the owner to look at before the merge.

## Decided

Built as proposed where the owner gave no other answer with the go-ahead of 2027-01-01: Midnight changes (its game name, 3.34 today), and the four bright headers get the shadow, not darker reds and blues.
