# Milestone Amounts: Evolution Lines, Gender Rows and Resync

Status: Parts 1 to 3 implemented on `feature/milestone-evolution-coverage` (epic #1329), not yet on `main`. Written with the owner on 2026-12-24; his go-ahead 2026-12-25, relayed by the plan session. Part 4 is later and is not planned here
Last updated: 2026-12-25
Related: [Milestone builder rework](milestone-builder-rework.md), [Hide and autofill in the editor](milestone-editor-hide-and-autofill.md), [Count queries](count-queries.md), [Mock](milestone-evolution-coverage-mock.html)

## Summary

A Living Dex milestone asks for too many Pokémon. Each row is counted by itself, and the preset gives every member of an evolution family the size of the whole family: Weedle 3, Kakuna 3, Beedrill 3, nine catches for three Pokédex entries. The owner, 2026-12-24: "kakuna has 3 in living dex, but actually should only be two. It can only fulfill itself and beedrill, it cannot fulfill a a weedle spot."

This feature makes a milestone count an evolution line as one set of slots, lets a row require a gender for any species, and later brings the caught records in line with what the Pokémon have evolved into.

## What is wrong today

- `GoalPresets.Entries` set a Living Dex row's amount to the size of the whole family (fixed by #1330) for every member. The male-look rows and the Female Forms preset used the same count.
- `PhaseTarget.IsPhaseTarget` answered on the first row that matched the species (fixed by #1332). A female on a Female Forms milestone, and a male on a Living Dex milestone whose any-form row is full, were therefore never targets, though the milestone still needed them.
- "Is this row still short" was worked out in three places, each on its own row only (#1332 moved the first two to the one count; the card follows with #1333 and #1334): `PhaseTarget.IsPhaseTarget` (decides whether a shiny is a target; counts caught without a shiny filter), `MilestoneRows.Short` (decides whether the milestone is complete; shiny only), and `PhaseCard.tsx` (draws `caught/amount` from the counts it is sent).
- A row can require a gender only where the species has two looks, because the requirement is the form code and `GetFormCode` adds `;f` only then. Ruby and Sapphire show no female looks, so they have no gender rows at all.
- A caught record keeps the species it had when it was caught. After it evolves, the milestone still counts it as the old species.

## Part 1: Default amounts

A row's default amount is the number of Pokédex entries that species can fill: itself and everything it can evolve into, in that game. Weedle 3, Kakuna 2, Beedrill 1. The same rule replaces the family count on the male-look rows and in the Female Forms preset.

Nincada is 2, not 3: one Nincada gives both Ninjask and Shedinja.

The fix changes what the preset fills in for a new milestone. A milestone already saved keeps its stored amounts. Nothing re-seeds them: the owner, 2026-12-24, "Ill manually update them".

The evolution data is the one `GoalPresets` already reads, PKHeX's `EvolutionTree`. No new data file.

## Part 2: An evolution line is one set of slots

### The rule

The owner's cases, 2026-12-24: "a caught kakuna reduces the number of weedles need up to a maximum of 2", "Beedrill reduces both kakuna and weedle by one. But weedle cant be reduced by 3 from 2 kakuna and 1 beedrill. It needs to chain in order."

One rule gives all of them:

1. Each row has slots of its own: its amount, less what its next evolutions may cover. With the defaults that is one each: Weedle 3 − 2, Kakuna 2 − 1, Beedrill 1.
2. A caught Pokémon fills one slot: its own species' if one is open, otherwise one of a later evolution. It never fills an earlier one.
3. The most evolved are placed first, so a Beedrill takes the Beedrill slot before a Kakuna can.
4. A row's count is the number of filled slots among its own and its later evolutions'. The row is done when that reaches its amount.

The catches are placed so that they fill as many slots as they can; the order above decides between placements that fill equally many. This matters only where an evolution needs a gender: a female Kirlia stays a Kirlia when a male one is there to become the Gallade.

Hand-edited amounts get no rule of their own. The owner, 2026-12-25, on a line set to 1, 1 and 1: "it should work as it works for normal 3 2 1. Dont add special rules for a wierdly programmed milestone". So one Beedrill finishes that line.

An evolution counts even when the milestone has no row for it: a caught Beedrill counts for Kakuna and Weedle on a milestone that lists only those two (the owner, 2026-12-25).

| Caught | Weedle (3) | Kakuna (2) | Beedrill (1) |
|---|---|---|---|
| 1 Kakuna | 1/3 | 1/2 | 0/1 |
| 2 Kakuna | 2/3 | 2/2, done | 1/1, done |
| 1 Kakuna, 1 Beedrill | 2/3 | 2/2, done | 1/1, done |
| 2 Kakuna, 1 Beedrill | 2/3, one Kakuna spare | 2/2, done | 1/1, done |
| 3 Weedle | 3/3, done | 2/2, done | 1/1, done |

### The two directions, stated apart

The owner, 2026-12-24, on earlier catches completing later rows: it "is fine but we should have an explicit define how it works. And kakuna immediately counts but weedle only counts starting after 2 so its a bit different."

- **A later evolution counts for an earlier row at once.** The first Kakuna caught is 1/3 on Weedle, up to the cap (2).
- **An earlier catch counts for a later row only when it is spare.** The first Weedle fills Weedle's own slot and counts for nothing else. The second is spare and fills Kakuna's slot; the third fills Beedrill's. So one Weedle is Weedle 1/3, Kakuna 0/2, Beedrill 0/1; two Weedle are 2/3, 1/2, 0/1; three finish the line.
- A spare fills the nearest open slot first (Kakuna's before Beedrill's).
- **A spare Wurmple counts for nothing above it.** Which of Silcoon and Cascoon it becomes is fixed by the individual and the game never shows it, so the rows above are filled only by catching them. Silcoon and Cascoon still count for the Wurmple row at once. Only the first Wurmple counts on Wurmple's own row at its default amount: five are 1/5, and a second is not a target. A row lowered to 1 is finished by one Wurmple, or by one Silcoon. The same holds for Combee, whose males never evolve.
- **What a player cannot know, the count does not use,** even where memory holds it. The owner, 2026-12-25: "A human doesnt know the wurmple so we cant count it. Anything where a human wouldnt know counts like this." A gender is on the screen, so the gender-locked evolutions below are not such a case.
- Where the operator chooses the branch (Eevee, Gloom, Poliwhirl, Slowpoke, Clamperl), a spare fills any open slot among them. Where the evolution needs a gender (Combee, Burmy, Kirlia to Gallade, Snorunt to Froslass), a spare fills only a slot its gender can reach.

The branch points were proposed by the plan session and confirmed by the owner, 2026-12-24: "Yes that branch rule is fine".

A row links only to its next evolution. Beedrill reaches Weedle through Kakuna's slots and never directly, which is what keeps a Pokémon from being counted twice (the owner: listing both on Weedle "is gonna lead to a bug of over counting. Especially with overrides").

### One place that counts

One function on the server takes a milestone's rows and the file's caught Pokémon and returns each row's count. The three places above use it: what the bot treats as still wanted, whether the milestone is complete, and what the card draws. The card is sent each row's count and its split and no longer divides two numbers of its own.

### In the editor

Mock: sections 1 and 2 of the [mock page](milestone-evolution-coverage-mock.html). They are drawn loosely, not on the real editor's look.

- One switch on the milestone, "Later evolutions cover earlier ones". On when the Living Dex goal fills the rows. Off is today's behaviour, every row by itself, and is what every saved milestone has until someone turns it on.
- Amount stays editable on every row.
- A read-only "Covered by" on each row names its next evolution and the most it may cover. At amount 0 the default amount stands in for the row's, so Pidgeotto at 0 reads `Pidgeot, up to 1`; `Nothing` is left for a row by itself and for limits of 0.
- A grey line under it, shown whether the cell is open or closed, names the species before it when a spare one can fill this row: `+ spare Weedle` on Kakuna, `Spare Kakuna` alone on Beedrill, `Spare male Kirlia` on Gallade. There is none for Silcoon and Cascoon, nor when the earlier row's limit for this species is 0 or that row counts by itself. The server says which species and gender (`spareFrom` and `spareGender` of the defaults).
- Opening a row gives three choices: follow the evolution line; count this row by itself; or "My own limits", a cap for each species it evolves into next. A reset puts the amount and the limits back to the default; a saved row at 0 stays at 0, since a hidden evolution row and one set to 0 by hand look alike. A choice never changes the amount. The override is in the first version (the owner, 2026-12-24).
- A row left on the default stores nothing new. Only a row on "by itself" or "My own limits" stores its choice on the milestone.

Nincada's amount is 2, Ninjask covers up to 1, Shedinja up to 0. That is one named exception in the default amounts and caps; the counting rule has none, and a reset gives the same values.

At a wild place, the Living Dex goal also adds an any-form row for each later evolution that cannot be met there in either version, at amount 0 and with **Hide** ticked. At 0 it never holds the milestone open, and left on the default it changes no other row's count. A choice stored on a row at 0 counts: catches pass through it by its own limits, and its other slots come from the default amount (the owner, 2026-12-25: "the number to catch on that section being 0 shouldn't effect"). Of two rows of one species, one above 0 is read before one at 0. Shedinja gets none: only a Shedinja fills it. A Weedle and Kakuna route gets a hidden Beedrill row (the owner, 2026-12-25: "it should be hidden visually with Hide by default if that mon, ie beedrill cant be encountered on that route").

### On the card

Mock: section 3, drawn on the real card.

- The card keeps its header, columns and footer.
- The last column shows the row's count over its amount, covered slots included: `2/3`, `2/2`, `1/1`. Green and the tick mean the two numbers are equal, as today. Nothing is written under the number (the owner: "under the number looks clunky").
- A number that includes covered slots has a dotted underline, and hovering it shows the split: "0 caught · 2 from later evolutions". The owner chose the hover on the card, 2026-12-24.
- The column is no longer only "shinies caught of this species", so its heading changes. "Progress" is the proposal.

### What the count does not know

- A Wurmple's branch: see the rule above. A spare Wurmple is never counted as a Silcoon or Cascoon, and the guide page says so.
- Evolving is the operator's job. A row shown done by coverage means the Pokémon to fill it is in hand, not that it has been evolved.

## Part 3: A gender requirement on any row

The owner, 2026-12-24: "We also need a female requirement for gen3 and dppt requirement even if no form. As such we may want a male requirement as well for viewing sake. cause of breeding in those games."

- A row counts any gender, or requires Female or Male, for every species that has genders, in every game. For a species with two looks the gender row is the form row that exists today. In the editor, `+ ♀` and `+ ♂` buttons on the any-gender row add a gender row of its own at the end of the list, at amount 1; an existing row does not change its gender.
- A male row at amount 0 is "tracked, not required", which the card already draws.
- A caught Pokémon counts toward its species' Any row and toward its gender's row, as the male-look rows work today.
- The slot rule runs per gender: gender survives evolution, so a female Beedrill covers a female Kakuna slot.

Cost: every encounter row in Postgres already stores the gender, but `encounter_counts` is keyed by form code, which carries gender only for a two-look species. To show a gender row's encounter counts for a one-look species, that table's key gains gender. That is a migration on the production database, rebuilt from the encounter log with the bot stopped, and it goes in the release notes.

No preset adds a gender requirement. The owner, 2026-12-24: "Gender requirement outside of forms should not be default anywhere. Its something ill manually add in." The form rows presets fill today stay as they are.

## Part 4: Resync caught Pokémon to their current species (later)

The owner, 2026-12-24: "we should have a resync where we update the caught pokemon in mongo with their current species. (We should track original species id as well this might need a migration.) We can match resync by having logic to compare PIDs and the species id must be something it can evolve from. There is an edge case with shedinja. This can be a follow up feature."

- A caught record gains its original species beside its current one. Mongo needs no schema change; the existing records need a one-time backfill, original = current. That is a write to production data and waits for the owner's word at the time.
- A resync reads the Pokémon the save holds, matches each to a caught record with the same PID whose species it can have evolved from, and updates the record's current species.
- With Part 2 on, nothing else changes: an evolved Weedle is then a caught Kakuna and fills the Kakuna slot.
- Shedinja: it appears beside Ninjask from one Nincada. Whether it carries the Nincada's PID, so that one record matches two Pokémon, has to be read on a save before this part is planned.

Not worked out yet: where the current species are read from (party and boxes of the save, by which read), and what starts a resync (a button, or each Resume). Those are for this part's own planning, after Parts 1 to 3.

## Conditions

- No new package, store or tier. The evolution data is PKHeX's, already referenced.
- A milestone saved before this feature counts each row by itself, as it does now, until its switch is turned on. The one change is the target bug under "What is wrong today": it is fixed for every milestone, saved ones included (the owner, 2026-12-25: "Fix and fix it for all milestones"). With the switch on or off, a shiny is a target when any row it fills is still short.
- The bot's catch decision, the milestone's completion and the card read one count. A difference between them is a bug.
- The guide's milestone pages change in the same PRs as the editor and the card.
- Production: the `encounter_counts` migration and the original-species backfill are the only writes to production data, each named in the release notes and run on the owner's word.

## QA

- Hermetic tests hold the rule: every line of the table above, one and two Weedle alone, a spare Wurmple, a chosen branch (Eevee), a gender-locked evolution, Nincada, a row counted by itself, the switch off, and each of those per gender.
- Emulator QA at the end of the feature, through `Scripts\qa.ps1`: a scenario that seeds caught records on a QA copy and reads the card and the bot's target decision for a line; one for a female row on Ruby or Sapphire; the editor scenarios for the switch, an override and a reset.
- Part 4 gets its own scenarios when it is planned.

### Results (2026-12-25)

Eleven scenarios ran on `99490e1a`, on the owner's word, and all passed. Two runs were stopped on his word; the hunt each cut off ran again from its start.

- The feature's own: `hgss-milestone-line`, `rs-milestone-gender`, `hgss-milestone-editor`, `rs-milestone-seed`.
- Regressions: `hgss-static-milestone-seed`, `dashboard-themes` (against `0306c455`), `rs-wild-missed-count`, `hgss-milestone-complete`, `hgss-milestone-existing`, `hgss-wild-catch-resume`, `hgss-headbutt-anchor`.
- `EncounterCountsGender` was applied to the local QA database first: 11,680 encounters and 222 shinies before and after, in the log and in the counts.
- Found in the screenshots: with Covered by shown, the Admin window at its smallest width cut off the numbers in the Amount boxes. Fixed with a minimum width, and `hgss-milestone-editor` passed again with the fix.
- After the last change to the editor (#1361, rows at 0 and the spare line) `hgss-milestone-editor` ran once more on 2026-12-26 and passed, and its narrow screenshot shows the new line fits. The hunts were not run again after it.

Known gaps, none seen to fail:

- In the female-forms part of `hgss-milestone-line` no shiny male Ledyba appeared before the female it stopped for, so running from the look that is not needed was seen only in its Living Dex part, on females.
- No shiny female was met on Ruby or Sapphire, so a stop for a female row there was not seen. `rs-milestone-gender` stopped at a male for the male row, with the female row still short.
- The tooltip on a dotted number, in a counts window that was not clicked first, was not looked at. The scenario checks that the text is there.
- That a Save greys the editor's fields has no automatic test.
- That v0.1.10 and older do not start once a milestone stores the new fields was read in the code, not tried.

## Open questions

None. Answered 2026-12-24: earlier catches cover later rows, defined as above, with the branch rule as written; saved milestones are updated by hand; the split shows on hover on the card; no gender requirement by default in any game; the per-row override is in the first version.

## Changelog

- 2026-12-24: first draft, from the owner's messages of that day and the three mocks.
- 2026-12-24: the owner's answers to the five open questions written in; the two directions of the rule stated apart.
- 2026-12-24: the owner confirmed the branch rule; no open questions.
- 2026-12-25: the go-ahead; Parts 1 to 3 started.
- 2026-12-25: the owner's answers written in: an evolution with no row counts, and Living Dex adds it as a hidden row; no rule for hand-edited amounts; only the first Wurmple counts on its row; what a player cannot know is not used. A start check for a database that is behind was considered and dropped: "Unneeded overengineering". Also the placement on gender-locked lines, Nincada's one exception, and the target bug found in planning. The hidden rows are at 0, not at the default amount: at the default they needed rules of their own for a milestone shared by two versions and for the switch turned off.
- 2026-12-25: Parts 1 to 3 implemented; the QA results and known gaps written in.
- 2026-12-25: after the owner tried the editor: a row at 0 keeps its place in the line and its choice counts; the cell names the spare of the species before it; "My own list" is named "My own limits".
