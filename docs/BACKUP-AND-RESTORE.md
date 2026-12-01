# Backup and restore of the project (not your financial data)

This explains the project backup zip (`finance-command-center-backup-<date>.zip`). It contains the **code and
documents** of the app, never real financial data. Your real data lives only on your PC in
`%LOCALAPPDATA%\PersonalFinanceCommandCenter\` and is backed up separately (Phase 8 builds that backup into the app).

## What is inside the zip

| Folder / file | What it is |
|---|---|
| `RESTORE-README.md` | This guide (copy made when the zip was created) |
| `finance-command-center/` | The complete project folder **including its full git history** (`.git`) and every branch: source code, tests, docs, installer script, CI workflow, demo tools |
| `finance-command-center.bundle` | The same git history in one file (a second, independent copy) |
| `installer/FinanceCommandCenter-Setup-<version>.exe` | The Windows installer built by GitHub Actions for the newest version (if it was included) |
| `claude-memory-notes/` | Copies of the notes Claude Code keeps about how you like to work on this project |
| `MANIFEST.txt` | Branches, latest commit, test status and file list at the time of the backup |

Not included (they are rebuilt automatically): `bin/` and `obj/` build folders, and the published online demo files.

## Most important documents (to resume work)
- `CLAUDE.md`: rules Claude Code follows in every session.
- `docs/SPEC.md`: the full requirements. `docs/DECISIONS.md`: every decision you made (they override the spec).
- `docs/CHANGELOG.md`: the top entry says exactly where the last session stopped and what is next.
- `docs/ROADMAP.md`, `docs/ARCHITECTURE.md`, `docs/FORMULAS.md`, `docs/SECURITY.md`.

## Restore case 1: GitHub still has the project (normal case)
Nothing to do. Start a new Claude Code session on the repository `finance-command-center` and say
"continue with the next phase". Claude reads `CLAUDE.md` and `docs/CHANGELOG.md` and resumes.

## Restore case 2: the GitHub repository is lost or broken
1. Create a new **private** repository on GitHub (any name, for example `finance-command-center`), empty (no README).
2. Unzip the backup on your PC.
3. Start a Claude Code session on the new repository and upload the zip (or the `finance-command-center.bundle` file),
   then say: "Restore the project from this backup into this repository, with all branches, following docs/BACKUP-AND-RESTORE.md."
4. Claude runs, in the new repository:
   ```
   git fetch <path-to>/finance-command-center.bundle 'refs/heads/*:refs/heads/*'
   git push origin --all
   ```
   and then continues from the newest branch (see the top of `docs/CHANGELOG.md` / `MANIFEST.txt`).
5. Check that the Windows build runs on GitHub (Actions tab).

If you prefer doing it yourself with Git for Windows: open the unzipped `finance-command-center` folder and run
`git remote set-url origin <new repository URL>` then `git push origin --all`.

## Restore case 3: just install the app
Run `installer/FinanceCommandCenter-Setup-<version>.exe` from the zip. Windows SmartScreen warns because the installer is
unsigned: click "More info", then "Run anyway". Your data folder is never touched by installing or uninstalling.

## Where the backup zips are kept
Copies are stored in the `backups/` folder of the repository (on the newest session branch), so they can be downloaded from GitHub.
Also keep a copy outside GitHub (USB stick or personal cloud storage).

## Making a new backup
Ask Claude Code: "make a new project backup zip". It repeats the steps in this file and sends you the zip.
