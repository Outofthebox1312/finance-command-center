# Architecture

## Projects
| Project | Target | Responsibility | Depends on |
|---|---|---|---|
| `src/FinanceCommandCenter.Core` | net10.0 | Domain, security rules (password policy, key wrapping, vault file), interfaces (`IVault`, `IKeyDerivation`), **import engine** (`Import/`), Dutch formatting. No UI, no network. | ClosedXML |
| `src/FinanceCommandCenter.Data` | net10.0 | Encrypted SQLite (`EncryptedDatabase`, `SchemaMigrations`), Argon2id (`Argon2idKeyDerivation`), `LocalVault` (implements `IVault`). | Core, Microsoft.Data.Sqlite.Core, SQLite3MC.PCLRaw.bundle, NSec.Cryptography |
| `src/FinanceCommandCenter.Presentation` | net10.0 | MVVM ViewModels (CommunityToolkit.Mvvm), no UI framework. Also `DemoVault`, the in-memory store used only by the online demo. | Core |
| `src/FinanceCommandCenter.App` | net10.0 | Shared **Avalonia** views (`.axaml`), styles, `App`, `MainWindow`/`MainView`. The host chooses the store via `App.CreateMainViewModel`. | Presentation, Avalonia |
| `src/FinanceCommandCenter.Desktop` | net10.0 (published win-x64) | **The Windows app** `FinanceCommandCenter.exe`: Avalonia.Win32 + Skia, `LocalVault` in `%LOCALAPPDATA%`, nl-NL culture, single-instance guard. Publish fails if Linux/macOS Avalonia parts are present (D36). | App, Data |
| `src/FinanceCommandCenter.Browser` | net10.0-browser | **Online demo** (WebAssembly): same screens, `DemoVault`, made-up data only, demo banner. | App |
| `tests/FinanceCommandCenter.Tests` | net10.0 | xUnit v3 tests, run in the cloud and on Windows. | Core, Data, Presentation |
| `tests/FinanceCommandCenter.App.Tests` | net10.0 | Avalonia headless screen tests (real rendering, simulated typing, optional screenshots via `PFCC_SCREENSHOT_DIR`) and the no-network check for the desktop app and UI libraries. | App, Data, Desktop |

## Import engine (Phase 2)
`ExcelWorkbookReader` (bytes → `RawWorkbook`, values untouched) → `SheetDetector` (headers first, names second) →
`RowParsers` with `DateParsers` / `AmountParser` / `CurrencyParser` → `BalanceChecks` (Level 1/2) →
`DuplicateFinder` → `ImportPreview` (counts, records, findings). `ImportAnalyzer.Analyze` runs the whole chain.
It is pure logic: nothing is stored. The Import Centre ViewModel turns the preview into display lines.

## History and monthly import (Phase 3)
`ImportAnalyzer` (preview) → `HistoryMatcher.Plan(preview, store)` → `ImportPlan` (each row: kind, reason, options, decision)
→ the user reviews in the Import Centre → `IHistoryStore.ApplyImport(plan)` (one transaction) → `ImportBatchInfo`.
`IHistoryStore.Rollback(batchId)` reverses one import. Rules: `HistoryStoreBase` (Core); persistence:
`SqliteHistoryStore` (Data, encrypted file) and `InMemoryHistoryStore` (Presentation/Demo, online demo only).
`IUnlockedSession.History` gives the store of the open session. Formulas: FORMULAS.md §E.

| Table (schema v2) | Content |
|---|---|
| `import_batches` | One row per approved import: file name/size, time, counts, rollback time |
| `bank_transactions` / `cost_records` | History rows, original cell values (JSON), batch id, Excel row, status |
| `record_versions` | Full row before/after every change (imports, rollbacks, app corrections) |
| `header_aliases` / `import_formats` | Confirmed renamed columns; last approved layout per sheet |

## Accounts and Costs management (Phase 4)
- `Core/Accounts`: `AccountProfile` (stable `Key` stored with bank rows, editable name, currency, type, group, default), `AccountRules`
  (validation), `AccountBalances` (FORMULAS.md §F: same-day order, discrepancies, latest reliable balance, group totals).
