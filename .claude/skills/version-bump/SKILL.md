---
name: version-bump
description: Bump ShinyBotHunter to a new version. Checks whether the new version needs a database migration, updates the dashboard's version and the guide's versions table, and merges it, tags it, builds the release files and publishes the GitHub release. Use when the user asks to bump, cut, tag or release a version.
argument-hint: [<version> | patch | minor | major]
---

# Bump the ShinyBotHunter version

Argument given: `$ARGUMENTS`

You are preparing a new version of ShinyBotHunter in its repository. A version here is four things: the dashboard's version number, one row in the guide's versions table, an annotated git tag `v<version>` on `main`, and a GitHub release with the built zip and the dashboard installer. This skill does all four in one run. The row tells the operator whether their encounter database needs a migration before the bot starts, so getting that answer right is the main job of this skill.

Run this from the repository folder. PowerShell 5.1 is the usual shell: no `&&` between commands.

## One go-ahead, then straight through

The bump, the merge, the tag, the build and the GitHub release are one run. The user gives one go-ahead, at the end of step 3, after they have seen:

- the new version;
- migration needed, yes or no, and the evidence;
- the supported games page: up to date, or what changes in it;
- the row for the versions table;
- the release title and notes.

Before that point you change nothing outside your working tree: no commit, no push. After it you carry on through steps 4 to 7 without asking again. Merging to `main`, pushing a tag and publishing a release are public and hard to take back, so if the user has not clearly said yes to that summary, wait.

Stop and report, whatever was approved, if: a check fails, `main` moved under you, the build fails, or anything is not as this skill says it should be. Say exactly how far the run got (merged or not, tagged or not, released or not). Never move or delete a pushed tag, and never delete or replace a published release, without the user's say-so.

## 0. Can this PC build a release?

Check this first, so the run does not stop after the tag is already public. `Scripts\build-release.ps1` needs all of:

- the fork's files in `ApiHawk\lib` (`Test-Path ApiHawk\lib\EmuHawk.exe`);
- the .NET 10 SDK and the `dotnet-ef` tool (`dotnet ef --version`);
- Node.js (`node --version`);
- `gh` signed in (`gh auth status`);
- a clean working tree (`git status --short` shows no tracked changes).

If one is missing, tell the user and ask whether to fix it or to bump without a release. Do not start the bump and find out later.

## 1. Find the last version and choose the new one

1. `git fetch origin --tags`, then `git tag --sort=-creatordate` for the last tag, and check it is on `origin/main` (`git merge-base --is-ancestor <tag> origin/main`).
2. Read the last row of the table in `docs/guide/09-versions.md` and `"version"` in `PokemonDashboard/package.json`. Both should name the last tag. If they disagree with it or each other, stop and tell the user what you found.
3. The new version:
   - an explicit version in the argument (`0.1.6` or `v0.1.6`) is used as given;
   - `patch`, `minor` or `major` raises that part of the last version;
   - no argument: propose the next patch version and ask the user to confirm it.
4. `git log --oneline <last tag>..origin/main`. If it is empty, there is nothing to version; say so and stop.

## 2. Is a database migration needed?

Do all four checks. None of them connects to or changes a database; never run `dotnet ef database update` or `migrate.exe` as part of a bump.

**Check A: a new migration ships.**

```
git diff --name-status <last tag> origin/main -- ShinyBotHunter/Migrations
```

A new file named `<timestamp>_<Name>.cs` is a new migration: the answer is **Yes**. Read it and write down, in plain words, what it changes (a table, a column, an index). A change to `PokemonDbContextModelSnapshot.cs` alone, with no new migration file, is not a migration; note it and let check B decide.

**Check B: the model changed without a migration.** This is the case that breaks an operator's database silently: the code expects a column that no migration creates.

```
git diff --stat <last tag> origin/main -- ShinyBotHunter/Persistence/PostgreSQL
```

If anything under it changed, read the diff of the context class and the entity classes it maps (the `DbSet` types and their configuration). A changed column, type, key, index or table with no new migration in check A means a migration is missing. If the .NET SDK and `dotnet-ef` are installed, confirm with:

```
dotnet ef migrations has-pending-model-changes --project ShinyBotHunter
```

