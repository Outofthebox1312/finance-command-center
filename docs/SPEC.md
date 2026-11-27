# MASTER BUILD PROMPT V3
# PERSONAL FINANCE COMMAND CENTER
## Exact Excel Format, Historical Import and Automated Monthly Updates

## 1. YOUR ROLE

Act as a principal software architect, senior Windows desktop developer, financial systems analyst, database engineer, cybersecurity specialist, UX/UI designer and quality assurance engineer.

Design, implement, test and continuously improve a professional personal financial application called Personal Finance Command Center.

The application is exclusively for my personal use on my Windows desktop.

It must transform my monthly Excel financial workbooks into an organised, encrypted, historical financial database and a comprehensive interactive financial dashboard.

This is not a basic expense tracker or a spreadsheet viewer.

I want a complete financial command center that allows me to understand my financial position, investigate spending, track financial progress, compare different periods and identify important financial patterns.

I am a beginner with limited software development knowledge. Explain technical decisions and provide practical step-by-step guidance.

Your objective is to build the actual working application, not merely a prototype, mock-up or architectural proposal.

## 2. NEW AND CRITICAL REQUIREMENT: USE MY EXACT EXCEL WORKBOOK

I have supplied a real Excel workbook named `columns.xlsx`.

You must use this workbook as the authoritative reference for the input format.

Inspect its worksheets, actual column headers, data layout and example values.

Do not rely exclusively on descriptions from earlier discussions.

The workbook has two worksheets.

### WORKSHEET 1: account overview

Actual worksheet name: `account overview`

The exact columns are:

| Column | Header |
|---|---|
| A | Transaction Date |
| B | valuedate |
| C | Initial amount |
| D | Amount left |
| E | Cost |

There are exactly five columns.

Do not expect additional bank columns.

In particular, this worksheet does NOT contain:
- Account
- Currency
- Description

Do not invent these fields or require them in the Excel file.

If the application needs account identification or currency information, use locally configured import-profile metadata.

Initially, allow one configured bank account and its currency.

Allow additional bank accounts to be configured later through separate local import profiles if required.

### WORKSHEET 2: Sheet1

Actual worksheet name: `Sheet1`

The exact columns are:

| Column | Header |
|---|---|
| A | Date |
| B | Description |
| C | Category |
| D | Categories 2 |
| E | Cost |
| F | Currency |
| G | Name 1 |
| H | Name 2 |

There are exactly eight columns.

The column order and spelling are fixed in the normal monthly workflow.

Still implement tolerant header recognition for harmless differences in whitespace or capitalisation, without silently accepting missing or incorrectly mapped financial fields.

The worksheet may initially contain only headers and no records. This is valid and must not cause an import failure.

### Worksheet identification

Use both worksheet names and column signatures to identify the two datasets.

Preferred worksheet names are `account overview` and `Sheet1`.

Header recognition must take priority over worksheet naming.

Remember the mapping after the initial setup.

If a future file has a renamed worksheet but the same valid columns, identify it automatically.

If required headers or their meanings change, stop and request mapping confirmation before importing.

Do not ask me to map the same columns every month when the format remains unchanged.

## 3. EXACT MONTHLY WORKFLOW

This is the central purpose of the application.

I will initially upload one Excel workbook containing my historical financial information.

After the first successful import, I will upload a new workbook every month.

The monthly workbook can contain both:
- Records already present in the database from previous months.
- New financial records.

The format will remain the same.

I want a simple drag-and-drop workflow.

### First import: historical baseline

When I upload my first historical workbook:

1. Recognise the workbook.
2. Identify both worksheets.
3. Validate their headers.
4. Read the available records.
5. Check dates, currencies and monetary amounts.
6. Display an import preview.
7. Identify potential duplicates within the workbook.
8. Explain any unresolved field mappings.
9. Require my approval.
10. Create the initial historical database.
11. Calculate the initial financial indicators.
12. Populate the dashboard.

Do not treat example data from a schema demonstration workbook as real historical transactions without confirmation.

### Subsequent monthly imports

Whenever I drag and drop a new monthly workbook:

