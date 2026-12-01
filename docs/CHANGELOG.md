# Changelog

All notable changes. Newest first. Each session should read the top entry to pick up where the last one stopped.

## [0.6.1] Project backup, 2026-12-01
### Added
- `docs/BACKUP-AND-RESTORE.md`: what the project backup zip contains and how to restore from it (user request). The zip itself is not stored in the repository.

## [0.6.0] Phase 5: Reconciliation Centre and data integrity, 2026-12-01
### Added
- **Reconciliation Centre** (SPEC §14), five tabs:
  - **Suggestions**: one bank payment = one Costs row (same amount, close dates), one payment = 2–4 Costs rows that add up exactly,
    and transfers between your own accounts. Each shows why it was suggested and how confident it is. Confirm one, tick several,
    or "Not a match" (remembered). Nothing is matched automatically (D70).
  - **To review**: pick a bank payment and tick its Costs rows (live total and difference), or mark it as bank-only expense,
    transfer to/from an own account, or a cash withdrawal (purchases in Costs, or counted as spending: decided per case, D66);
    pair transfers by hand; mark Costs rows paid outside these accounts (cash, another card, someone else paid).
  - **Spending summary** per period: 1 bank movements, 2 detailed costs, 3 confirmed spending (each amount once; the bank amount wins, D67),
    by category, labelled **provisional** with the unreviewed amounts while anything is left to review (D69).
  - **Match history** with **Undo** (kept, never deleted, D68). **Data checks**: decisions broken by a rollback (with Undo), balance warnings,
    match differences, currencies without an account, identical rows.
- Encrypted database **schema v4** (`recon_matches`, `recon_links`); a Phase 4 database upgrades automatically (tested).
- Online demo data: receipts that match bank payments, a split payment, a cash withdrawal with cash purchases, savings deposits that pair with transfers (D73).
- Tests: 255 pass in the cloud (incl. reconciliation engine, contract tests on both stores, ViewModel and real-screen tests).
- Windows CI run 46624243412 passed (build, tests, installer `FinanceCommandCenter-Setup-0.6.0.exe`). Online demo republished (version 5).
- The Windows workflow now also runs on `ccr-…` session branches (D74). This session's branch: `ccr-c3d4596c-wssl75`.

### Next (start of the next session)
- After the user's check: **Phase 6**, interactive dashboard and calculations (manual exchange rates D4, Name 1 / Name 2 allocation D11,
  KPI cards and charts using the confirmed-spending figures from Phase 5).

## [0.5.0] Phase 4: account management and Costs management, 2026-12-01
### Added
- **Accounts** (Account Overview): add, rename, type, group, currency, default account, remove empty accounts (D53–D55).
  Account cards show the **latest reliable balance** or why it is not certain, the date range and balance warnings (FORMULAS §F, D56).
  Group totals per currency (D57), a "Balance checks" list (gaps between days, rows that do not add up), and the transaction list
  with an account filter and search by description or amount.
- **Import Centre**: "The bank sheet belongs to:" account selector; each account has its own history (D58).
- **Costs**: search (description, merchant, amount), category / tag / person filters, totals per currency; tick purchases for
  **bulk edit** (set category, use Excel category, add/remove tag); open a purchase to correct its category, edit tags and
  **split** it over categories with a live "still to divide" line; create categories; merchant-name rules (D59–D62, FORMULAS §G).
- Encrypted database **schema v3** (account profiles, categories, tags, splits, merchant rules, edit log); a Phase 3 database upgrades automatically (tested).
- Online demo: made-up "Savings account" sample workbook to try a second account.
- Tests: 223 pass in the cloud (213 core/ViewModel + 10 screen tests), including account and Costs contract tests run against both the encrypted store and the demo store.
- Windows CI run 46615044828 passed (build, tests, installer `FinanceCommandCenter-Setup-0.5.0.exe`). Online demo republished (version 4).

### Next (start of the next session)
- Phase 4 confirmed by the user (D65). Start **Phase 5** in a fresh session: reconciliation (match bank movements to Costs rows,
  internal transfer pairing between accounts, D64) and data-integrity checks.

## [0.4.0] Phase 3: history database and monthly importing, 2026-11-30
### Added
- **History database** (encrypted, schema v2): import batches, bank transactions, Costs records, before/after versions, remembered column names and layouts (D46).
- **Comparison with history** (FORMULAS.md §E): occurrence-aware matching; previously imported, new, exact duplicates, possible duplicates, description fill-ins (D12), possible changes (D18), category updates (D10) and category conflicts (D19). Rows missing from a newer file are kept (D9).
- **Import Centre**: SPEC §8 counts per sheet, "Needs your review" list with stored and incoming versions side by side and a safe choice pre-selected (D47), one-click approval saved in one transaction, import history with confirmed **rollback**, and a **column mapping** screen for renamed headers that is remembered (D49).
- **Account Overview** and **Costs** show the stored history (D50).
- Online demo: a "Next month's workbook" sample to try the monthly flow; the demo keeps its history in browser memory only.
- Windows CI run 46511104410 passed (build, tests, installer). Online demo republished (version 3).
- Tests: 158 pass in the cloud (contract tests run against both the encrypted store and the demo store; atomic failure; no readable text in the database file; screen tests of review, approve and rollback).