- `Core/Costs`: `CostSplit`, `MerchantRule`, `CategoryInfo`, `CostRules` (FORMULAS.md §G).
- `IHistoryStore` gained account, category-correction (bulk), tag, split, category and merchant-rule operations. The rules live
  once in `HistoryStoreBase`; both stores pass the same contract tests (`tests/.../Accounts`, `tests/.../Costs`).
- ViewModels: `AccountOverviewViewModel` and `CostsSectionViewModel` (replace the Phase 3 `HistorySectionViewModel`); the Import
  Centre's `SelectedAccount` decides which account the bank sheet is imported into.

| Table (schema v3) | Content |
|---|---|
| `account_profiles` | Key, name, currency, type, group, default flag |
| `categories` | Categories created in the app |
| `cost_tags` / `cost_splits` | Tags and split parts per purchase (parts add up to the Cost) |
| `merchant_rules` | Description pattern → merchant name |
| `edit_log` | Audit trail of edits made in the app |

## Reconciliation (Phase 5)
- `Core/Reconciliation`: `ReconModels` (decision kinds, `ReconRules.Validate`), `ReconEngine` (`ReconState` = which rows are reconciled,
  `ReconSuggester` = proposals, `ReconReport` = the three SPEC §14 views, `ReconChecks` = data integrity). Pure logic; FORMULAS.md §H.
- `IHistoryStore` gained `ListReconMatches`, `AddReconMatches` (one transaction) and `ReverseReconMatch`; rules in `HistoryStoreBase`, both stores pass `ReconStoreContractTests`.
- `ReconciliationViewModel` + `ReconciliationView` (tabs: Suggestions, To review, Spending summary, Match history, Data checks). The shell refreshes it on every visit and after imports, account and Costs changes.

| Table (schema v4) | Content |
|---|---|
| `recon_matches` | Kind, note, from-suggestion flag, created and reversed time (never deleted) |
| `recon_links` | Bank and Costs row ids per decision |

## Screen flow
`MainViewModel` checks `IVault.GetState()`:
- `NotCreated` → **Setup** → creates key file + database → **Shell**
- `Ready` → **Unlock** → **Shell**
- `KeyFileMissing` / `DatabaseMissing` → **Problem** screen (never overwrites data)

**Shell**: Account Overview manages accounts and shows balances and transactions; Costs manages purchases (categories, tags, splits); the Reconciliation Centre links bank payments to Costs rows and shows spending without double counting; the Import Centre imports into a chosen account and rolls back.
**Shell** → Lock (button or Ctrl+L) closes the database, wipes the key and returns to **Unlock**.

## Data on disk (`%LOCALAPPDATA%\PersonalFinanceCommandCenter\`)
| File | Content |
|---|---|
| `vault.key.json` | Password-wrapped database key + Argon2id settings (see SECURITY.md) |
| `finance.db` (+ `-wal`, `-shm`) | Encrypted SQLite database |

## Build and CI
- Central package versions: `Directory.Packages.props`. Shared settings: `Directory.Build.props` (compiled Avalonia bindings).
- The browser project needs the `wasm-tools` workload.

## Online demo (D35)
Live, private link: https://claude.ai/artifact/31h9by3iuTC1CyJq1Fgc8B (republish to the same URL at each milestone).
1. `dotnet publish src/FinanceCommandCenter.Browser -c Release -o <pub>`
2. `python3 tools/prepare_demo.py <pub>/wwwroot <dir>/site` renames the reserved `_framework`/`_content` folders, patches Avalonia.Browser's path to match and updates its integrity hash. It writes `<dir>/demo-files.json`.
3. Publish `tools/demo-page.html` as the page, with `root` = `<dir>/site` and the files from `demo-files.json`, to the URL above.
- Tests use Microsoft Testing Platform (`global.json` → `test.runner`). Run with `dotnet test --solution FinanceCommandCenter.slnx`.
- `.github/workflows/windows-build.yml`: restore → build → test → self-contained publish of `FinanceCommandCenter.Desktop` → Inno Setup → artifact `FinanceCommandCenter-Setup`.