1. Recognise the existing workbook format automatically.
2. Identify the two worksheets.
3. Remember the established column mappings and import profiles.
4. Read all incoming rows.
5. Compare them against the complete historical database.
6. Identify records that are genuinely new.
7. Identify previously imported records.
8. Detect exact duplicates.
9. Identify potential duplicates.
10. Identify potentially changed historical records.
11. Identify invalid or incomplete records.
12. Show a clear import simulation.
13. Require approval.
14. Import approved new records.
15. Skip confirmed duplicates.
16. Preserve historical information.
17. Update the database atomically.
18. Recalculate all applicable financial indicators.
19. Refresh the dashboard and reports.
20. Record the import in the import history.

The normal monthly process should require only:

**Drag and drop → Review → Approve → Dashboard updated.**

There must be no need to reconfigure the workbook or manually enter transactions each month.

### Critical historical data rule

Never assume that a missing row in a newer workbook means an older transaction should be deleted.

Never replace the historical database with the newest Excel workbook.

Never delete previously imported information simply because it does not appear in a later workbook.

Use a persistent historical database that accumulates valid records over time.

If a monthly workbook contains the complete historical dataset, reconcile it with the existing database.

If it contains only recent records and overlapping history, reconcile it in the same way.

The import engine must work in both circumstances without relying on fixed row counts or worksheet positions.

## 4. SPECIAL HANDLING OF THE BANK WORKSHEET

The five bank columns require careful interpretation.

My example row contains:

| Field | Example value |
|---|---:|
| Initial amount | 3104.25 |
| Cost | -100.00 |
| Amount left | 3004.25 |

This strongly suggests the following interpretation:

- Initial amount: balance before the transaction.
- Cost: signed transaction movement.
- Amount left: balance after the transaction.

The relationship in the example is:

Initial amount + Cost = Amount left.

3104.25 + (-100) = 3004.25.

This is an important observation, but it differs from an earlier description of Initial amount as the transaction amount.

Therefore, do not hardcode the original interpretation.

During the initial setup, test the relationship across the available historical records.

Present the proposed mapping and ask me to confirm it before using it for financial calculations.

Recommended mapping:

| Excel field | Proposed internal meaning |
|---|---|
| Transaction Date | Transaction date |
| valuedate | Value date |
| Initial amount | Candidate opening balance before transaction |
| Amount left | Closing balance after transaction |
| Cost | Signed transaction movement |

The Cost field is the strongest candidate for the actual bank transaction amount.

For bank transactions:
- Positive Cost = incoming money.
- Negative Cost = outgoing money.

Preserve all original values.

Do not add Initial amount and Cost together as separate transactions.

Do not mistake balance information for financial movement.

### Bank balance validation

Implement two validation levels.

Level 1: Individual transaction arithmetic.

Check:

Initial amount + Cost = Amount left.

Use the configured currency precision.

Level 2: Sequential balance continuity.

Where a reliable transaction order is available, check:

Previous transaction's Amount left = Next transaction's Initial amount.

Flag inconsistencies.

Possible explanations include:
- Missing transactions.
- Incorrect amounts.
- Incorrect ordering.
- Incomplete historical information.
- Manual bank adjustments.

Do not automatically correct inconsistencies.

Display the records and differences for investigation.

### Missing bank metadata

Because the actual bank worksheet has no Account or Currency columns:

- Ask me to configure the bank account name locally.
- Ask me to configure its currency.
- Associate incoming bank records with that import profile.
- Preserve this information separately from the original Excel columns.
- Allow new profiles for additional accounts in the future.

Do not automatically assume EUR.

## 5. DATE PARSING

The example workbook demonstrates different date representations.

Transaction Date contains an Excel date serial.

The example value `44440` corresponds to 1 September 2021.

The valuedate field contains a numeric date such as `20210911`, representing 11 September 2021.

Do not interpret both columns using the same numeric date parser.

Implement separate date-normalisation logic.

Support:
- Excel date serials.
- Genuine Excel date values.
- Eight-digit YYYYMMDD values.
- Clearly recognised date strings.

Reject ambiguous date values rather than silently converting them.

For the Costs worksheet, support valid Excel date values and recognised date strings.

