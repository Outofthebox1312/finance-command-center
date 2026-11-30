# Architecture

## Projects
| Project | Target | Responsibility | Depends on |
|---|---|---|---|
| `src/FinanceCommandCenter.Core` | net10.0 | Domain, security rules (password policy, key wrapping, vault file), interfaces (`IVault`, `IKeyDerivation`). Later: import engine, calculations. No UI, no network. | (none) |
| `src/FinanceCommandCenter.Data` | net10.0 | Encrypted SQLite (`EncryptedDatabase`, `SchemaMigrations`), Argon2id (`Argon2idKeyDerivation`), `LocalVault` (implements `IVault`). | Core, Microsoft.Data.Sqlite.Core, SQLite3MC.PCLRaw.bundle, NSec.Cryptography |
| `src/FinanceCommandCenter.Presentation` | net10.0 | MVVM ViewModels (CommunityToolkit.Mvvm). No WPF, so they are testable on Linux. | Core |
| `src/FinanceCommandCenter.App` | net10.0-windows (WPF) | Views (XAML), start-up, culture (nl-NL formatting), single-instance guard. | all of the above |
| `tests/FinanceCommandCenter.Tests` | net10.0 | xUnit v3 tests, run in the cloud and on Windows. | Core, Data, Presentation |
| `tests/FinanceCommandCenter.App.Tests` | net10.0-windows | WPF tests; only run on Windows (skipped on Linux). | App |

## Screen flow
`MainViewModel` checks `IVault.GetState()`:
- `NotCreated` → **Setup** → creates key file + database → **Shell**
- `Ready` → **Unlock** → **Shell**
- `KeyFileMissing` / `DatabaseMissing` → **Problem** screen (never overwrites data)

**Shell** → Lock (button or Ctrl+L) closes the database, wipes the key and returns to **Unlock**.

## Data on disk (`%LOCALAPPDATA%\PersonalFinanceCommandCenter\`)
| File | Content |
|---|---|
| `vault.key.json` | Password-wrapped database key + Argon2id settings (see SECURITY.md) |
| `finance.db` (+ `-wal`, `-shm`) | Encrypted SQLite database |

## Build and CI
- Central package versions: `Directory.Packages.props`. Shared settings: `Directory.Build.props` (`EnableWindowsTargeting` lets the WPF project compile on Linux).
- Tests use Microsoft Testing Platform (`global.json` → `test.runner`). Run with `dotnet test --solution FinanceCommandCenter.slnx`.
- `.github/workflows/windows-build.yml`: restore → build → test (incl. Windows UI tests) → self-contained publish → Inno Setup → artifact `FinanceCommandCenter-Setup`.
