# Roadmap

Phases follow SPEC §24. Status reflects tested work only.

| Phase | Content | Status |
|---|---|---|
| 0 | Workbook inspection, research, architecture, security decisions | Done (DECISIONS D1–D23) |
| 1 | Desktop project, authentication, encrypted database, navigation | **Done**: 45 Linux tests + 47 on Windows CI pass; installer built (see CHANGELOG) |
| 2 | Exact Excel schema recognition and import engine | **Done** (tests pass; see CHANGELOG 0.3.0) |
| 3 | Historical database and monthly incremental importing (first usable milestone, D2) | Next: store approved rows, occurrence-aware matching against history, changed-row review (D10, D19), import batches and rollback, remembered mappings |
| 4 | Account management and Costs management | Planned |
| 5 | Reconciliation and data integrity | Planned |
| 6 | Interactive dashboard and calculations | Planned |
| 7 | Analytics, reports and goals | Planned |
| 8 | Backups (must include `vault.key.json`), exports, security validation | Planned |
| 9 | Benchmarking, UX refinement (dark theme, system theme, navigation icons), final testing | Planned |
| 10 | Installer polish and documentation | Planned |

## How the user tests
Each milestone republishes the **online demo** (made-up data). The installer is built by CI on every push; the user installs at the end (D35).

## Backlog picked up along the way
- Mapping-confirmation screen for changed headers (Phase 3, with remembered mappings).
- Per-currency precision and exchange-rate settings (D4).
- Account profile settings (name, currency) (Phase 4).
- Change-password screen in Settings and Security (logic exists: `LocalVault.ChangePasswordAsync`).
- Auto-lock after a configurable idle time.
- Progressive delay after repeated wrong passwords (Argon2id already makes each guess costly).
- Optional: raise Argon2id memory on capable PCs (settings are stored per vault).
