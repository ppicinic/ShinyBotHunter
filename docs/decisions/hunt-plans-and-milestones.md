# Decisions: Hunt plans and milestones

Decisions about generated milestones, goals and hunt plans (epic #508). Project-wide decisions are in [global.md](global.md). Design: [spec](../specs/hunt-plans-and-milestone-builder.md); evidence: [research: the milestone builder](../research/milestone-builder.md), [research: the time mover](../research/time-mover.md).

---

## Existing milestones keep their stored data; nothing migrates at start-up

Status: Accepted
Date: 2026-11-24 (owner)

### Context
Production holds 20 hand-typed phases and every encounter logged under their names. Generated milestones replace the typing for wild locations, so the old phases could have been converted to the new model when the backend starts.

### Decision
A redeploy changes no stored data (FR-42, FR-42a). Every existing phase is read as stored and behaves as before: its species, amounts, form rows, counts, windows and targets. Moving one onto the generated data is a manual link, per phase and game file, which rewrites neither the phase nor the encounter log (FR-43).

### Consequences
- `Startup.cs` gains only the registrations of the two new DAOs, `MongoGameFileDao` and `MongoHuntPlanDao`; there is no start-up migration step.
- A game file can be part linked: hunts and the dashboard accept stored and generated milestones alike (FR-46).
- A stored phase has no anchor unless the operator sets one, so it cannot be a plan's destination until then (FR-35).

---

## A goal's preset is a dropdown that supplies the default amounts

Status: Superseded by [A milestone is a saved one, made from the game's data; its amounts are its own](#a-milestone-is-a-saved-one-made-from-the-games-data-its-amounts-are-its-own) (2026-11-27)
Date: 2026-11-25 (owner)

### Context
As first built (A5a, #516), a preset added the species the goal lacked and kept existing entries, so presets "did not stack" on a species. The owner: "Presets dont stack? I dont get what this means. That could be a dropdown that changes the default numbers."

### Decision
The preset is one choice per game file, picked from a dropdown, stored on the file, and it supplies the default amounts (FR-8, #582). Choosing another preset replaces every amount the owner has not edited by hand with the new preset's and keeps every hand edit (`GoalPresets.Change`, called from `PhaseMetadataController.ApplyPresetAsync`). This replaces A5a's "a preset adds species the goal lacks".

### Consequences
- `GameFiles` stores the file's `Preset` beside its entries.
- An entry can still be edited or removed by hand at any time.

---

## A planned hunt ends only when every milestone is complete

Status: Superseded by [A plan is a list of whole hunts with time rules, in its own tab and action](#a-plan-is-a-list-of-whole-hunts-with-time-rules-in-its-own-tab-and-action) (2026-11-27): a plan now runs until cancelled unless it is set to end once every shiny-hunt step is done
Date: 2026-11-25 (owner)

### Context
As first built (C3b, #550), a planned hunt ended when its default milestone was complete and no rule matched the hour, even if another rule's milestone was incomplete. The owner: "A hunt doesnt end until all parts are complete."

### Decision
A rule whose milestone is complete is skipped. When no rule matches the clock and the default is complete, the first rule in order whose milestone is not complete stands in for the default, whatever its times and weekdays. The hunt ends only when every milestone the plan names is complete (FR-34; #583, #593).

### Consequences
- A plan can hunt a rule's milestone outside that rule's hours.
- The owner named an exception, in his words: "A do nothing is potentially correct." A "do nothing until the rule's time" choice is not built. It is the first thing to add if hunting a rule's milestone outside its hours turns out wasteful.

---

## A Discord message when a hunt's milestone completes

Status: Accepted
Date: 2026-11-25 (owner)

### Context
A planned hunt works through several milestones, and nothing told the operator when one of them was done. The owner: "There should be a ping in discord if any hunt part completes."

### Decision
When a milestone a hunt is working on becomes complete for the game file, one message goes to the shiny log channel with the mention, naming the milestone and the game file (FR-34a, #584). A planned hunt also names the plan and what it hunts next, or that the plan is finished; a hunt with no plan sends it for its one milestone.

### Consequences
- Once per milestone per hunt. A milestone already complete when the hunt starts sends nothing.
- A failed send is logged in full and the hunt goes on.

---

## The counts card shows only what can be met now, the share under the name

Status: Accepted
Date: 2026-11-25 (owner)

### Context
As first built, the card had a Share column, dimmed rows at a zero share with their reason, and a footer line "NN % of encounters survive". The owner, on Route 32 · grass with a Repel on: "nota fan. the percentage can be below the mon. the greyed out rows can just not show. only show active mons." And on the footer line: "so we're basiaclyl showing that there are encounters that skip. no human would know this. should not be included. [...] either way i would remove it."

### Decision
Each row's share is drawn small under the Pokémon's name. A row whose share is zero now is not drawn. The "encounters survive" footer line is removed (#603).

### Consequences
- The reasons ("night only", "blocked by Repel", "needs Hoenn Sound") are shown nowhere on the card; the endpoint still gives them.
- A card without shares (a stored phase, a headbutt milestone, a file not seen since the backend started) draws every row.
- A Repel that blocks every species leaves the card's table with no rows.

---

## A form row is named "Species (Form)"

Status: Accepted
Date: 2026-11-26 (owner)

### Context
Ruins of Alph's card showed 28 rows all named "Unown". The owner: "Letter in parentheses. Example "Unown (A)". We may later add stuff like Giratina (Altered)".

### Decision
A milestone row for one Unown letter is named `Unown (A)` to `Unown (Z)`, `Unown (!)` and `Unown (?)` (#605). `Species (Form)` is the format for any later form name.

### Consequences
- Only Unown gets a form name now. An any-form row keeps the plain name.
- The Goals tab and stored phases keep plain names; the Goals tab shows the form code in its own column.

---

## A trainer's challenge on an HGSS walk is a Discord message and Waiting

Status: Accepted
Date: 2026-11-26 (owner)

### Context
On HeartGold and SoulSilver an unbeaten trainer who sees the player during a navigator walk (a plan's walk, the walk to an anchor, a heal trip and its return) starts a battle the bot does not fight. The owner: "A trainer block should be a discord ping and waiting state. I resume when i beat the trainer."

### Decision
The walk stops as a Ruby and Sapphire hunt stops on a trainer (#604; research #607, code #608, scenario #609). The challenge is recognised on the walk by script 3739 (`std_trainer_approach`). Nothing is pressed. One message is sent per stop, `A trainer battle started on <map>.`, with the map's internal name (`R30`). Waiting goes over the leg, and Resume, once the operator has won and the field is free, plans the leg again from where the player stands.

### Consequences
- A second unbeaten trainer on the same walk is a new stop with its own message.
- A one-time story scene on a walk (Route 32's "Wait up!" NPC; Lyra's gatehouse scene on map 97 on the SoulSilver save) is not a trainer stop: it ends in the navigator's timeout and a Waiting with no message. Whether it should share the stop is open for the owner.

## A one-time story scene on a walk is not a stop of its own

Status: Accepted
Date: 2026-11-26 (owner)

### Context
The trainer stop left one question open: whether a one-time story scene met on an HGSS navigator walk (Route 32's "Wait up!" NPC; Lyra's gatehouse scene on map 97 on the SoulSilver save) should send a Discord message and park in Waiting as a trainer's challenge does. Asked on 2026-11-26, the owner: "Leave as is".

### Decision
Nothing is built. Such a walk ends in the navigator's timeout and a Waiting with no message, as before.

### Consequences
- The operator plays a save past its one-time scenes before a hunt walks through them.
- The QA scenarios keep their workarounds: Route 32's anchor set on the save's tile (#602), and `hgss-plan-weekday ss` cancelled at midnight's walk line.

---

## A milestone is a saved one, made from the game's data; its amounts are its own

Status: Accepted
Date: 2026-11-27 (owner)

### Context
The owner tried the feature by hand on 2026-11-27 and rejected the generated milestones in the launch picker, the goal per game file and the Game files section's copy and link. His words, as the [rework doc](../specs/milestone-builder-rework.md) quotes them:

- "i should be able to create a milestone from seeded data. give it a name change if I like edit numbers if i see fit. then I save and use that in the bot launch."
- "if the bot control just has milestones from the game data its gonna be insanely maxed out. yeah there is way too many options based on game data and archive is in launch, I don't like."
- "i dont like the way its assigned to game with copy amounts. i should just be able to click a checkbox if it applies to a game or not."
- "the goal per game file makes no sense since custom milestones. i want to create a milestone based on the game data adjust the numbers with the preset, then modify and save."

This reverses "Wanted amounts are global per game file", decided on 2026-11-24 (the [spec](../specs/hunt-plans-and-milestone-builder.md)'s Decided list).

### Decision
There is one kind of milestone: a saved one. The game's data is only where a new one starts from. In the Milestone Editor, "New from game data" takes a location from one dropdown and a version filter, a preset fills the amounts, and the name and every row can be changed before Save; nothing is stored before Save. A saved milestone has game file checkboxes and an Archived flag in the editor, and the launch form lists only the saved milestones ticked for the bot's file and not archived. A milestone made from game data keeps its location, which gives the anchor, the shares, the markers and the Start checks.

The owner's answers of 2026-11-27: the caught counts stay global per game file ("yes the caught counts are global per game"), so a shiny caught on a file counts for that species in every milestone ticked for the file; one milestone per location, with markers; the data loads with a version filter ("I should be able to load the data and filter which version exclusives load."), and a species only one version has is marked with that version; and "Attach to a location" for the existing milestones.

### Consequences
- Defaults 1 to 5 and 11 of the rework doc, each the orchestrator's default, for the owner to correct:
  - 1: a milestone with no game file ticked is offered on every file.
  - 2: Archived is one flag per milestone.
  - 3: per-file hidden rows are gone: amount 0, or remove the row.
  - 4: a saved milestone's name is its key in the encounter log. As built, a saved milestone has no name input, so it cannot be renamed; a new one's name is free, and a name already taken is refused in the form.
  - 5: on a file of one version, a row only the other version has is not a target and does not hold completion back.
  - 11: the seeded read-only milestones can be ticked, archived and attached.
- The Goals tab named in "A form row is named "Species (Form)"" is gone.
- A `GameFiles` document written before the rework keeps its goal and picker fields; they are ignored on load, not migrated.
- It refines "Existing milestones keep their stored data": nothing migrates still holds, and the manual link is now Attach to a location, which writes only the milestone's location.

---

## A plan is a list of whole hunts with time rules, in its own tab and action

Status: Accepted
Date: 2026-11-27 (owner)

### Context
As first built, a plan was a Wild Encounter's default milestone and rules, edited inside the Wild Encounter form. The owner, as the [rework doc](../specs/milestone-builder-rework.md) quotes him: "i think plans needs to be the encounter modal and it's time rule. not where it hunts. we might want a plan editor as it own tab. it can even probably pick things like HGSS primo egg, etc. chained encounter. then we can just load a plan. and from a plan we can load a dashboard card." Before that: "maybe i want the plan to be like train or pickup mode ... im hunting only for a morning mon and want to do pickup battle mode to get items on other times." The mock was agreed with one correction, his words: "bot control should have the same options for a running bot, with plan as additional".

### Decision
A plan is a list of steps. A step is a whole hunt as Bot Control's form defines it, plus a time rule; one step is the default. Plans are edited in their own Admin tab, the Plan Editor. In Bot Control a running bot keeps every action it has, and "Plan" is one more action, taking a saved plan. A dashboard card can follow a plan's current step.

### Consequences
- Defaults 6 to 10 and 12 of the rework doc, each the orchestrator's default, for the owner to correct:
  - 6: "Plan steps on the first cut: Wild Encounter in all its modes, and Wait. The eggs follow the research (R5). Static and Chained Encounter are refused as steps with the reason until then." As built, the eggs are refused too, and all four with one sentence ([spec](../specs/hunt-plans-and-milestone-builder.md), What diverged 22).
  - 7: a party a step cannot run with is refused at Start with the reason, named by the step.
  - 8: on returning to a training step the level target carries on; a complete step is skipped.
  - 9: a plan runs until cancelled unless it is set to end when every shiny-hunt step is complete.
  - 10: saved plans in the old shape are dropped.
  - 12: "Plan" is HGSS only, and Ruby and Sapphire cards carry no markers.
- Open, the owner's, in the rework doc's words: "may a plan save the game by itself when it arrives at an egg step? Without it the egg hunt's reset undoes the wild step's levels and Pickup items."
- From #619's plan: a switch happens only at the hunt's decision, between encounters, never in a battle or a heal trip; Pickup items are not collected at a switch. The owner confirmed it, to the orchestrator, 2026-11-27: "a cancel from a plan switch should only happen when returning to the field."
- A step complete in a run is skipped until the next Start.
- The anchor reach check at Start (FR-35) is dropped (binding answer 4 on #619): an anchor with no path parks at the walk. The orchestrator's, for the owner to correct.
- `Plans` replaces `HuntPlans`, which nothing reads.
- It refines "A Discord message when a hunt's milestone completes": the message names the milestone and the game file only, not the plan or what comes next.

---

## The counts card: markers, the hidden-now row, counts in the header, no footer

Status: Partly superseded by [2026-11-28: the counts card, corrected by the owner](#2026-11-28-the-counts-card-corrected-by-the-owner) (2026-11-28): the markers on the card, the hidden-now row, the header counts and "not live" are withdrawn
Date: 2026-11-27 (owner)

### Context
The owner, as the [rework doc](../specs/milestone-builder-rework.md) quotes him: "i want markers. its really confusing cause you have AM and PM cards and it looks like you've done it manually." And: "I wanted to remove the footer and have the encounter rate be below the pokemon name in the Name column."

### Decision
Each row carries a marker for when it can be met (morning, day, night, or all day), where some row of the location is met at some times only. The share is under the Pokémon's name for every milestone with a location. The footer is removed. As the orchestrator's default, for the owner to correct: the phase count, the encounters per hour and "not live" move to the card's header, and the rows hidden now are one dim last row of the table ("2 more at night: Hoothoot, Spinarak").

### Consequences
- It refines "The counts card shows only what can be met now, the share under the name". Its consequence that a card for a file not seen since the backend started draws every row still holds for a location whose slots depend on the time of day, drawn with no shares, except a row only the other version has.
- A row for one Unown letter is named `Unown (A)` on the card again (#634), as "A form row is named "Species (Form)"" decided, where only Unown gets a form name; every other row shows the species name, a female or male form row with its symbol, and the Milestone Editor shows and saves the plain name.
- A row only the other version has at the location is not drawn on a game file's card, nor named in the hidden row (#639); the Milestone Editor still shows it. The orchestrator's default, for the owner to correct.

---

## 2026-11-28: the counts card, corrected by the owner

Status: Accepted
Date: 2026-11-28 (owner)

### Context
The card as built for "The counts card: markers, the hidden-now row, counts in the header, no footer" (R4, #616) moved Phase and Rate to the header, put time-of-day markers on the rows, named the rows hidden now in a dim last row and showed "not live". The owner, to the orchestrator, 2026-11-28:

- "why is the encounters phase and rate at the header now. i didn't say to remove the footer. i just said to remove that new thing you added from the fotoer."
- "you also added these time of day labels and more at night, I dont need that shit. i just want the current active encounter rates and current visible pokemon for the current time."
- Of the proposed mock: "the proposed mock is what i want."

### Decision
The card's header holds the game file, the milestone, Encounters and the shiny count. Its rows are only the Pokémon that can be met now, each with its current share under the name; a row that cannot be met now is not drawn and appears when its time comes. The footer holds Phase and Rate, as before this feature (#644, PR #645; #647, PR #648).

### Consequences
- Withdrawn: the orchestrator's default that removed the footer and moved Phase and Rate to the header; the time-of-day markers on the card; the hidden-now row ("2 more at night: ..."); "not live". The shares note is not back in the footer.
- Nothing on the card tells a running hunt from a stopped one; the card keeps the rows and shares of the time of day it last saw.
- The time-of-day markers stay in the Milestone Editor's rows (`PhaseEditorTab.tsx:424`, `:648`).
- Stands: the share under the name, a row not meetable now not drawn, a row only the other version has not drawn (#639), an Unown letter row named `Unown (A)` (#634).
- The backend's `HiddenUntil` is deleted (#648). `live`, `timeOfDay`, `hiddenNow` and the location rows' `times` remain on `phaseinfo`; the editor reads `times`.
- From the end-of-feature QA (#642, PR #643): an open card re-reads every open milestone on the polling interval, with or without a location, so "Attach to a location" reaches an open card within one interval.

## 2026-11-29: a plan saves at the anchor for the soft-reset hunts; a follow-up feature

Status: Accepted; built, for Primo's egg only, by [2026-12-01: the static encounters are one action; Primo's egg is a plan step that saves on its anchor, the Sinjoh trio is not](#2026-12-01-the-static-encounters-are-one-action-primos-egg-is-a-plan-step-that-saves-on-its-anchor-the-sinjoh-trio-is-not) (2026-12-01)
Date: 2026-11-29 (owner)

### Context
The rework left one question to the owner: "may a plan save the game by itself when it arrives at an egg step? Without it the egg hunt's reset undoes the wild step's levels and Pickup items." Until it was answered, the eggs were not plan steps.

### Decision
The owner, to the orchestrator, 2026-11-29: "Yeah we should save at the anchor for eggs and static encounters. The exception is togepi cause its a story progression so its forced. But primo egg slugma should be consolidated with dppt trio as a static encounter. We can manually create 4 milestone data for that and we set the anchors since we know them saving on the anchor at the start since it requires soft reset. This can be a followup feature. What we have for now might be fine."

### Consequences
- Nothing is built in the hunt plans feature (epic #508); it ships with Wild Encounter and Wait as the only plan steps.
- The follow-up feature starts as its own feature doc, written with the owner. The orchestrator's reading of his words, to be confirmed there: the Primo egg (Slugma) hunt is handled as a static encounter with the Sinjoh Ruins trio (Dialga, Palkia, Giratina); those four get hand-written milestone data with known anchors; a plan step for one of them saves on its anchor at the start, because the hunt soft resets; Togepi's egg is the exception and is not part of it.
- #614 (the research on plan steps of other hunt types) is the follow-up's first task, not this feature's.

## 2026-11-29: every row from the game, and a Hide tick

Status: Accepted
Date: 2026-11-29 (owner)

### Context
The owner tried the feature tip by hand on 2026-11-29. His words, as the [spec](../specs/milestone-editor-hide-and-autofill.md) quotes them: "the living dex is wrong. it should be living dex, but where there is female/male variants it should be male. There is some caveats. like zubat and golbat, have a male form, but crobat doesn't so we'd have 3 zubat no form, 2 male and 0 female." And: "there is no way to keep and entry and just have a checkbox whether its shown or hidden. I want a checkbox that if checked is hidden on the active card. Default is unchecked. Actually we should have all entries from game data, and the mode would set which ones are hidden. Like in female version we would hide zubat no form as its redundant, but in living dex we keep all. in version exclusive we'd hide all gender forms and keep the no form one." And: "These fixes should require minimal new QA."

### Decision
"New from game data" seeds every row the location gives: each species' any-form row and, on HeartGold and SoulSilver, for a species with two looks, a Male row and a Female row after it; Unown is 28 letter rows under Living dex and one any-form row under the other presets, as before. The preset sets each row's amount and its Hide tick, by the spec's preset table. A stored milestone row gains Hidden, false when absent; a ticked row is not drawn on the counts card and counts exactly as before.

### Consequences
- It refines "A milestone is a saved one, made from the game's data": its default 3, "per-file hidden rows are gone: amount 0, or remove the row", still holds for a game file; Hide is one flag per row of the milestone, for the card only. A hidden row with an amount above 0 is still a target.
- No migration: a stored row without Hidden reads as shown, and false is not written, so production's milestones are unchanged.
- Version exclusives keeps the rule it had: a species in this version's tables and in none of the other's, over the whole game.
- Ruby and Sapphire seed any-form rows only.

## 2026-11-29: location labels

Status: Accepted
Date: 2026-11-29 (owner)

### Context
The owner, 2026-11-29: "I would prefer - instead of ·" and "also capitalize Grass, Surf, Cave, Headbutt, Old Rod, etc."

### Decision
A location's name is `<place> - <Kind>`, the kind capitalised: Grass, Cave, Surf, Old Rod, Good Rod, Super Rod, Rock Smash, Headbutt. It is the one name in the location dropdown, the "Location:" line, a new milestone's prefilled name, refusals and log lines. The dropdown's group headings are capitalised the same way.

### Consequences
- A saved milestone's own name is never rewritten: one saved as "Route 32 · grass" keeps it.
- The dropdown still groups by modality, so the land locations are under Land.
- Dated history in the docs keeps the names it was written with.

## 2026-11-29: the launch form fills itself and edits win

Status: Accepted; partly superseded by [2026-11-29: the anchor is set in the Milestone Editor and stored on the milestone; headbutt trees are picked per game file](#2026-11-29-the-anchor-is-set-in-the-milestone-editor-and-stored-on-the-milestone-headbutt-trees-are-picked-per-game-file) (2026-11-29): the fill now reads the anchor set on the milestone, not a file's replacement, in Bot Control and the Plan Editor alike, and the refusal reads `<location>: no hunting spot; choose Run or Spin.`
Date: 2026-11-29 (owner)

### Context
The owner, 2026-11-29: "if i select a milestone attached to a location in plan editor (or even bot control) it should automatically set the encounter type and x/y range. since I don't know it. this should work even if I talk an existing milestone and attach it to a location." Asked whether the filled fields are greyed out: "Keep editable". Asked whether an edit wins at Start: "yes edits win".

This supersedes the orchestrator's decision at B2's plan review (2026-11-25), recorded in the [spec's changelog](../specs/hunt-plans-and-milestone-builder.md#changelog): "the anchor decides Run or Spin and the range, over the form's choice". No section of this file recorded that one.

### Decision
Picking a milestone in Bot Control's Wild Encounter form, or in a Wild Encounter step of the Plan Editor, sets Encounter Type and the X and Y range from its spot: Headbutt at a headbutt location; else Spin when the spot has no range, else Run with its range. The fields stay editable. At Start a sent Encounter Type is used as given, ranges included; a request or step with no Encounter Type, on a milestone with a location, is hunted with the location's values. The tile and facing always come from the anchor.

### Consequences
- Bot Control fills from the file's anchor (its replacement, else the generated spot), also for a milestone with no location that has an anchor set on the file. The Plan Editor has no game file, so it fills from the generated spot and stores a step's type and ranges only when one of them differs from that fill; an untouched step follows the location, so a file's replacement and a headbutt tree chosen by trainer ID apply to it.
- A located milestone with no spot and no Encounter Type is refused at Start: `<location>: no hunting spot on this file; choose Run or Spin.`
- A plan step saved before this change whose type and ranges equal the generated spot loses them on an untouched re-save, and then follows the location.
- The amber line on Bot Control's card, "The anchor decides Run or Spin and the range ...", is gone.

## 2026-11-29: surf hunting spots generated; the surf hunt parked

Status: Accepted; the surf hunt (S-3, #660) parked; partly superseded by [2026-12-28: rods are hunted on HGSS and have generated spots](#2026-12-28-rods-are-hunted-on-hgss-and-have-generated-spots) (2026-12-28): the rods are no longer unchanged on HGSS
Date: 2026-11-29 (owner)

### Context
The owner, 2026-11-29, on the 63 HGSS surf locations that had no hunting spot: "Surf is obvious its the same as grass. It can be done if we consider the surf capability on pathfinding." "Surf works on hgss if it wasnt fucked up". "Assume it works and add the anchors. Even if it doesn't work that doesnt mean the anchors are wrong."

H7's plan (#660) then found that the HGSS navigator never searches with Surf: it passes an empty capability at all three route searches, the pathfinder's Surf step is a timed macro with no byte gate, nothing builds the capability from the party and the badges, and no QA save has the Fog Badge with a Surf user. The owner, 2026-11-29: "Park it".

### Decision
`--generatemilestoneshgss` gives each HGSS surf location a spot on its water by the land rule, with Surf allowed in the route search; 53 of the 63 have one. Hunting there (S-3, H7) waits for phase P3 of the [pathfinder spec](../specs/pathfinder-maps-flags-hms.md) (FR-8 to FR-11); H7's plan on #660 stands for then.

### Consequences
- A surf location keeps "no hunt yet" at Start. It now shows a generated anchor on Bot Control's card and fills the form, which Start still refuses.
- It refines the orchestrator's 2026-11-25 decision in the spec's changelog that surf anchors are deferred: the spots exist, the hunt is deferred.
- It is not part of epic #508's remaining work, and the end QA has no surf scenario.
- Ruby and Sapphire, the rods and Rock Smash are unchanged.

## 2026-11-29: sound entries in the game data

Status: Accepted
Date: 2026-11-29 (owner)

### Context
Until now a land location's Hoenn Sound and Sinnoh Sound slots were part of its one entry: the sound species were rows of a milestone made there, shown as "needs Hoenn Sound" or "needs Sinnoh Sound" and counted as off (the main spec's FR-30). The owner, 2026-11-29, as the [spec](../specs/milestone-editor-hide-and-autofill.md#sound-entries-in-the-game-data-added-2026-11-29) quotes him: "sound species I think should be its own game data entry in its own section (unsure if sound applies to more than grass) but probably something like Route 32 - Grass - Sinnoh Sound". On reading whether the radio is playing: "this is something we can add later, but the game data entries should be now."

### Decision
Each HGSS land location gains a Hoenn Sound entry and a Sinnoh Sound entry, "<place> - <Kind> - Hoenn Sound" and "- Sinnoh Sound", whose slots 2 to 5 are that sound's species. They are listed in the location dropdown in two sections of their own, after the plain ones. The plain entry no longer has the sound species. A milestone at a sound entry is hunted as its plain entry is, from the same spot. Attaching a milestone to a sound entry is the operator saying the radio is tuned: the bot neither tunes the radio nor reads it.

### Consequences
- The entries are made when the game data loads, from the sound slots already in it; the generator and the data file are unchanged. Their ids are `<map>-<modality>-hoennsound` and `-sinnohsound`.
- A saved milestone at a plain entry keeps its sound species' rows. They still count and completion is unchanged; on the card they are now drawn with no share, where before they had a zero share and were not drawn.
- The "needs Hoenn Sound" and "needs Sinnoh Sound" reasons are deleted.
- Reading the playing sound, and tuning the radio, are a later feature. Whether a tuned sound keeps playing through a run of encounters and a walk is not known.
- Ruby and Sapphire, and every other kind of location, are unchanged.

## 2026-11-29: the hunting spot rule

Status: Accepted
Date: 2026-11-29 (owner)

### Context
The generated spot was the longest run, left-right before up-down only at equal length, with the route cost to a Pokémon Center breaking ties inside the longest group (the [main spec](../specs/hunt-plans-and-milestone-builder.md)'s FR-19, as built on 2026-11-24). The owner, 2026-11-29, trying the build, as the [spec](../specs/milestone-editor-hide-and-autofill.md#the-hunting-spot-rule-left-right-first-then-nearest-added-2026-11-29) quotes him: "something is wrong with the anchor points. route 30 has a 3 x range but the anchor set is Y. we should be prefer X as it lags less, there is also an option much closer to the pokemon center. a shorter x range closer to the pokemon center beats a longer x range or a y range." On #676, on whether a spot may be a 7-tile stretch of a longer run: "we should maximize the stretch distance of course to limit turns, but the stretch should be closest to the pokemon center, not the center."

### Decision
A generated HGSS land or surf spot is a whole maximal run. Left-right runs come before up-down ones: first left-right of range 3 or more, then left-right of range 1 or 2, then up-down in the same two tiers. In the first tier that has a run that qualifies, the run whose tile nearest a Pokémon Center is cheapest wins, whatever its length; a longer run breaks a tie. A spin spot only where there is no run. The owner confirmed on 2026-11-29 that a left-right run always wins over an up-down one, whatever the distance: "yes left-right always wins. we discussed this".

### Consequences
- It supersedes "the longest run wins" of FR-19 and of the research doc's "Generated land anchors (2026-11-24)", whose numbers are kept there as before H10.
- Every generated spot is now left-right: land 71, surf 53. 49 land and 40 surf spots moved. Route 30 is (556, 376), range 4; Route 32 is (457, 391), range 3.
- Route 32 surf's nearest tile costs 132 where the old up-down run's cost 119; that is the rule, not a fault.
- Headbutt stands, Ruby and Sapphire spots and an anchor set on a milestone are unchanged.

## 2026-11-29: the anchor is set in the Milestone Editor and stored on the milestone; headbutt trees are picked per game file

Status: Accepted; partly superseded by [2026-11-29: headbutt runs from a chosen tree or the tree the bot faces](#2026-11-29-headbutt-runs-from-a-chosen-tree-or-the-tree-the-bot-faces) (2026-11-29): the automatic tree at Start for a file with no choice is withdrawn
Date: 2026-11-29 (owner)

### Context
The operator's anchor was stored per game file and set from Bot Control's card (the main spec's FR-22). The owner, 2026-11-29, as the [spec](../specs/milestone-editor-hide-and-autofill.md#set-anchor-in-the-milestone-editor-added-2026-11-29) quotes him: "Set anchor is clunky in bot control. it should be in milestone editor. in milestone editor i should be able to select an active bot and click set anchor there and permenantly set it to the milestone. this should only save to milestone not the raw game data to consume from." Of the mock: "move it to the bottom below the pokemon list." then "yes, spec it". On headbutt: "i dont think there should be anchors for headbutt, or we should have all anchors and when we click a game to set the anchor it filters which ones are available." Asked which, he chose to pick from a filtered list.

### Decision
A saved milestone holds one anchor of its own, for every game file that hunts it: set in the Milestone Editor's Anchor section from where a chosen active bot stands, with Run left-right, Run up-down or Spin and a range, and cleared there, each saved at once. Start uses it before the generated spot, with or without a location, and so do the fill and Bot Control's anchor line. Bot Control keeps the line and loses its buttons. At a headbutt location there is no free anchor: the operator picks one of the location's trees for each game file from a list filtered by that file's trainer ID, and a file with no choice gets the automatic tree at Start, as before.

### Consequences
- It supersedes FR-22's per-game-file anchor. The `GameFiles` store, its routes and its DAO are deleted; an anchor already set on a file is not carried over.
- A tree choice is stored by its index in the location's tree list. It is dropped when the milestone's location changes, and an index left with no stand is refused at Start: `<location>: tree n chosen for FILE has no stand; choose another in the Milestone Editor.`
- The anchor is read when Start builds the hunt, so one set or cleared during a run applies from the next Start.
- A Set or attach landing inside a Save can leave the in-memory milestones and Mongo disagreeing until a restart; the editor disables Set and Clear during a Save, and Save during either.
- The refusal for a step with no Encounter Type and no spot reads `<location>: no hunting spot; choose Run or Spin.`
- The orchestrator's defaults, for the owner to correct: one anchor per milestone for every file except headbutt; an immediate save; the direction and range chosen in the editor; a milestone with no location can have one; no carry-over of file anchors; the automatic tree stays when none is picked (withdrawn 2026-11-29 by the owner, see below).

## 2026-11-29: headbutt runs from a chosen tree or the tree the bot faces

Status: Accepted
Date: 2026-11-29 (owner)

### Context
The section above kept the orchestrator's default that a game file with no tree picked gets one chosen automatically at Start from its trainer ID. The owner, 2026-11-29, as the [spec](../specs/milestone-editor-hide-and-autofill.md#set-anchor-in-the-milestone-editor-added-2026-11-29) quotes him: "headbutt can run if standing at a tree or a tree is selected."

### Decision
A Headbutt Start at a headbutt location runs in two cases only:
- a tree is chosen for the bot's game file, and the bot walks to its stand;
- no tree is chosen, and the bot faces one of the location's trees, which it headbutts where it stands.

Otherwise Start is refused before any press, in one sentence. A plan step at a headbutt location needs a chosen tree, since a plan walks between its steps. Nothing is chosen from the trainer ID at Start; only the Milestone Editor's tree list reads it, as advice for the pick. A milestone with no location is unchanged.

### Consequences
- E-11's automatic choice, the orchestrator's default, is withdrawn, and its code is deleted.
- The refusals: `<location>: no tree is chosen for <file> and the bot is not facing one of its trees; choose a tree in the Milestone Editor or stand facing one.` and, for a plan step, `<location>: no tree is chosen for <file>, and a plan walks between its steps; choose a tree in the Milestone Editor.`
- The editor's line, its Clear message and Bot Control's line speak of the tree the bot is facing, not of an automatic tree.
- The owner's other words of that day, on short runs: "a 2 range is better than spin, even a 1 range is." This confirms R-2's order (a left-right run of range 1 or 2 comes before a spin) and needs no change.
- The orchestrator's reading, not the owner's words: on Ruby and Sapphire every generated spot stays a spin, and the left-right rule of "2026-11-29: the hunting spot rule" is HGSS only.

## 2026-12-01: the static encounters are one action; Primo's egg is a plan step that saves on its anchor, the Sinjoh trio is not

Status: Accepted; built on `feature/static-encounters` (epic #699), not yet run on an emulator
Date: 2026-11-30 (owner), built 2026-12-01

### Context
The section "2026-11-29: a plan saves at the anchor for the soft-reset hunts" left the follow-up as its own feature, with the orchestrator's reading of the owner's words to be confirmed there. The [static encounters spec](../specs/static-encounter-milestones.md) was written with the owner on 2026-11-30. On plan steps he said: "Yes as part of a plan should be allowed." He confirmed the spec's defaults: they "all look fine".

### Decision
Dialga, Palkia, Giratina and Primo's Slugma egg are one action, `Static Encounter`, whose four choices are hand-written locations of the game data, each with its anchor. Every Run of it, a plan's step or not, walks to the anchor, turns, and saves once there with a save gated on the bytes it writes; a shiny is saved the same way before it is recorded. Only an encounter that can be walked to can be a plan step: Primo's egg is one, the trio is not.

### Consequences
- The 2026-11-29 reading "a plan step for one of them saves on its anchor" holds for Primo's egg only. The Mystri Stage has no walking connection to Johto and its hunt needs a party of one Arceus, so a plan with a Sinjoh step is refused when saved, and the Plan Editor greys the three choices.
- The save at the anchor is not a plan's own step: it is the action's start, standalone too, so the operator no longer saves on Primo's tile by hand.
- A Primo step walks in as a wild step walks to its anchor, through the orchestrator, so a battle on the way is fled and logged under the step's milestone (#704, the orchestrator's answer 2). The party is read on arrival, and a full party parks the step before anything is saved.
- The plan is asked only after a cycle's soft reset, never while an egg is in the party, so a rule can start up to one cycle (about 14 minutes) late.
- A Primo step whose milestone is complete on the game file is never begun, since the game gives the egg once per save.
- Existing hand-typed milestones for the four are attached to their locations by hand; nothing stored is migrated.

---

## 2026-12-01: a headbutt milestone's card shows shares for the tree hunted

### Context
The 2026-11-25 card decision lists a headbutt milestone among the cards without shares, because nothing told the card which kind of tree a file hunts. Since the tree is chosen per game file or faced at Start, the kind can be worked out from the trainer ID ([headbutt shares on the card](../specs/headbutt-shares-on-card.md), epic #730; the owner, 2026-11-30: "dynamically doing the trainer id lookup when running the bot is better").

### Decision
A Headbutt Start reads the trainer ID once and works out the kind of the tree it will hunt. The card of the milestone at that place shows that kind's shares and does not draw a species the kind does not give. Nothing is stored.

### Consequences
- A headbutt Run is refused when the trainer ID cannot be read or fails its cross-check, where before it read no ID.
- The shares last until the backend restarts or another hunt runs on the file (any hunt elsewhere, a grass hunt included); the card then draws every row with no shares until the next headbutt hunt at the place.
- A second headbutt milestone at another place on the same file gets no shares from this hunt.

---

## 2026-12-28: rods are hunted on HGSS and have generated spots

Status: Accepted
Date: 2026-12-28 (owner)

### Context
The [fishing hunt](../specs/fishing-encounter.md) (epic #1458) makes the Old, Good and Super Rod locations of HeartGold and SoulSilver huntable, so each needs a tile to stand on and a way to face. The owner, 2026-12-28: fishing anchors are generated, not set one by one, and a spot that fails the walk check still gets its anchor.

### Decision
`--generatemilestoneshgss` gives each HGSS rod location an anchor and a facing. A stand is a floor or grass tile of the location's own maps, outside trainer sight and sign tiles, with water beside it; the facing is toward that water. The pick, in order:

1. Reached with no HM: the floor stand with the cheapest walk from a Pokémon Center and back, else the cheapest grass one.
2. Reached with every HM: floor, then grass, the same way.
3. Without the walk check: the first floor stand in reading order, else the first grass one.

An anchor set by the operator still wins.

### Consequences
- For each rod, 38 locations have a stand reached with no HM, 12 one that needs HMs and 7 one without the walk check. Route 4 has none for any rod, and Mount Silver's upper mountainside none for the Good and Super Rod: neither has floor beside water.
- The navigator walks with no HMs, so the 12 are hunted only when the bot already stands there. The pathfinder's gaps behind the 7 are on #28.
- Only a rod location's entry has a facing in the game data; a generated land spot still keeps the facing the bot has at Start.
- Ruby and Sapphire's rods, and Rock Smash, are unchanged.
