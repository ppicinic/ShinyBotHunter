---
name: version-bump
description: Bump ShinyBotHunter to a new version. Checks whether the new version needs a database migration, updates the dashboard's version and the guide's versions table, and prepares the PR and the tag. Use when the user asks to bump, cut, tag or release a version.
argument-hint: [<version> | patch | minor | major]
---

# Bump the ShinyBotHunter version

Argument given: `$ARGUMENTS`

You are preparing a new version of ShinyBotHunter in its repository. A version here is three things: the dashboard's version number, one row in the guide's versions table, and an annotated git tag `v<version>` on `main`. The row tells the operator whether their encounter database needs a migration before the bot starts, so getting that answer right is the main job of this skill.

Run this from the repository folder. PowerShell 5.1 is the usual shell: no `&&` between commands.

## What needs the user's word

Preparing the change is yours. These are the user's, each time, and a go-ahead for one is not a go-ahead for the next:

- committing and pushing the branch and opening the PR;
- merging the PR to `main`;
- creating and pushing the tag;
- building release files or publishing a GitHub release.

If the user's request already names a step ("bump and tag 0.1.6"), that step is approved; ask for the others when you reach them.

## 1. Find the last version and choose the new one

1. `git fetch origin --tags`, then `git tag --sort=-creatordate` for the last tag, and check it is on `origin/main` (`git merge-base --is-ancestor <tag> origin/main`).
2. Read the last row of the table in `docs/guide/09-versions.md` and `"version"` in `PokemonDashboard/package.json`. Both should name the last tag. If they disagree with it or each other, stop and tell the user what you found.
3. The new version:
   - an explicit version in the argument (`0.1.6` or `v0.1.6`) is used as given;
   - `patch`, `minor` or `major` raises that part of the last version;
   - no argument: propose the next patch version and ask the user to confirm it.
4. `git log --oneline <last tag>..origin/main`. If it is empty, there is nothing to version; say so and stop.

## 2. Is a database migration needed?

Do all three checks. None of them connects to or changes a database; never run `dotnet ef database update` or `migrate.exe` as part of a bump.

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

Tell the user the result before editing anything: **migration needed, yes or no**, the evidence for it (the file, or the empty diff), and the list from check C.

## 3. Make the change

Branch `chore/v<version>` from `origin/main`. Three files change, as in every earlier bump (see `git show --stat v0.1.5`):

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

## 4. Check, commit, PR

1. Run `powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\ci-local.ps1`. It is the project's definition of "CI passes"; there is no CI on GitHub. All steps must pass.
2. With the user's go-ahead: commit as `Version <version>` (with the attribution line the session provides), push, and open a PR with `--base main`. The repository's default branch is not `main`, so always pass `--base main`.
3. The PR body says: the version, migration needed yes or no and the evidence, the check C list, the files changed, and the `ci-local` result. Write it to a file and pass `--body-file`.

## 5. Merge and tag

Only on the user's word for each.

1. Merge the PR with a merge commit (`gh pr merge <n> --merge`), then confirm its state is `MERGED`.
2. Tag the merge commit on `main`, annotated, with the version as the message, as the earlier tags are:

   ```
   git fetch origin
   git tag -a v<version> -m "v<version>" origin/main
   git push origin v<version>
   ```

   Before tagging, check that `origin/main` is the merge commit of the bump PR. If something else was merged after it, ask the user which commit to tag.
3. `git describe --tags origin/main` now prints `v<version>`.

A tag that has been pushed is not moved or deleted without the user's say-so.

## 6. Release files (only if asked)

`Scripts\build-release.ps1` builds the zip and the dashboard installer into `release\`, named from the tag, so it runs after the tag exists. It needs the fork's DLLs in `ApiHawk\lib` and the `dotnet-ef` tool. Publishing them as a GitHub release (`gh release create`) is a separate, public step: do it only when the user asks, and show them the title and notes first.

## Finish

Report: the old and new version; migration needed, yes or no, and why; anything from check C; the PR; whether it is merged; whether the tag exists and is pushed; whether release files were built or published. Say plainly which of those were not done.
