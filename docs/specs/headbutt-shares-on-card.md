# Spec: encounter shares on a headbutt milestone's counts card

Status: Approved by the owner on 2026-12-01 ("Approve, go ahead"), as drafted from the spike on 2026-11-30. HS-a (#731) and HS-b (#732) are built on `feature/headbutt-shares`; the end-of-feature emulator QA (`hgss-headbutt-anchor`) passed on 2026-12-01 ([Evidence](#evidence)). Desk research only: nothing here needed the emulator.
Last updated: 2026-12-01
Owner: Phil
Related: [hunt plans and the milestone builder](hunt-plans-and-milestone-builder.md) (FR-25, FR-27, FR-28; "What diverged" 6 and 18), [Milestone Editor follow-up](milestone-editor-hide-and-autofill.md) (E-9 to E-15, the tree chosen per game file), [headbutt research](../research/headbutt.md), [static encounter milestones](static-encounter-milestones.md) (the same spike; a separate concern, so a separate spec and PR).

## Summary

The owner, 2026-11-30: "no encounter rates for headbutt?" and then "update the spike to include the encounter rates for headbutt showing as well".

A grass or cave card shows each Pokémon's share of encounters under its name and leaves out what cannot be met now. A headbutt card shows neither: every row, no percentages. The share rule for headbutt was built and tested with the rest (`HgssRates`, by tree kind); the card was left off because nothing told it which kind of tree the file hunts. A tree is common, rare or gives nothing depending on the trainer ID's last digit and the tree's place in its map's list, and the two kinds have different tables.

Since the Milestone Editor follow-up, the tree is known: it is the one chosen for the game file, or the one the bot faces at Start. This spec carries that tree's kind to the card, looked up from the trainer ID when the hunt starts.

Example, Azalea Town in HeartGold: a common tree gives Spearow 50%, Heracross 30%, Aipom 20%; a rare tree gives Spearow 80%, Aipom 20% and no Heracross.

## Goals

- G1: a headbutt card shows shares, for the kind of tree the file hunts.
- G2: a row that tree cannot give is not drawn, as a night-only row is not drawn by day.
- G3: nothing is entered by hand and the trainer ID is not stored.

## Non-goals

- How often a headbutt gives a battle at all. The share is among encounters, as on every card.
- Changing which tree is hunted or how it is picked.
- Ruby and Sapphire: no headbutt.
- Secret trees' hunt. Their kind and table are in the data and the share follows them if one is ever chosen; nothing else is added for them.

## What is there today

- `HgssRates.Compute` takes a headbutt milestone and a tree kind as its condition and returns the shares; the lead's ability and level count, Repel does not (the game clears it for headbutt). Unit test `Headbutt_TakesTheTreeKindsTable`.
- `MilestoneRows.Shares` returns nothing for a headbutt milestone (`MilestoneRows.cs:38`), with the comment "the tree the bot faces is not known".
- The card's "not drawn now" rule looks only at times of day (`PhaseInfoService.Times`, `HiddenNow`), so a tree kind never hides a row.
- A tree chosen in the editor is stored per game file as its index (`TreeChoice(GameFile, Tree)`). Its kind is worked out from the trainer ID only when the editor lists the trees (`HeadbuttTrees.Options`), and thrown away.
- With no tree chosen, Start headbutts the tree the bot faces (`HeadbuttTrees.Faced`); the trainer ID is not read then.
- What a hunt last saw is kept in memory per game file (`PhaseInfoService.RecordLive`, `Seen`): the hour, Repel, the lead. The card reads it.
- `hgss-headbutt-anchor` asserts that the card has no share.

## Requirements

| ID | Requirement | Verified by |
|---|---|---|
| HS-1 | A Headbutt Start reads the trainer ID once and works out the kind of the tree it will hunt: the tree chosen for the file, else the tree the bot faces. A trainer ID that cannot be read refuses Start with the existing sentence. The ID is a local of the request and is not kept. | Unit test: one ID read per Start, for a chosen tree and for a faced one. |
| HS-2 | The kind travels with what the hunt last saw: `RateInputs` gains the tree kind (common, rare, secret, or none), set at Start and unchanged for the run, null on every hunt that is not headbutt. It is kept per game file in memory with the rest, so it is gone after a backend restart. | Unit test. |
| HS-3 | Nothing is stored: not the trainer ID and not the kind. (The owner, 2026-11-30: storing it on the milestone would be acceptable if it were needed, but looking it up when the bot runs is better. It is not needed.) | Review: no new stored field. |
| HS-4 | The kind the card uses for a headbutt milestone on a game file is what the hunt last saw on that file (HS-2), else none known. | Unit test, each case. |
| HS-5 | With a kind known, `MilestoneRows.Shares` computes the shares by that kind: live inputs (the lead's ability and level) while the hunt runs, else no lead effect, as the main spec's FR-28. With none known, no shares, as today. | Unit tests: the Azalea Town common and rare tables above; a Keen Eye lead changes the live shares. |
| HS-6 | The card does not draw a row whose species the tree's kind does not give (Heracross on a rare tree at Azalea Town). The row still counts in Encounters, Phase, completion and targets. With no kind known every row is drawn, as today. | Unit test on the hidden-now rule; dashboard test. |
| HS-7 | A tree that gives nothing (the kind "none" for this trainer ID) has no shares and draws every row. Start already says so in its own words where it refuses or warns; nothing new is said on the card. | Unit test. |
| HS-8 | The Milestone Editor's tree list is unchanged; it already shows each tree's kind and species for the file. | Review. |
| HS-9 | `hgss-headbutt-anchor` asserts the shares instead of their absence: on its Violet City tree, each row's share equals the kind's table, and a row the kind does not give is absent. | QA. |
| HS-10 | The main spec's "What diverged" 6 and 18 and its changelog get a line pointing here; the guide's card page says a headbutt card shows shares once a hunt has run on the file. | Reviewer. |

## Design

### Where the kind comes from

The kind needs the trainer ID, which is only readable from a running game. The owner's choice (2026-11-30) is to look it up when the bot runs: a Headbutt Start reads the ID, works out the kind of the tree it is about to hunt, and hands it to the card through the record of what the hunt last saw. That record is in memory per game file, so the card keeps its shares after the hunt stops and loses them at a backend restart, exactly as a grass card's time of day does (the main spec's FR-28).

Storing the kind with the tree choice would give shares before the first hunt after a restart. The owner allows it if needed; it is left out because the card is looked at while a hunt runs, and one read at Start covers that.

### No new store, one new read

The kind rides on the in-memory last-seen record that exists. The one new read is the trainer ID at a Headbutt Start (HS-1), made the way the editor's tree list already makes it.

## Cases

| Tree for the file | Hunt | Card |
|---|---|---|
| chosen, or none chosen and the bot facing one | running | shares by the tree's kind, with the lead's ability and level |
| either | stopped, backend not restarted since | shares by the kind last hunted, no lead effect |
| either | not started since the backend came up | no shares, every row, as today |
| gives nothing on this file | any | no shares, every row |

## Suggested task split

| Task | Scope | Size |
|---|---|---|
| HS-a | Backend: the kind at Start, on `RateInputs`; `MilestoneRows.Shares` and the hidden-now rule; tests (HS-1 to HS-7) | M |
| HS-b | QA scenario and docs (HS-9, HS-10) | S |

The card itself needs no change: it already draws a share where the endpoint gives one and leaves out a row marked hidden now. The plan for HS-a confirms that on the dashboard code before saying so.

## Defaults chosen here, for the owner to correct

1. A row the tree cannot give is not drawn (HS-6), matching the 2026-11-28 decision that the card shows only what can be met now.
2. Its own spec and PR, not part of the static encounter feature.

## Open questions

None. Answered 2026-11-30: the trainer ID is looked up when the bot runs; nothing is stored.

## As built

A Headbutt Start reads the trainer ID once, after the anchor, through `BotService.HuntedTreeKindAsync` (`Service/BotService.cs:597-616`): the tree chosen for the file, else the faced one, and its kind from `HeadbuttTrees.Kind`, logged as `<location>: tree n is a RareTree on this file` (or `gives nothing`), n counted from 1. The read is `HeadbuttTrainerIdAsync` (`:619-631`), the tree list's own read with its cross-check, so a Start is refused on the tree list's sentences. The kind and the milestone's location id ride on the leg's `EncounterParams` (`TreeKind`, `TreeLocation`, `BotService.cs:377-381`) and into `PhaseInfoService`'s last seen as `RateInputs.TreeKind` and `TreeLocation` (`OrchestratorEvent.cs:106`), both null for a tree that gives nothing and on every other hunt. `MilestoneRows.Shares` uses the kind as the condition only when `TreeLocation` equals the milestone's id (`Milestones/MilestoneRows.cs:40-46`). The card is unchanged: it already leaves out a row at share 0 (`PhaseCard.tsx:43`). Unit tests: `MilestoneRowsTests` (`Shares_AzaleaTownCommonTree`, `Shares_AzaleaTownRareTree_HeracrossZero`, `Shares_VioletCityCommonTree_KeenEyeLeadLive`, `Shares_Headbutt_NoKind_Null`, `Shares_KindSeenAtAzaleaTown_VioletCityNull`) and `MilestoneAnchorTests` (`HuntedTreeKind_*`). QA: `hgss-headbutt-anchor` asserts the shares of Violet City's rare tree and Route 32's, one trainer ID line and the kind line at each headbutt Start, and no shares on Violet City after the Route 32 hunt (#732).

## What diverged

1. HS-4 is narrower: the kind counts only for the milestone whose location was hunted; another headbutt card on the same file shows no shares (answer 2 on #731).
2. HS-1 adds a Start refusal: the tree list's cross-check sentence, "... no headbutt tree can be chosen until the read is fixed.", now also refuses a chosen-tree or faced-tree Start when a party Pokémon's full OT ID differs from the read. The unreadable-ID sentence at Start still says "list the trees once the game is in the field" (answer 3 on #731).
3. HS-6 goes through the zero share: `PhaseInfoService.HiddenNow` is unchanged; the endpoint sends a share of 0 with `hiddenNow` false, and the card leaves out a row at a zero share (`PhaseCard.tsx:43`) (answer 4 on #731).
4. A tree that gives nothing carries no kind (null), not a "none" value as HS-2 lists; the card then has no shares and every row, as HS-7 asks.

## Evidence

`hgss-headbutt-anchor` on English HeartGold (`hgss.qa-route32` on `HG-Headbutt2`), 2026-12-01, on the feature's code (HS-a merged, HS-b's branch tip with the scenario fix below); run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261202-040337-hgss-route33-dashboard` (not committed). Pass, 3.7 minutes.

- The Milestone Editor's tree list and both Starts each logged one `Trainer ID 2318286077 (visible 15613)` line; the Starts logged `Violet City - Headbutt: tree 5 is a RareTree on this file` and `Route 32 - Headbutt: tree 2 is a RareTree on this file`.
- While the Violet City hunt ran, the endpoint and the card gave Hoothoot 80.00 %, Exeggcute 20.00 % and no Pineco row; the shares stayed after Cancel.
- After the Route 32 hunt, Violet City's card had no shares and every row, and Route 32's milestone had the rare shares.
- Route 32's three headbutt encounters were all Hoothoot. Three battles do not prove the kind rule; they do not contradict it.
- A first run failed in 46 s on the scenario itself (it read the tree row's species as numbers; the row shows names) and was fixed in HS-b's PR.

Not run on an emulator: the cross-check refusal at Start, a backend restart, a plan with a headbutt step, a common tree, and a lead with Keen Eye or Intimidate (unit tests only).

## Changelog

- 2026-11-30: drafted from the spike.
- 2026-11-30: the owner: "dynamically doing the trainer id lookup when running the bot is better." The stored kind (the first draft's HS-3) is dropped; the card's shares come only from the hunt's read at Start.
- 2026-12-01: approved by the owner with the go-ahead to build; moved from the spike branch to `feature/headbutt-shares`.
- 2026-12-01: HS-a (#731, PR #733) and HS-b (#732) built; status, As built and What diverged 1 to 4 written. The end-of-feature emulator QA has not run.
- 2026-12-01: the end-of-feature QA passed; Evidence added. The guide says a hunt anywhere else on the file clears the shares; a dated decision is added to `docs/decisions/hunt-plans-and-milestones.md` (#734's review).
