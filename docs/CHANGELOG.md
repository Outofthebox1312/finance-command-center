# Changelog

All notable changes. Newest first. Each session should read the top entry to pick up where the last one stopped.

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
