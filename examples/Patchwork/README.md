# Patchwork · a local Git review desk

Review a repository from the keyboard. Pick a revision, inspect the changed files, jump to a hunk, mark the revision reviewed and export your notes. The three-pane view collapses to a single focused pane in smaller terminals.

![A recorded keyboard review in Patchwork](review.gif)

## Start

From the Masrah checkout, with .NET 10 or later:

```sh
dotnet run -c Release --project examples/Patchwork -- --demo
dotnet run -c Release --project examples/Patchwork -- --repo .
dotnet run -c Release --project examples/Patchwork -- --repo /path/to/project --limit 300
```

The standalone program defaults to the current directory. The Playground's `patchwork` exhibit defaults to a fictional audio project called Nocturne. Both accept `--repo directory` to use Git. Try 120×40 or larger; the minimum is 38×15. Use `--ascii` for character fallback or `--snapshot` for plain output. The sample needs no Git installation.

Build the standalone app directly against the released package instead of a project reference:

```sh
dotnet run -c Release --project examples/Patchwork -p:UsePublishedMasrah=true -- --demo
```

## A keyboard review in one minute

1. Press `/`, enter `waveform` and press Enter. Search terms match the subject, author or beginning of the SHA. Press Backspace to clear the filters.
2. Press `F`, type `tests`, then Enter to jump to the test file. Press `Z` for the full patch. `N` and `Shift+N` step through hunks. `Ctrl+F` searches lines, `[` and `]` jump between matches.
3. Press `A` to add a note, `B` to pin the revision and Space to mark it reviewed. `U` shows pending reviews. `P` shows pins. Filters combine.
4. Press `E` to export a Markdown checklist of the loaded revisions, including notes and pins. Choose a **new** `.md` path. Review state is in memory for the session; export it before leaving.

| Keys | Action |
| --- | --- |
| `1` / `2` / `3` | History / files / patch |
| Tab / Shift+Tab | Next / previous pane |
| `J` / `K`, arrows, PgUp/PgDn, Home/End | Navigate items or scroll the patch |
| `H` / `L`, Enter | Change panes, drill down or zoom the patch |
| Left / right in a patch | Scroll horizontally; left returns to files at column zero |
| Mouse / wheel | Select a row or scroll the pane under the pointer |
| `R` | Reload the local repository |
| `?` / F3 | Keyboard guide / command palette |
| Esc / `Q` | Dismiss a prompt, exit focus mode, clear filters or quit / quit directly |

## Implementation

- [Repository.cs](Repository.cs) reads up to 150 commits by default (configurable from 1 to 1,000). It uses Git argument lists, NUL-delimited history and numstat, literal root-relative pathspecs and first-parent merge patches. It reads committed changes, not the working tree. Renames are shown as deletion/addition. Binary files get a summary. The app performs no staging, checkout, commit, fetch or push. Only an explicit report export creates a file.
- [Patchwork.cs](Patchwork.cs) coordinates keyboard commands, filtering, state and cancellable `Operation` requests. It loads the selected commit and file on demand. Large Git responses have a two-million-character limit and a 15-second timeout.
- [ReviewView.cs](ReviewView.cs) renders visible rows only, caches the pixel emblem, and composes the activity chart, diff, prompts and hit regions with the public Masrah core API. The sample and real repository share this view and the same input path.
- [SampleRepository.cs](SampleRepository.cs) provides deterministic offline data. [PatchworkTests.cs](../../tests/Masrah.Tests/PatchworkTests.cs) also builds a real temporary Git repository with a root commit, a binary file, non-ASCII names and unstaged changes.

The animated walkthrough is a recording of the CLI's actual PTY output. After a Release build and the [terminal test setup](../../docs/Development.md), run `node tools/terminal-tests/verify.mjs --patchwork-tour` from the repository root to reproduce the frames.
