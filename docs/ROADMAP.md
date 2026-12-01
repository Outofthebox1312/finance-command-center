# Roadmap

Phases follow SPEC §24. Status reflects tested work only.

| Phase | Content | Status |
|---|---|---|
| 0 | Workbook inspection, research, architecture, security decisions | Done (DECISIONS D1–D23) |
| 1 | Desktop project, authentication, encrypted database, navigation | **Done**: 45 Linux tests + 47 on Windows CI pass; installer built (see CHANGELOG) |
| 2 | Exact Excel schema recognition and import engine | **Done** (tests pass; see CHANGELOG 0.3.0) |
| 3 | Historical database and monthly incremental importing (first usable milestone, D2) | **Done** in the cloud (tests pass; see CHANGELOG 0.4.0). Windows CI run 46511104410 passed; confirmed by the user (D52) |
| 4 | Account management and Costs management | **Done** (tests pass; Windows CI 46615044828 passed; confirmed by the user, D65) |
| 5 | Reconciliation and data integrity (incl. internal transfer pairing, D64) | **Done** (tests pass; Windows CI 46624243412 passed; see CHANGELOG 0.6.0). Waiting for the user's check |
| 6 | Interactive dashboard and calculations | Next |
| 7 | Analytics, reports and goals | Planned |
| 8 | Backups (must include `vault.key.json`), exports, security validation | Planned |
| 9 | Benchmarking, UX refinement (dark theme, system theme, navigation icons), final testing | Planned |
| 10 | Installer polish and documentation | Planned |

## How the user tests
Each milestone republishes the **online demo** (made-up data). The installer is built by CI on every push; the user installs at the end (D35).

## Backlog picked up along the way
- Show the before/after versions of a record (stored in `record_versions`).
- Per-currency precision and manual exchange-rate settings (D4) → Phase 6; then cross-currency matching (D71).
- Reconciliation: remember the user's confirmed matches as rules ("this shop is always bank-only"), part of the rules engine (D13).
- Allocation of shared purchases between Name 1 / Name 2 (D11) → Phase 6.
- Full deterministic rules engine (D13), building on the merchant rules (D62).
- Change-password screen in Settings and Security (logic exists: `LocalVault.ChangePasswordAsync`).
- Auto-lock after a configurable idle time.
- Progressive delay after repeated wrong passwords (Argon2id already makes each guess costly).
- Optional: raise Argon2id memory on capable PCs (settings are stored per vault).