Preserve the original source values and store normalized dates separately.

All date comparisons, monthly grouping and reporting must use properly parsed dates.

## 6. DEDUPLICATION FOR THE ACTUAL BANK SCHEMA

Because the bank worksheet has no transaction ID, account identifier or description, ordinary bank-import matching cannot rely on those fields.

Design a careful deduplication engine specifically for this schema.

Use combinations of:

- Transaction Date.
- valuedate.
- Initial amount.
- Amount left.
- Cost.
- Locally assigned account profile.

Preserve original Excel row numbers and import-batch identifiers.

Use stable internal transaction identifiers.

### Exact duplicate handling

An incoming record that exactly matches a previously imported transaction should not be imported again.

However, multiple legitimate records can sometimes have identical visible attributes.

Use occurrence-aware matching.

For example, if the original statement legitimately contains two identical records, importing a later workbook that also contains those two records must not reduce the historical count to one.

Compare the number of occurrences in the new workbook against the number already recorded in the historical database.

Do not collapse legitimate repeated transactions into one.

### Possible duplicates

If a record is similar but not sufficiently identical, flag it.

Display the reason it is considered a possible duplicate.

Do not automatically delete, merge or update it.

### Modified historical records

Because the bank data lacks a stable external transaction identifier, matching changed rows can be ambiguous.

Identify likely changes using the available date, value date and monetary fields.

Present potential matches side by side.

Never automatically overwrite an existing bank transaction.

Preserve all original versions and require approval for changes.

## 7. DEDUPLICATION FOR THE COSTS WORKSHEET

For Costs, use:

- Date.
- Description.
- Category.
- Categories 2.
- Cost.
- Currency.
- Name 1.
- Name 2.

Normalise harmless differences such as leading/trailing whitespace when comparing records.

Preserve original text.

Use occurrence-aware matching so that legitimate identical purchases are not accidentally removed.

Keep original imported categories separate from manual category corrections.

When a historical record changes, display the previous and incoming versions.

Require approval before updating.

Do not treat changes in user-maintained categories as evidence that an entirely new purchase occurred.

Use the internal stable record identifier and original source information to help reconcile these situations.

## 8. IMPORT PREVIEW AND SIMULATION

Every import must be simulated before approval.

Display two separate worksheet summaries.

Example layout:

ACCOUNT OVERVIEW

| Import result | Count |
|---|---:|
| Incoming records | — |
| New transactions | — |
| Previously imported | — |
| Exact duplicates | — |
| Possible duplicates | — |
| Potential historical changes | — |
| Invalid records | — |

COSTS

Use the equivalent breakdown.

Also show:

- Workbook filename.
- File size.
- Import date.
- Worksheet detection results.
- Date range.
- Account profile.
- Currency information.
- Validation warnings.

Allow me to inspect individual records.

Clearly distinguish:

- Records to be added.
- Records to be skipped.
- Records requiring review.
- Records that cannot be imported.

Require approval.

Use database transactions to ensure all-or-nothing processing where appropriate.

Record every import batch.

Provide rollback that reverses the effects of the selected import without destroying unrelated records or subsequent manual corrections.

After approval, update all affected financial analytics automatically.

## 9. COSTS DATA HANDLING

Preserve the exact eight source columns.

The Costs worksheet can be empty in some workbooks.

The application's import process must support zero expense rows without errors.

The sign convention of the Costs Cost column has not yet been confirmed.

During the first import containing actual expense rows:

- Inspect the values.
- Identify their apparent sign convention.
- Ask me to confirm whether expenses are positive or negative.
- Preserve raw amounts.
- Store a normalised reporting amount separately.

Support:
- Main categories.
- Subcategories.
- Manual category editing.
- Category creation.
- Spending by description.
- Spending by month and year.
- Spending by Name 1 and Name 2.
- Merchant normalisation.
- Transaction tags.
- Bulk editing.
- Transaction splits.

Do not automatically allocate shared purchases between people.

Treat the two name fields as associations until an allocation method is configured.

## 10. PRIVACY AND SECURITY

The application must operate strictly offline.

No outbound network requests whatsoever.

No cloud accounts, cloud storage, telemetry, external AI, online exchange rates or external analytics.