### Next (start of the next session)
- Phase 3 confirmed by the user (D52). Start **Phase 4**: account profiles (name, currency), Costs management (category corrections using the stored overrides, tags, splits, bulk edit).

## [0.3.0] Phase 2: Excel recognition and import engine, 2026-11-30
### Added
- **Import engine** (`Core/Import`): in-memory .xlsx reading (ClosedXML), sheet recognition by headers first and names second (renamed sheets, reordered columns, `Sheet1` legacy name), tolerant header matching (D41), and format problems that stop the import (D42).
- Separate date rules for Transaction Date (Excel date / serial), valuedate (YYYYMMDD) and Costs Date (D8); exact decimal amounts; unambiguous text amounts only; currency codes (FORMULAS.md §A).
- Bank Level 1 and Level 2 balance checks with order detection (FORMULAS.md §B); duplicates inside a workbook (§D).
- **Import Centre** screen: choose or drag a workbook (Windows app), sample workbooks (online demo), verdict, per-sheet summary (SPEC §8), findings, and row tables. Nothing is saved yet (Phase 3).
- Dutch formatting helper (€ 1.234,56, 28-11-2026) that does not depend on PC settings.
- Synthetic sample workbooks (`SampleWorkbooks`), used by the demo and the tests.
- 121 tests pass (cloud), including screen tests of the Import Centre. Windows CI run 46498717723 passed.
- Online demo republished (version 2) with the Import Centre sample workbooks.

### Next (start of the next session)
- **Phase 3**: store approved rows in the encrypted database (import batches, original + normalised values, row numbers);
  occurrence-aware matching against history (new / previously imported / exact duplicate / possible duplicate / changed);
  Costs identity per D10, category conflicts per D19, bank Description fill-in per D12/D18; atomic import, rollback;
  remembered sheet/column mappings and a mapping-confirmation screen. Then republish the demo and collect feedback.
- The user chose to run Phase 3 in a fresh session (D20). The cloud environment "finance-command-center" installs .NET 10 + wasm-tools.

## [0.2.1] 2026-11-30
### Added
- "Show password" checkbox on the setup and unlock screens (off by default, resets after locking). Requested by the user.
- User confirmed the online demo loads and works.

## [0.2.0] Avalonia + online demo, 2026-11-30
### Changed
- **UI moved from WPF to Avalonia 12.2** (D35). Same screens and behaviour: setup, unlock, shell with eight sections, Settings and Security.
- Windows app is now `src/FinanceCommandCenter.Desktop` (exe still `FinanceCommandCenter.exe`; the installer is unchanged).
- Ctrl+L now also works when nothing has keyboard focus; the navigation list gets focus after unlocking.
### Added
- **Online demo** `src/FinanceCommandCenter.Browser` (WebAssembly) with `DemoVault` (made-up data only, demo banner).
- Headless screen tests that type into the real screens (50 tests in total, all passing on Linux).
- Online demo published (private): https://claude.ai/artifact/31h9by3iuTC1CyJq1Fgc8B; `tools/prepare_demo.py` + `tools/demo-page.html` for republishing.
- Windows CI run 46481480903 passed with the Avalonia app; installer still produced.
- Publish guard: the build fails if Linux/macOS Avalonia platform assemblies (socket users) would ship; the IDE-previewer assemblies are a documented, tested exception (D36).

## [0.1.0] Phase 1, 2026-11-30
### Added
- .NET 10 solution `FinanceCommandCenter.slnx` with Core, Data, Presentation (all `net10.0`), the WPF App (`net10.0-windows`) and two test projects.
- **Password unlock** (D3/D21): first-run setup with a 12+ character password, repeat field, no-recovery warning and typed `I UNDERSTAND` confirmation; unlock screen; Lock button and Ctrl+L.
- **Key management**: random 256-bit database key wrapped with AES-256-GCM under Argon2id (libsodium via NSec), stored in `vault.key.json`. Change-password logic (no UI yet).
- **Encrypted database**: SQLite3 Multiple Ciphers, ChaCha20-Poly1305; schema migrations (`PRAGMA user_version`, v1 = `app_meta`).
- **Navigation shell** with the eight SPEC §12 sections. Settings and Security shows the live encryption details; the other sections are placeholders that name their phase.
- 45 cross-platform tests (password policy, key wrapping, tamper detection, encrypted file has no readable text, wrong key rejected, vault states, ViewModel flows, **no networking assembly references**). Windows-only tests: App assembly network check and loading every screen.
- Windows workflow runs on `claude/**` branches and uses Microsoft Testing Platform; Inno Setup per-user installer `FinanceCommandCenter-Setup-0.1.0.exe`.

### Verified
- GitHub Actions Windows run 46457267131: build OK, 47/47 tests passed, `FinanceCommandCenter-Setup-0.1.0.exe` produced.

### Next
- Phase 2: exact Excel schema recognition and import engine (synthetic fixtures in `tests/Fixtures/`).
