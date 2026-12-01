# Financial formulas and interpretation rules

Every money value is a `decimal` once read; Excel's stored doubles are converted immediately. Each rule
names the code that implements it. Tests: `tests/FinanceCommandCenter.Tests/Import/`.

## A. Reading values (Phase 2)

| # | Rule | Code |
|---|---|---|
| A1 | **Amount from a number cell:** `decimal value = (decimal)excelDouble`. This conversion keeps 15 significant digits (everything Excel displays) and removes binary noise such as `3004.2500000000005` → `3004.25`. | `AmountParser.Parse` |
| A2 | **Precision:** EUR uses 2 decimals. A value with more decimals is rounded half away from zero (`12.345` → `12.35`) and the row gets a warning. | `AmountParser.Precision` |
| A3 | **Amount from text:** accepted only when unambiguous: `-100,00`, `-100.00`, `1.234,56`, `1,234.56`, optional `€`. A single separator followed by exactly three digits (`1.234`, `1,234`) is rejected (thousands or decimals?). Text amounts are flagged. | `AmountParser.FromText` |
| A4 | **Transaction Date:** a real Excel date, or an Excel serial number between 32874 (01-01-1990) and 73415 (31-12-2100): `date = 1899-12-30 + serial days` (44440 → 01-09-2021). Text: strict `dd-MM-yyyy` or `yyyy-MM-dd`, flagged. An eight-digit `YYYYMMDD` number is rejected here. | `DateParsers.TransactionDate` |
| A5 | **valuedate:** an eight-digit `YYYYMMDD` number or text (20210911 → 11-09-2021), or a real Excel date. Serial numbers are rejected here. No warning is ever raised about the gap between value date and transaction date (D6). | `DateParsers.ValueDate` |
| A6 | **Costs Date (D8):** a real Excel date; strict `dd-MM-yyyy` text accepted and flagged; a plain serial number accepted and flagged; anything else (e.g. `28/11/2026`, `1-2-2026`) rejected. | `DateParsers.CostsDate` |
| A7 | **Currency:** three-letter ISO code after trimming and upper-casing; `€` → EUR (flagged). Non-EUR amounts are kept in their own currency and need a manual exchange rate before entering EUR totals (D4). | `CurrencyParser` |
| A8 | **Text for comparing:** trim and collapse inner whitespace; the original text is always stored separately. | `TextValue.Normalize` |

## B. Bank balance checks (D5, SPEC §4)

| # | Formula | Code |
|---|---|---|
| B1 | **Level 1 (per row):** `difference = Initial amount + Cost − Amount left`. The row passes when `difference = 0,00`. Failures are shown; values are never corrected. | `BankRecord.ArithmeticDifference`, `BalanceChecks.Run` |
| B2 | **Level 2 (continuity):** for consecutive valid rows in sheet order, `previous.Amount left = next.Initial amount`. The direction (oldest-first or newest-first) is chosen by counting matching links both ways and taking the larger. Each break reports `next.Initial amount − previous.Amount left`. Rows that could not be read are skipped, so they may also cause breaks. | `BalanceChecks.Run` |

## C. Costs (D7)

| # | Formula | Code |
|---|---|---|
| C1 | **Reporting amount = Cost.** Positive = spending; negative = refund, which reduces that category's spending. | `CostRecord.ReportingAmount` |

## D. Duplicates inside one workbook (Phase 2)

| # | Rule | Code |
|---|---|---|
| D1 | **Bank:** rows with identical Transaction Date, valuedate, Initial amount, Cost and Amount left are flagged as possible duplicates (identical balances are unlikely to be legitimate). All rows are kept. | `DuplicateFinder.FindBank` |
| D2 | **Costs:** identical Date, Cost, Currency, Description (case and spacing ignored), Name 1 and Name 2 are flagged; all are kept, because repeated purchases can be real. | `DuplicateFinder.FindCosts` |

## E. Comparing a workbook with the history (Phase 3)

Code: `Core/History/HistoryMatcher.cs` (classification) and `Core/History/HistoryStoreBase.cs` (applying and rollback).
Text is compared after A8 normalisation **and ignoring capitals**; stored text is never changed by this.