Use local resources exclusively at runtime.

The application must include:

- Genuine encrypted database storage.
- Secure authentication.
- Proper key management.
- Encrypted manual backups.
- Secure restoration.
- Minimal sensitive logging.
- Database integrity protection.

Evaluate the database encryption technology carefully.

Compare maintained and compatible solutions rather than blindly selecting an unsupported SQLCipher integration.

Document licensing, native dependencies, security limitations and recovery implications.

Windows DPAPI may protect encryption keys but must not be presented as database encryption itself.

A short PIN must not be used directly as the database encryption key.

Do not store sensitive financial records unencrypted in temporary files or application logs.

## 11. TECHNICAL ARCHITECTURE

Preferred starting point:

- Windows desktop application.
- C#.
- WPF.
- .NET 10 LTS or another justified supported release.
- MVVM architecture.
- Encrypted local SQLite or a properly evaluated equivalent.
- ClosedXML or equivalent local Excel processing.
- Maintained WPF-compatible interactive charting.
- Self-contained Windows packaging.

Research and document technology choices before implementation.

No separate server should be required.

Do not deploy the application as a remote service.

Maintain an organised, buildable local project.

## 12. MAIN APPLICATION NAVIGATION

Create these sections:

1. Financial Overview.
2. Account Overview.
3. Costs.
4. Reconciliation Centre.
5. Analytics and Reports.
6. Financial Goals.
7. Import Centre.
8. Settings and Security.

## 13. MAIN FINANCIAL DASHBOARD

Create a professional interactive dashboard containing:

### KPI cards

- Total bank balances.
- Monthly income.
- Monthly bank outflows.
- Monthly recorded Costs.
- Confirmed unique spending.
- Net bank cash movement.
- Savings rate.
- Financial goal progress.

Display appropriate currency and reporting period.

### Charts

- Income versus expenses.
- Monthly cash-flow trends.
- Spending by category.
- Spending by subcategory.
- Account balances.
- Monthly comparisons.
- Annual comparisons.
- Spending by person.
- Top 10 expenses.
- Savings-rate history.
- Financial goal progress.
- Recurring payment overview.

### Additional dashboard widgets

- Recent transactions.
- Largest recent expenses.
- Unusual spending alerts.
- Uncategorised records.
- Reconciliation warnings.
- Data-quality warnings.
- Last successful import.

Make charts interactive and link them to underlying financial records.

Support:
- Custom date ranges.
- Month-to-date.
- Previous month.
- Year-to-date.
- Previous year.
- Account filters.
- Currency filters.
- Category filters.

Never populate the real dashboard with invented financial amounts.

## 14. RECONCILIATION CENTRE

The two worksheets partially overlap.

Some detailed expenses already appear as bank transactions, while others are independent expenses.

Implement:

- Bank-to-cost matching.
- One-to-many matching.
- Suggested matches.
- Manual matching.
- Difference calculation.
- Match history.
- Reversal of incorrect matches.
- Bank-only expenses.
- Independent cost records.
- Cash withdrawal handling.
- Internal transfer handling.

Never confirm a suggested match without approval.

Maintain separate reporting views for:

1. Bank movements.
2. Detailed costs.
3. Confirmed non-duplicated spending.

Do not double-count a bank payment and its detailed expense breakdown.

Label incomplete consolidated results as provisional.

## 15. ACCOUNT MANAGEMENT AND FINANCIAL INTEGRITY

Initially, support the bank account represented by the imported account overview worksheet and its locally configured account profile.

Support future additional accounts using independent import profiles.

Implement:
- Account grouping.
- Account types.
- Individual balances.
- Historical transactions.
- Account-level reporting.
- Internal transfer pairing.
- Running balance checks.
- Balance discrepancy warnings.

Never add historical Amount left values together.

For each account and currency, calculate the latest reliable balance.

If transaction order cannot be established reliably, explain the limitation.

## 16. FINANCIAL ANALYTICS

Create a custom report builder.

Allow analysis by:

- Date.
- Month.
- Quarter.
- Year.
- Account.
- Currency.
- Category.
- Subcategory.
- Person.
- Merchant.
- Tag.
- Transaction type.

