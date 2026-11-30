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

Comparison against the history database (new / previously imported / changed, occurrence-aware) is Phase 3.