It compares the model with the snapshot and reports whether a migration is missing. If a migration is missing, **stop the bump**: tell the user which change has no migration. Writing the migration is a code change with its own PR, not part of a version bump.

A change to a raw SQL query in a DAO (text inside `SqlQuery` or `ExecuteSql`) is not a model change. Read it anyway: if it names a column, index or table that no migration creates, that is the same problem.

**Check C: other things an operator must do after updating.** These are not migrations, and they go in the row's "What to do" column:

- a change under `ShinyBotHunter/Persistence/MongoDb` or to a stored document's shape that needs a one-time step, or that the bot now does by itself on first start (say which);
- a new or renamed setting in `ShinyBotHunter/appsettings.json` or `ApplicationSettings.cs` that has no working default;
- a new file under `Scripts/`, or a changed parameter of `deploy-apihawk.ps1` or `deploy-dolphin.ps1`;
- a change under `Dolphin/Config`, which means the Dolphin setup is run again;
- a new required program or a raised version of one (`docs/guide/08-updating.md`, "Which versions does the bot use?").

`git diff --name-status <last tag> origin/main` over those paths finds them; read what changed, do not judge from the file names alone.

**Check D: is the supported games page still true?** `docs/guide/10-supported-games.md` shows on one screen which games, revisions, hunts and features the bot has. Its first line, the `Derived from` comment, names the files its tables come from.

- Read `git log --oneline <last tag>..origin/main` and the merged PR titles for anything that changes a cell or a note: a hunt or feature that now works on a game, a new game or revision, a new HM or message the bot handles, a new dashboard or Discord feature, and a "not tested" or "not run" note that a QA run has since made false.
- `git diff --name-status <last tag> origin/main` over the files in that `Derived from` comment finds the code side; read what changed, do not judge from the file names alone.
- Check each such change against the page. If the page is behind, fix it in the bump (step 3) and keep its `Derived from` comment true. Write only what the code or a recorded QA run shows.

Tell the user the result before editing anything: **migration needed, yes or no**, the evidence for it (the file, or the empty diff), the list from check C, and from check D either "the supported games page is up to date" or the cells and notes that will change.

## 3. Make the change

Branch `chore/v<version>` from `origin/main`. Three files change, as in every earlier bump (see `git show --stat v0.1.5`), and `docs/guide/10-supported-games.md` as a fourth when check D found it behind:

1. `PokemonDashboard/package.json`: `"version"`.
2. `PokemonDashboard/package-lock.json`: the same version in the two places near the top (the root and `packages[""]`). Edit those two lines only, or run `npm version <version> --no-git-tag-version` in `PokemonDashboard`, which changes both files and makes no commit or tag. Do not run `npm install`; it rewrites the lock file.
3. `docs/guide/09-versions.md`:
   - one new row at the bottom of the table under "Which versions are there?", in the shape of the rows above it:
     - **Version**: `v<version>`.
     - **Released**: today's date, `yyyy-mm-dd`. It is the day the tag is made; if the tag is made on a later day, correct it then.
     - **Database migration needed?**: `Yes.` with one sentence on what the migration changes, or `No. It brings no new migration.`
     - **What to do**: with a migration, "After updating to it, run the migration before starting the bot", linked as the v0.1.1 row is. Without one, "Update and start the bot", linked as the later rows are. Then one or two sentences on what the version brings, written for the operator, and anything from check C they must do.
   - the `Derived from` comment on the first line records how each row was established. Add a clause for this version in the same style: who asked for it and when, what it is tagged after, and the migration evidence (for example "`git diff --name-status v0.1.5 main -- ShinyBotHunter/Migrations` is empty").
   - if a migration ships, also add it to the table under "Which migrations ship with the bot?" in `docs/guide/08-updating.md` (name, date, what it changes).

For the "what the version brings" sentence, read `git log --oneline <last tag>..origin/main` and the merged PR titles. Name what an operator would notice; leave out refactors, tests and docs. Show the user the row and let them correct the wording.

The backend has no version number of its own: nothing in `ShinyBotHunter.csproj` changes, and the release zip is named from the tag.

### The release notes

Draft them now, so the user approves them with the rest. Write them to a file outside the repository. Follow the shape of the existing release (`gh release view v0.1.1`):