| # | Rule | Code |
|---|---|---|
| E1 | **Bank key** = account profile + Transaction Date + valuedate + Initial amount + Cost + Amount left (D18). Description is not part of the key. Matching is **one-to-one by occurrence**: if history holds *n* rows with a key and the file holds *m*, then min(*n*, *m*) are *previously imported*. Rows with the same description are paired first. | `MatchBank` passes 1–2 |
| E2 | **Bank description:** same key, history has no description, file has one → *description fill-in* (default: fill in, D12). Both have one and they differ → *possible change* (default: keep stored, D18). File has none → previously imported (stored one kept). | `MatchBank` pass 2 |
| E3 | **Bank extra copies:** a row whose key already exists in history (all copies used) or already appeared as new earlier in the same file → *exact duplicate* (default: skip, because identical balances twice means double entry). | `MatchBank` pass 3 |
| E4 | **Bank near match:** an unmatched row that shares at least **3 of the 5** key values (dates and amounts) with a stored row that is not in this file, and whose date lies inside the file's date range → *possible change*, shown side by side (default: keep stored). Otherwise → *new*. | `BankSimilarity` |
| E5 | **Costs identity (D10)** = Date + Cost + Currency + Description. Pass 1: also same Name 1, Name 2, Category, Categories 2 (the imported values) → *previously imported*. Pass 2: same people, categories differ → *category update* (default: update), or *category conflict* when the app holds a correction that differs from Excel (D19; default: keep the app correction, which still refreshes the stored Excel value so the same question is not asked again). Pass 3: same identity, different people → *possible change* (default: keep stored). | `MatchCosts` passes 1–3 |
| E6 | **Costs extra occurrence:** one more identical purchase than history holds → *possible duplicate*, **added by default** (occurrence-aware: repeat purchases are real). | `MatchCosts` pass 4 |
| E7 | **Costs near match:** same Description, stored row not in this file, inside the file's date range, and either the same date or the same Cost + Currency within 31 days → *possible change* (default: keep stored). Otherwise → *new*. | `MatchCosts` pass 4 |
| E8 | **Missing rows (D9):** stored rows not matched by this file are counted ("in history but not in this file") and never removed. | `ImportPlan.*Summary.NotInWorkbook` |
| E9 | **Applying** is one database transaction. Every change to an existing row stores the full row before and after (`record_versions`). A plan made before the history changed is refused (`history_revision`). | `HistoryStoreBase.ApplyImport` |
| E10 | **Rollback** of an import: rows it added get status `rolled_back` (never physically deleted); each change it made is reversed **only if the row still looks exactly as that import left it**; otherwise the later change is kept and counted. | `HistoryStoreBase.Rollback` |
| E11 | **Storage of money:** exact decimal text in invariant culture (`-45.10`), dates as `yyyy-MM-dd`. No floating point anywhere. | `SqliteHistoryStore` |

## F. Account balances (Phase 4, SPEC §15)

Code: `Core/Accounts/AccountBalances.cs`. Only rows of one account (key + currency) are used. Amount left values of different rows are **never added together**.

| # | Rule | Code |
|---|---|---|
| F1 | **Level 1 per stored row:** `Initial amount + Cost − Amount left ≠ 0,00` → listed as "does not add up" (difference shown). | `ArithmeticFailures` |
| F2 | **Same-day order:** within one Transaction Date, a row *ends* the day when no other row that day starts from its Amount left; a row *starts* the day when no other row ends at its Initial amount. Two zero-movement rows with the same balance do not count as linking to each other. The order is known when there is one end balance and one start balance. | `Ends`, `Starts` |
| F3 | **Gap between days (balance discrepancy):** for consecutive dates, a break is reported only if **no** row of the later day starts from **any** possible end balance of the earlier day. Difference = later Initial amount − earlier Amount left. | `Breaks` |
| F4 | **Latest reliable balance** = Amount left of the single row that ends the newest day, when it passes F1. Otherwise the balance is *not certain*: the row with the latest value date (then the most recently imported) is shown with the reason. | `Calculate` |
| F5 | **Group total** = Σ latest balance of each account in the group, per currency; marked if any of them is not certain. | `GroupTotals` |

## G. Costs management (Phase 4, SPEC §9)

Code: `Core/Costs/CostModels.cs` (rules) and `Core/History/HistoryStoreBase.cs` (saving).

