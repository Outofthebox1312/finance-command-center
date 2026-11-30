# Changelog

All notable changes. Newest first. Each session should read the top entry to pick up where the last one stopped.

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