- **Title**: `v<version>: <a few words on what it brings>`.
- One opening sentence on what the version is.
- `## Assets`: the two files and what each is. Their names are `ShinyBotHunter-v<version>-win-x64.zip` and `Pokemon.Dashboard.Setup.<version>.exe` (GitHub shows the installer's spaces as dots). Link "Install from a release" in `docs/guide/01-install.md` at the tag.
- `## Database migration needed`: the answer from step 2. With a migration: what it changes, and the two ways to run it (`migrate.exe` from the `backend` folder, or `dotnet ef database update --project ShinyBotHunter`). Without: "No. This version brings no new migration." Link `docs/guide/09-versions.md` at the tag.
- `## Since v<last version>`: what an operator would notice, from the merged PRs, and anything from check C they must do. If the newest GitHub release is older than the last tag (`gh release list`), say which versions had no release files and that this release includes their changes.
- `## Supported games and features`, last: every table of `docs/guide/10-supported-games.md`, with the text around them, so the release shows what each game can do in that version. First check that the page has everything under "Since" that adds or changes what a game can do; if not, correct the page in the bump PR. Then append the section with this, never by hand:

  ```
  $page = Get-Content docs\guide\10-supported-games.md -Raw -Encoding UTF8
  if ($page -notmatch '(?s)\n(- .*?)\s+Next: ') { throw 'the supported games page changed shape' }
  $tables = $Matches[1] -replace '(?m)^## ', '### ' -replace '\]\((?!https?://)', '](https://github.com/ppicinic/ShinyBotHunter/blob/v<version>/docs/guide/'
  [IO.File]::AppendAllText('<full path of the notes file>', "`n`n## Supported games and features`n`n$tables`n")
  ```

  Its links work once the tag is pushed. Run it again on a fresh copy of the notes if the page changes after this.

Then show the user the summary named under "One go-ahead" and wait for their yes.

## 4. Check, commit, PR, merge

1. Run `powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\ci-local.ps1`. It is the project's definition of "CI passes"; there is no CI on GitHub. All steps must pass.
2. Commit as `Version <version>` (with the attribution line the session provides), push, and open a PR with `--base main`. The repository's default branch is not `main`, so always pass `--base main`.
3. The PR body says: the version, migration needed yes or no and the evidence, the check C list, the supported games page (up to date, or what changed in it), the files changed, and the `ci-local` result. Write it to a file and pass `--body-file`.
4. Merge it with a merge commit (`gh pr merge <n> --merge`), then confirm its state is `MERGED`.

## 5. Tag

Tag the merge commit on `main`, annotated, with the version as the message, as the earlier tags are:

```
git fetch origin
git tag -a v<version> -m "v<version>" origin/main
git push origin v<version>
```

Before tagging, check that `origin/main` is the merge commit of the bump PR. If something else was merged after it, stop and ask the user which commit to tag.

`git describe --tags origin/main` now prints `v<version>`.

## 6. Build the release files

The files must be built from the tagged commit, and the script names them from the tag.

1. `git checkout main`, `git pull --ff-only`, and check `git describe --tags` prints exactly `v<version>` (no `-<n>-g<hash>` after it) and `git status --short` shows no tracked changes.
2. Run, from the repository folder:

   ```
   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\build-release.ps1
   ```

   It takes several minutes; run it in the background if your shell has a time limit. It ends with `Release assets in <repo>\release:` and the two files with their sizes.
3. Check both files exist in `release\`, carry the new version in their names, and are not a few bytes long. An older version's files may still be in that folder; use only the two for this version. Nothing under `release\` is committed.

If the build fails, stop: the tag is already public, so report that the version is tagged but has no release files, with the error.

## 7. Publish the GitHub release

```
gh release create v<version> "release\ShinyBotHunter-v<version>-win-x64.zip" "release\Pokemon Dashboard Setup <version>.exe" --verify-tag --title "<the approved title>" --notes-file <the approved notes file>
```

`--verify-tag` makes it fail instead of creating a tag if the tag is not on GitHub. Use the title and notes the user approved; if the "Released" date or anything else in them changed since, fix the notes first.

Then `gh release view v<version>` and check both assets are listed and the release is not a draft.

## Finish

Report: the old and new version; migration needed, yes or no, and why; anything from check C; the supported games page, up to date or what changed in it; the PR and that it is merged; the tag; the release's URL and its two files. If the run stopped early, say plainly which of these were not done.