| # | Rule | Code |
|---|---|---|
| G1 | **Effective category** = app correction if present, else the Excel value. Saving a correction equal to the Excel value removes the correction. | `SetCategoryOverrides` |
| G2 | **Split:** at least 2 parts, no part 0,00, at most 2 decimals each, `Σ parts = Cost` exactly (otherwise refused with the difference). Parts are renumbered 1..n. | `CostRules.ValidateSplit` |
| G3 | **Merchant:** the rule with the longest pattern contained in the description (A8 normalisation, ignoring capitals); without a match, the tidied description. | `CostRules.MerchantFor` |
| G4 | **Listed total** on the Costs screen = Σ Cost of the listed purchases, per currency (never mixed, D4). | `CostsSectionViewModel.TotalsText` |
| G5 | **Typed amounts** (split parts) follow A3: `12,50`, `1.234,56`, `1,234.56`; ambiguous `1.234` is refused. | `AmountParser.ParseTyped` |

## H. Reconciliation (Phase 5, SPEC §14)

Code: `Core/Reconciliation/ReconEngine.cs` (`ReconState`, `ReconSuggester`, `ReconReport`, `ReconChecks`) and `ReconModels.cs` (`ReconRules.Validate`).
Bank sign: Cost < 0 = money out. Costs sign: positive = expense, negative = refund (D7). So a bank row and Costs rows belong together when **−bank Cost = Σ Costs Cost**.

| # | Rule | Code |
|---|---|---|
| H1 | **Status:** a row is reconciled when it is in an active, valid decision. Needs review = every Costs row and every bank row with Cost < 0 without a decision. A decision that refers to a row no longer active (rollback) is *broken*: not counted (D72). | `ReconState.Build`, `NeedsReview` |
| H2 | **Day distance** = min(\|Costs date − Transaction Date\|, \|Costs date − valuedate\|). **One-to-one suggestion:** same currency, `Costs Cost = −bank Cost`, distance ≤ N (default 4). Score = 100 − 8 × distance (+10 if the descriptions share a word of 4+ letters). | `ReconSuggester.Suggest`, `DaysApart` |
| H3 | **One-to-many suggestion** (only when no one-to-one exists): from the 12 nearest same-sign Costs rows smaller than the payment, the combination of 2–4 rows whose sum is exactly `−bank Cost` with the smallest total distance. Score = 60 − 4 × max distance (−10 if other combinations also add up). | `BestGroup` |
| H4 | **Transfer pair:** bank rows in two different accounts, same currency, `out.Cost = −in.Cost < 0`, dates ≤ N days apart. Score = 95 − 8 × days (+10 if a description contains "transfer"). | `Suggest` |
| H5 | **Assignment and confidence:** highest score first; a row is used by one suggestion only. High = one-to-one or transfer, ≤ 2 days, no competing candidate; Low = combinations that are ambiguous or compete; otherwise Medium. Dismissed row sets are skipped. | `Suggest`, `Confidence` |
| H6 | **View 1, bank movements** (per currency, period by Transaction Date): In = Σ Cost > 0; Out = Σ −Cost for Cost < 0; of which between own accounts = Σ outgoing rows in transfer pairs. | `ReconReport.Build` |
| H7 | **View 2, detailed costs** = Σ Costs Cost in the period (by Costs date), per currency. | `ReconReport.Build` |
| H8 | **View 3, confirmed spending** (each amount once, per currency): matched Costs rows (by bank Transaction Date) + **difference = −bank Cost − Σ matched Costs** (D67) + bank-only payments (−Cost) + Costs rows paid outside these accounts (by Costs date) + cash counted as spending (−Cost). Not spending: transfer pairs, own-account transfers, cash whose purchases are in Costs (D66). Categories use split parts when a purchase is split (§G2). Provisional when any row in the period still needs review; the unreviewed counts and amounts are shown separately. | `ReconReport.Build`, `CurrencySummary.ConfirmedSpending` |
| H9 | **Data checks:** broken decisions; balance warnings per account (§F); matches with a difference; Costs currencies no account uses; identical bank balances twice (likely double entry); identical purchases (may be real). Nothing is changed automatically. | `ReconChecks.Run` |
