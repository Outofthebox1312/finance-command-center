# Decisions log — Personal Finance Command Center

These decisions **override** `docs/SPEC.md` (Master Build Prompt V3) wherever they differ.
Add each new decision at the bottom with a date. Never put real financial data in this file.

| # | Topic | Decision (2026-11-28) |
|---|---|---|
| D1 | Where it is built | Locally, with Claude Code on the user's Windows PC. Build and run tests on that machine. |
| D2 | Scope | Build the full spec. Work through Phases 0–10 in order and keep the app buildable at all times. The first usable milestone is the end of Phase 3 (unlock → import → history). |
| D3 | Unlock | **Password only, no recovery key.** At setup, warn the user plainly that a forgotten password means the data is permanently lost, and require a typed confirmation. Enforce a minimum of 12 characters and recommend a passphrase. The password never becomes the database key directly. A random 256-bit database key is wrapped with a key derived from the password: Argon2id if a maintained, vetted package exists, otherwise built-in PBKDF2-HMAC-SHA256 with ≥ 600,000 iterations. |
| D4 | Currency | The bank account is EUR and the reporting currency is EUR. The Costs sheet keeps its own Currency column, and non-EUR amounts are converted only with manually configured rates. |
| D5 | Bank column meaning | Confirmed: **Initial amount = balance before**, **Cost = signed movement** (+ in / − out), **Amount left = balance after**. The Level 1 and Level 2 balance checks still run on every import. |
| D6 | Value date | The 10-day gap in the example row is example-only. Store the value date and raise no warnings based on its offset. |
| D7 | Costs sign | **Expenses are positive and refunds are negative.** Reporting amount = Cost (positive = spending), so refunds reduce the spending for their category. |
| D8 | Costs dates | Stored as real Excel dates. Accept a strict `dd-MM-yyyy` text fallback, flagged in the preview. Reject anything ambiguous. |
| D9 | Workbook coverage | Varies (sometimes full history, sometimes recent months). A row missing from a newer file is shown for information only and never means deletion. |
| D10 | Editing old rows | The user edits old Costs rows in Excel **often**. Costs identity matching uses Date + Cost + Currency + normalised Description, with Name 1/Name 2 as tie-breakers. A change in Category or Categories 2 becomes a *proposed category update*, never a new record. Original imported values and manual overrides are stored separately. |
| D11 | Name 1 / Name 2 | People sharing the cost. They are stored as associations only. Nothing is allocated automatically until an allocation method is configured (planned: equal split, or a percentage per person). |
| D12 | Bank description | The user **will add a Description column** to the bank sheet, so it becomes 5 required columns + 1 optional. Older files without it must still import. Description is **not** part of the duplicate-detection key, because earlier rows lack it. When an incoming row matches an existing row that has no description, propose filling it in (needs approval). Rules engine and Bank↔Costs matching use Description when it is present. |
| D13 | Borrowed features | In scope: automatic rules (deterministic, user-editable), month close/lock, one-page Monthly Review, savings goals. |
| D14 | Language and format | English UI, Dutch formatting (nl-NL): `€ 1.234,56` and `28-11-2026`. |
| D15 | Technology | .NET 10 LTS, WPF, MVVM (CommunityToolkit.Mvvm), Microsoft.Data.Sqlite.Core + **SQLite3MC.PCLRaw.bundle** (SQLite3 Multiple Ciphers, ChaCha20-Poly1305), ClosedXML, LiveCharts2 2.0.x (WPF), QuestPDF (check its license allows personal use), Inno Setup with a self-contained publish. Do not use the deprecated `SQLitePCLRaw.bundle_e_sqlcipher`. |
| D16 | Data separation | Real workbooks go in `C:\FinanceData\`. The app database and backups go in `%LOCALAPPDATA%\PersonalFinanceCommandCenter\` and user-chosen backup folders. Claude Code is denied read access to both. Development uses **synthetic data only**. |
| D17 | Sheet names | The Costs sheet is now named `costs` (formerly `Sheet1`), and the bank sheet is `account overview`. Sheets are identified by their headers first, not their names. |

| D18 | Bank description (refines D12) | The new column header is exactly **`Description`**, and the user's **full history will include it**. It is an *expected* 6th bank column: if it's missing, warn in the preview and ask for confirmation, but still allow the import. Balances (Transaction Date + valuedate + Initial amount + Amount left + Cost + account profile) stay the primary duplicate key. Description acts as a secondary confirmation signal: same balances but a different description = *possible change*, needs review. Description is used fully by the rules engine and by Bank↔Costs matching. |
| D19 | Category conflicts | When a category was changed both in Excel and in the app, **ask the user each time**: show both versions side by side in the import review. Never overwrite silently. |
| D20 | Claude plan | Claude Pro. Work in small phase-sized sessions to stay within usage limits. Keep `docs/CHANGELOG.md` current so each new session can pick up where the last one stopped. |
| D21 | Password confirmation | Not answered again, so D3 stands (password only). The setup screen's warning and typed confirmation are mandatory. |
| D22 | PC setup | Nothing installed yet. Phase 1 begins with guided installation of the Claude desktop app, Git for Windows and the .NET 10 SDK. |

| D23 | Build route (replaces D1/D22) | Build in **Claude Code online** on the private GitHub repo `finance-command-center`. A GitHub Actions Windows workflow builds, tests and packages the installer (`Setup.exe`). The user downloads it and installs it on their PC. Nothing needs installing on the PC for development. Real data never goes to GitHub or the cloud. |

## Still open
See the questions in chat / the Project doc `claude/phase0-review.md`.