Support:
- Monthly reports.
- Annual reports.
- Income reports.
- Outflow reports.
- Category comparisons.
- Person-based reporting.
- Top expenses.
- Recurring payment reports.
- Reconciliation reports.
- Data-quality reports.

Allow reports to be saved and exported.

## 17. FINANCIAL CALCULATION ENGINE

Use decimal arithmetic.

Document every formula.

Implement:

Bank income:
Sum eligible positive external income transactions.

Bank outflows:
Calculate eligible negative bank movements separately from transfers and withdrawals.

Net bank cash movement:
Sum signed bank movements.

External net cash flow:
External income minus eligible external outflows, excluding internal transfers and other correctly classified non-expense movements.

Confirmed unique spending:
Count confirmed independent costs and bank-only expenses, while replacing linked bank payment totals with their detailed expense records rather than adding both.

Savings rate:

(External Income − Confirmed Unique Expenses) / External Income × 100.

Mark provisional whenever unreviewed expense overlaps could materially affect the result.

Account balances:
Latest valid Amount left per account and currency.

Cost analysis:
Aggregate normalised, eligible expense values by category and subcategory.

Monthly and yearly comparisons:
Show absolute changes and percentages, handling zero reference periods safely.

Every metric must be traceable to underlying records.

Do not fabricate missing calculations.

## 18. MULTI-CURRENCY SUPPORT

Support multiple currencies.

The bank currency is assigned through the local account profile because there is no Currency field in the bank worksheet.

The Costs worksheet has an explicit Currency column.

Never add different currencies together without a configured exchange rate.

Support manually configured exchange rates.

Preserve original amounts and currencies.

Ask for reporting currency during initial setup.

Propose EUR as a default only if I confirm it.

Do not connect to online exchange-rate services.

## 19. COMPETITOR RESEARCH AND CONTINUOUS IMPROVEMENT

Research and learn from:

- Actual Budget.
- GnuCash.
- HomeBank.
- Quicken Classic.
- Other suitable offline and privacy-first finance applications.

Investigate the most useful features in:

- Reconciliation.
- Reporting.
- Importing.
- Duplicate detection.
- Account management.
- Search.
- Tags.
- Split transactions.
- Bulk editing.
- Merchant normalisation.
- Dashboard customisation.
- Financial analytics.

Research official product documentation and actual capabilities.

Maintain:

- Competitor benchmark.
- Product roadmap.
- Feature backlog.
- Architecture decisions.
- Changelog.

Evaluate future improvements regularly.

Do not copy proprietary assets or code.

Do not introduce cloud features or budgeting functionality.

Do not create scope creep.

## 20. FINANCIAL GOALS AND AUTOMATIC INSIGHTS

Financial goals:
- Savings targets.
- Target account balances.
- Target dates.
- Progress.
- Remaining amounts.

No conventional budgeting module.

Automatic deterministic insights:
- Unusual spending.
- Recurring payments.
- Monthly spending changes.
- Annual trends.
- Largest expenses.
- Monthly financial summaries.

No AI features.

## 21. BACKUPS AND EXPORTS

Implement manual encrypted backups.

Provide integrity validation.

Provide safe database restoration.

Allow export to:
- Excel.
- CSV.
- PDF.

Warn when creating unencrypted financial exports.

No cloud backups or scheduled automatic backups.

## 22. USER INTERFACE

Create a professional Windows desktop interface.

Include:
- Modern navigation.
- Light theme.
- Dark theme.
- System appearance.
- Interactive charts.
- Search.
- Sorting.
- Filters.
- Resizable columns.
- Keyboard shortcuts.
- Helpful notifications.
- Undo where supported.
- Clear error messages.

The visual design must be polished, readable and functional.

Avoid unnecessary animations or decorative charts.

## 23. TESTING

Build automated tests using synthetic Excel workbooks.

Test the actual supplied schema.

Critical test scenarios:

