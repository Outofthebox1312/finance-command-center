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

| # | Topic | Decision (2026-11-30, Phase 1) |
|---|---|---|
| D24 | Argon2id library | **NSec.Cryptography 26.4.0** (MIT), which wraps **libsodium 1.0.22** (widely audited). The pure-C# packages were rejected: Konscious (last release 2024-06) and Isopoh (2023-08). D3's Argon2id condition is met, so the PBKDF2 fallback is not used. |
| D25 | Argon2id settings | 64 MiB memory, 3 passes, 1 lane (libsodium supports one lane only). Above the OWASP minimum (19 MiB / 2 passes), and about 0.1 s per unlock. Settings are stored in the key file, so they can be raised later without data loss. |
| D26 | Key file | `vault.key.json` next to `finance.db` in `%LOCALAPPDATA%\PersonalFinanceCommandCenter\`. AES-256-GCM wrap of the random 256-bit DB key; the KDF settings and salt are authenticated (tamper-evident). Written atomically. **Losing this file = losing the data**, so backups (Phase 8) must include it. |
| D27 | Package versions | Microsoft.Data.Sqlite.Core **10.0.15** (stays on the .NET 10 LTS line; 11.0.0 exists but follows .NET 11), SQLite3MC.PCLRaw.bundle 2.7.1, CommunityToolkit.Mvvm 8.4.2, xunit.v3 4.0.3 on Microsoft Testing Platform. Versions are pinned centrally in `Directory.Packages.props`. |
| D28 | ViewModels project | ViewModels live in `FinanceCommandCenter.Presentation` (net10.0, no WPF) so they are unit-tested on Linux. The WPF App only contains views. |
| D29 | Database hardening | `cipher=chacha20`, raw 256-bit key via `PRAGMA hexkey`, WAL journal (also encrypted), `secure_delete=ON`, `temp_store=MEMORY` (no plaintext temp files), no connection pooling (Lock really closes the file). |
| D30 | Safety on start-up | If only one of the key file or database exists, the app shows a problem screen and **never** creates a new store over existing data. |
| D31 | Installer | Inno Setup, **per-user install** (no admin rights), self-contained win-x64. The uninstaller never deletes the data folder. The installer is unsigned, so Windows SmartScreen shows a warning on first run. |
| D32 | CI on Claude branches | The Windows workflow also runs on pushes to `claude/**` branches, so every cloud session produces a downloadable installer. |
| D33 | Working style | The user asked (2026-11-30) that Claude **proceed with all necessary project work without asking permission each time**. Genuine financial-interpretation questions are still asked (multiple choice); privacy rules are unchanged. |
| D34 | Out of Phase 1 | Change-password UI, auto-lock after inactivity, dark theme and backup/restore are planned for later phases (see ROADMAP). `ChangePasswordAsync` already exists and is tested. |


| # | Topic | Decision (2026-11-30, after Phase 1) |
|---|---|---|
| D35 | UI technology and online testing (**replaces WPF in D15**) | The user wants to test online and install only at the end. The UI moved from WPF to **Avalonia 12.2** (MIT) so the **same screens** run as the Windows app (`FinanceCommandCenter.Desktop`, Avalonia.Win32 + Skia) and as a **browser demo** (`FinanceCommandCenter.Browser`, WebAssembly). The demo uses an in-memory `DemoVault` with made-up data only: no encryption, nothing saved, a permanent banner warns never to enter real data. It is published as a private claude.ai Artifact. The CI installer is still produced on every push. |
| D36 | Shipped Avalonia parts | Only Windows platform code ships (`Avalonia.Win32` + Skia, not `Avalonia.Desktop`); `dotnet publish` fails if Linux/macOS platform assemblies (which use sockets) are present. **Reviewed exception:** `Avalonia.DesignerSupport` and `Avalonia.Remote.Protocol` (IDE previewer) reference `System.Net.Sockets`, but only open a connection when a design tool launches the app in design mode; `Avalonia.Controls` links to them, so removing them could crash the app. The network test allows exactly these two references and separately fails if any of our assemblies references them. The Inter font is embedded. |
| D37 | Screen tests | Avalonia headless tests (Skia rendering) run in the cloud: they type into the real screens, and can save screenshots for review. They replace the Windows-only WPF test project. |
| D38 | Crash dumps | `createdump.exe` is removed from the self-contained publish (privacy rule 4); publishing fails if it is present. |

| # | Topic | Decision (2026-11-30, Phase 2) |
|---|---|---|
| D39 | Show password | Setup and unlock screens have a "Show password" checkbox (user request). Off by default and reset after locking. |
| D40 | Excel library | ClosedXML 0.105.1 (MIT) reads workbooks in memory, with no temporary files. Its font dependency SixLabors.Fonts resolves to 1.0.0 (Apache-2.0); later versions use a different licence, so check before upgrading. None of the Excel libraries references networking assemblies (tested). |
| D41 | Header tolerance | Headers match when they are equal after removing **all** whitespace and ignoring capitals ("Value Date" = "valuedate", "Name1" = "Name 1"). Nothing else is tolerated. The header row may be in the first 10 rows. Extra columns are ignored with an info message. |
| D42 | Blocking vs. row problems | The import is blocked only by format problems: a missing or renamed required column, repeated columns, two equally matching sheets, or neither dataset found. Bad values only reject that row (listed as an error). Balance breaks, text dates and duplicates are warnings. A missing sheet for one dataset is a warning if the other is recognised. |
| D43 | Bank text dates | The bank Transaction Date also accepts text `yyyy-MM-dd` (flagged), besides `dd-MM-yyyy`. D8's strict rule (dd-MM-yyyy only) applies to Costs. |
| D44 | Account profile | Until account settings exist (Phase 4), bank rows use the profile "Main account", EUR (D4). The preview shows it. |
| D45 | Demo imports | The online demo can only analyse generated sample workbooks. Real files are refused, and there is no file dialog in the demo. |


| # | Topic | Decision (2026-11-30, Phase 3) |
|---|---|---|
| D46 | History storage | Schema v2: `import_batches`, `bank_transactions`, `cost_records`, `record_versions`, `header_aliases`, `import_formats`. Stable internal ids (AUTOINCREMENT, never reused). Excel row number, batch id and the original cell values are stored with every row. Rows are never physically deleted; rollback marks them `rolled_back`. |
| D47 | Matching rules and safe defaults | As in FORMULAS.md §E. Defaults that change nothing in the history are pre-selected for every uncertain case (possible change → keep stored; bank exact duplicate → skip; category conflict → keep app correction). Description fill-ins and Excel category updates are pre-selected as *update* (D10/D12). An extra identical purchase is *added* (occurrence rule). Every case is listed for review before approval. |
| D48 | One logic, two stores | The import/rollback rules live once in `HistoryStoreBase`; the encrypted SQLite store and the demo's in-memory store only persist. Both pass the same contract tests. |
| D49 | Remembered mappings | A renamed column is confirmed once on a mapping screen and stored as a header alias for that dataset; the sheet name, header row and column positions of every approved import are remembered and compared next time ("same layout as your last import"). |
| D50 | History screens | Account Overview and Costs show the stored history read-only in Phase 3 (newest first, max 300 rows listed). Editing, filtering and account settings follow in Phase 4. |
| D51 | Checks with nothing new | Approving a workbook that adds nothing still records an import batch (0 added), so the import history shows every approved check. |
| D52 | Review defaults confirmed | User confirmed (2026-11-30): a possible change keeps the stored version unless they choose otherwise; one more identical purchase than history holds is added (still listed for review). D47 stands. The user tried the Phase 3 demo and asked to start Phase 4. |

| # | Topic | Decision (2026-12-01, Phase 4) |
|---|---|---|
| D53 | Account identity | Each account profile has a hidden, permanent **key** stored with its bank rows; the visible name can be renamed freely. The existing history keeps the key "Main account" (D44), which becomes the default account. Schema v3 creates it automatically on upgrade. |
| D54 | Account currency | The currency (D4, SPEC §18) can only be changed while an account has no transactions; afterwards the app refuses and explains, because changing it would re-label stored amounts. Use a separate account for another currency. |
| D55 | Removing accounts | Only an account without transactions that is not the default can be removed. History is never deleted. Changing accounts makes an open import preview stale (it must be checked again). |
| D56 | Latest balance | Per account: same-day order is worked out from the balance chain; the latest balance is the Amount left of the single row that ends the newest day. If the order cannot be worked out, or that row does not add up, the balance is shown as **not certain** with the reason (SPEC §15). See FORMULAS.md §F. |
| D57 | Group totals | Optional account group (free text). A group total adds the latest balance of each account in the group, **per currency**; accounts without a group are "Ungrouped". Historical Amount left values are never added up. |
| D58 | Import account | The Import Centre has "The bank sheet belongs to:" (default account pre-selected). Changing it checks the open workbook again for that account. Each account is matched only against its own history. |
| D59 | Category corrections | Corrections (single or bulk) are stored apart from the Excel values (D10). A correction equal to the Excel value is removed; "Use Excel category" resets. A bulk edit is one transaction. |
| D60 | Splits | A purchase can be split into 2 or more parts that must add up **exactly** to its Cost (refunds: negative parts). The imported row is never changed. Category filters and the category list count split parts. Phase 6 reports will use the parts. |
| D61 | Tags | Free-text tags (max 40 characters) compared ignoring capitals; the existing spelling is reused. Tags, splits, created categories and merchant rules do not change import matching. |
| D62 | Merchant names | Display-only rules: a description containing the pattern shows the merchant name (longest pattern wins). Excel descriptions are not changed. The full deterministic rules engine (D13) comes later. |
| D63 | Edit log | Edits made in the app (accounts, tags, splits, categories, merchant rules) are recorded in an `edit_log` table inside the encrypted database. |
| D64 | Deferred from Phase 4 | Internal transfer pairing between accounts → Phase 5 (reconciliation). Manual exchange rates (D4) and allocation between Name 1 / Name 2 (D11) → Phase 6, where totals are calculated. Spending by description / month / person → Phases 6–7. |
| D65 | Phase 4 confirmed | User tried the Phase 4 demo (version 4) on 2026-12-01: "works, looks good". Phase 5 starts in a fresh session (D20). |

| # | Topic | Decision (2026-12-01, Phase 5) |
|---|---|---|
| D66 | Cash withdrawals | User answered "depends on the case": there is **no global setting**. Each withdrawal is decided on its own: *purchases are in Costs* (the withdrawal is not spending; the cash Costs rows count) or *count as spending* (the cash purchases are not in Costs). |
| D67 | Match differences | User chose **"bank amount wins"**: a matched bank payment counts as its Costs rows under their categories plus the difference as "Unexplained difference", so the total equals what left the bank. A manual match may have a difference; suggestions always add up exactly. |
| D68 | Decisions stored apart | Reconciliation decisions live in `recon_matches` / `recon_links` (schema v4). Imported rows are never changed. Undo sets `reversed_utc`; nothing is deleted, so the match history is complete. A row can be in one active decision only. |
| D69 | What needs review | Every Costs row and every outgoing bank row (negative Cost). Incoming bank rows are income unless matched (refund) or paired (transfer). Totals with unreviewed rows in the period are labelled **provisional** and the unreviewed amounts are shown separately, never guessed. |
| D70 | Suggestions | Exact amount, same currency, Costs date within N days (default 4, choosable 2/4/7/14) of the bank transaction date **or** value date. One-to-one first; otherwise 2–4 Costs rows adding up exactly; transfers = same amount out of one account and into another within N days. Each row in one suggestion only; competing or ambiguous suggestions get lower confidence. "Not a match" is remembered. Nothing is confirmed without the user. |
| D71 | Foreign-currency Costs rows | Cannot be matched to a bank payment in another currency until exchange rates exist (Phase 6). They can be marked "paid outside these accounts" or left to review; the data checks explain this. |
| D72 | Rollback and decisions | Rolling back an import does not delete decisions. A decision that refers to a removed row is "not counted" (listed in Data checks with an Undo button); its other rows stay reserved until the user undoes it. |
| D73 | Demo data | The sample workbooks now contain receipts that match bank payments, a payment split over two receipts, a cash withdrawal with two cash purchases, and savings deposits that pair with the current account's transfers. |
| D74 | CI on session branches (extends D32) | Cloud sessions may also use `ccr-…` branch names, so the Windows workflow runs on `ccr-**` branches too. |
| D75 | Project backup | On request, Claude makes a zip of the whole project: working folder with full git history and all branches, a git bundle, the latest CI installer, Claude's memory notes, a manifest and the restore guide (`docs/BACKUP-AND-RESTORE.md`). It never contains real financial data. |