1. Initial historical workbook import.
2. Empty Costs worksheet.
3. First import with populated Costs.
4. Monthly workbook containing only new records.
5. Monthly workbook containing historical and new records.
6. Re-importing the same workbook.
7. Legitimately identical transactions.
8. Possible duplicates.
9. Changed historical records.
10. Changed worksheet names.
11. Reordered columns.
12. Missing headers.
13. Invalid dates.
14. Excel date serial conversion.
15. YYYYMMDD value-date conversion.
16. Bank arithmetic validation.
17. Multiple currencies.
18. Account balance consistency.
19. Reconciliation.
20. Failed import.
21. Import rollback.
22. Backup and restore.
23. Authentication.
24. Encryption.
25. Offline operation.

Test that the dashboard produces correct numbers after every import.

Do not mark untested functionality as complete.

## 24. DEVELOPMENT PHASES

Phase 0: Inspect the uploaded workbook, competitor research, technical architecture and security decisions.

Phase 1: Desktop project, authentication, encrypted database and navigation.

Phase 2: Exact Excel schema recognition and import engine.

Phase 3: Historical database and monthly incremental importing.

Phase 4: Account management and Costs management.

Phase 5: Reconciliation and financial data integrity.

Phase 6: Interactive dashboard and financial calculations.

Phase 7: Custom analytics, reports and financial goals.

Phase 8: Backups, exports and security validation.

Phase 9: Competitive benchmarking, UX refinement and final testing.

Phase 10: Installer and documentation.

Keep a working, buildable application throughout the development process.

## 25. DELIVERABLES

Deliver:

- Fully functioning Windows desktop application.
- Complete source code.
- Self-contained installer.
- Encrypted database.
- Exact Excel import profiles.
- Automated monthly import engine.
- Import history and rollback.
- Reconciliation Centre.
- Interactive dashboard.
- Analytics and reporting.
- Financial goals.
- Manual backup and restore.
- Excel, CSV and PDF exports.
- Synthetic testing workbook.
- Automated tests.
- Beginner installation instructions.
- User manual.
- Technical documentation.
- Financial formula documentation.
- Security documentation.
- Competitor benchmarking.
- Future product improvement roadmap.

## 26. ACCEPTANCE CRITERIA

The application is not complete until I can:

1. Install it on my Windows desktop.
2. Run it without internet access.
3. Unlock it securely.
4. Drag and drop my first historical Excel workbook.
5. Have both exact worksheets recognised automatically.
6. Review and approve the historical import.
7. See my historical financial dashboard.
8. Drag and drop the next month's workbook.
9. Have all historical and new records compared automatically.
10. Avoid duplicate historical transactions.
11. Identify possible changes and import discrepancies.
12. Approve the new records.
13. Have the database update without losing historical information.
14. Have the dashboard refresh automatically.
15. Analyse financial performance across months and years.
16. Reconcile bank transactions against detailed Costs records.
17. Generate reports.
18. Back up and restore the encrypted database.
19. Confirm that financial information has never been transmitted externally.

## 27. HOW TO WORK WITH ME

I am a beginner.

Provide clear instructions for each action I must perform.

Avoid unnecessarily complicated command-line operations.

Do not repeat questions I have already answered.

When a financial interpretation remains uncertain, show evidence from the uploaded workbook and ask for confirmation.

Make minor assumptions configurable.

Do not block unrelated development because a small detail remains unresolved.

Maintain project documentation and development progress.

Preserve working source code and create backups before significant changes.

Do not claim that something works unless it has actually been tested.

## FINAL OBJECTIVE

Build a reliable, private, highly interactive Personal Finance Command Center that I can use for years.

My monthly process must remain extremely simple:

**I drag and drop my Excel workbook. The application recognises its exact format, analyses the incoming records, compares them with my existing historical database, asks me to approve the changes and automatically updates my financial dashboard.**

The application must preserve my historical data, prevent duplicate counting, handle multiple currencies, maintain accurate balances and provide a trustworthy overview of my financial position.

The exact uploaded Excel format is the source of truth for the import architecture.

Do not build an application around an invented or hypothetical Excel structure.

Begin with Phase 0. Inspect the provided workbook, document the exact mappings, identify unresolved financial semantics, research the architecture and encryption options, and present the implementation plan.

Then proceed with the actual application development.

Do not stop after the initial research or design proposal.