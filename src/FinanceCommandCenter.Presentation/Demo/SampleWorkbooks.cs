using ClosedXML.Excel;

namespace FinanceCommandCenter.Presentation.Demo;

/// <summary>
/// Generates SYNTHETIC workbooks in the user's exact format (CLAUDE.md rule 2: made-up data only).
/// Used by the online demo's sample buttons and by the automated tests. Every name, amount and
/// description is invented; the generator is deterministic (same output every time).
/// </summary>
public static class SampleWorkbooks
{
    public sealed record Sample(string Key, string Title, string Description, string FileName, Func<byte[]> Build);

    public static IReadOnlyList<Sample> All { get; } =
    [
        new("clean", "Clean workbook", "Three months of made-up bank and Costs rows in the exact format. Import this first.",
            "sample-clean.xlsx", Clean),
        new("next-month", "Next month's workbook", "The same history plus November. One category and one description were edited in Excel.",
            "sample-next-month.xlsx", NextMonth),
        new("problems", "Workbook with problems", "Renamed sheets, reordered and missing columns, bad dates, a balance break and duplicates.",
            "sample-with-problems.xlsx", WithProblems),
        new("empty-costs", "Empty Costs sheet", "Bank rows only; the Costs sheet has just its headers (valid).",
            "sample-empty-costs.xlsx", EmptyCosts),
        new("savings", "Savings account", "A second account: monthly deposits into a made-up savings account (from August they pair with the current account's transfers). Add a savings account in Account Overview, choose it above, then import this.",
            "sample-savings.xlsx", Savings),
        new("needs-mapping", "Changed headers", "The Costs sheet has a renamed column, so the import must stop and ask.",
            "sample-changed-headers.xlsx", ChangedHeaders),
    ];

    public static readonly string[] BankHeaders = ["Transaction Date", "valuedate", "Initial amount", "Amount left", "Cost", "Description"];
    public static readonly string[] CostsHeaders = ["Date", "Description", "Category", "Categories 2", "Cost", "Currency", "Name 1", "Name 2"];

    /// <summary>A made-up bank movement.</summary>
    public sealed record BankMove(DateOnly Date, int ValueDateOffsetDays, decimal Amount, string Description);

    public static byte[] Clean()
    {
        using var wb = new XLWorkbook();
        WriteBank(wb.AddWorksheet("account overview"), BankHeaders, GenerateBankMoves(), 2450.00m);
        WriteCosts(wb.AddWorksheet("costs"), CostsHeaders, GenerateCosts());
        return Save(wb);
    }

    /// <summary>
    /// The monthly follow-up to <see cref="Clean"/>: the same rows (full history) plus a fourth month, with one
    /// Costs category and one bank description edited, as happens when the user tidies up the workbook (D10, D18).
    /// </summary>
    public static byte[] NextMonth()
    {
        using var wb = new XLWorkbook();
        var moves = GenerateBankMoves(lastMonth: 11);
        moves[4] = moves[4] with { Description = moves[4].Description + " - receipt checked" };
        WriteBank(wb.AddWorksheet("account overview"), BankHeaders, moves, 2450.00m);
        var costs = GenerateCosts();
        costs[0] = costs[0] with { Category = "Household", Category2 = "Cleaning" };
        costs.AddRange(
        [
            new(new DateOnly(2026, 11, 2), "Weekly groceries", "Groceries", "Supermarket", 61.35m, "EUR", "Alex", ""),
            new(new DateOnly(2026, 11, 7), "Train tickets", "Transport", "Public transport", 23.80m, "EUR", "Sam", ""),
            new(new DateOnly(2026, 11, 14), "Cinema evening", "Leisure", "Going out", 27.00m, "EUR", "Alex", "Sam"),
        ]);
        WriteCosts(wb.AddWorksheet("costs"), CostsHeaders, costs.OrderBy(r => r.Date).ToList());
        return Save(wb);
    }

    public static byte[] EmptyCosts()
    {
        using var wb = new XLWorkbook();
        WriteBank(wb.AddWorksheet("account overview"), BankHeaders, GenerateBankMoves().Take(12).ToList(), 980.40m);
        WriteCosts(wb.AddWorksheet("costs"), CostsHeaders, []);
        return Save(wb);
    }

    /// <summary>A bank sheet for a second (savings) account; the Costs sheet is empty.</summary>
    public static byte[] Savings()
    {
        using var wb = new XLWorkbook();
        var moves = new List<BankMove>();
        for (var m = 1; m <= 11; m++)
        {
            // From August the deposits are the "Transfer to savings" payments of the sample current account (transfer pairing demo).
            moves.Add(m < 8
                ? new(new DateOnly(2026, m, 3), 0, 150.00m, "Monthly transfer to savings (sample)")
                : new(new DateOnly(2026, m, 27), 0, 250.00m, "Transfer from current account (sample)"));
            if (m % 3 == 0) moves.Add(new(new DateOnly(2026, m, 28), 1, 0.85m * m, "Interest (sample)"));
        }
        WriteBank(wb.AddWorksheet("account overview"), BankHeaders, moves, 5000.00m);
        WriteCosts(wb.AddWorksheet("costs"), CostsHeaders, []);
        return Save(wb);
    }

    public static byte[] ChangedHeaders()
    {
        using var wb = new XLWorkbook();
        WriteBank(wb.AddWorksheet("account overview"), BankHeaders, GenerateBankMoves().Take(10).ToList(), 1200m);
        var headers = (string[])CostsHeaders.Clone();
        headers[3] = "Subcategory"; // was "Categories 2"
        WriteCosts(wb.AddWorksheet("costs"), headers, GenerateCosts().Take(8).ToList());
        return Save(wb);
    }

    public static byte[] WithProblems()
    {
        using var wb = new XLWorkbook();

        // Bank: renamed sheet, no Description column (D18 warning), and several problems.
        var bank = wb.AddWorksheet("Bank export");
        string[] bankHeaders = ["Transaction Date", "valuedate", "Initial amount", "Amount left", "Cost"];
        var moves = GenerateBankMoves().Take(14).ToList();
        var lastRow = WriteBank(bank, bankHeaders, moves, 1500.00m);
        bank.Row(10).Delete(); // a missing transaction -> Level 2 break
        lastRow--;
        bank.Cell(4, 4).Value = bank.Cell(4, 4).GetDouble() + 10; // Level 1: Amount left off by 10,00
        bank.Cell(5, 1).Value = 20260915;                         // YYYYMMDD in the Transaction Date column
        bank.Cell(7, 2).Value = "2026-13-01";                     // impossible value date
        // Exact copy of the last row (possible duplicate).
        for (var c = 1; c <= bankHeaders.Length; c++) bank.Cell(lastRow + 1, c).Value = bank.Cell(lastRow, c).Value;

        // Costs: renamed sheet, columns reordered, an extra column, and row problems.
        var costs = wb.AddWorksheet("Expenses 2026");
        string[] costHeaders = ["Cost", "Currency", "Date", "Description", "Category", "Categories 2", "Name 1", "Name 2", "Notes"];
        for (var c = 0; c < costHeaders.Length; c++) costs.Cell(1, c + 1).Value = costHeaders[c];
        var rows = GenerateCosts().Take(10).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = i + 2; var x = rows[i];
            costs.Cell(r, 1).Value = (double)x.Cost;
            costs.Cell(r, 2).Value = x.Currency;
            SetDate(costs.Cell(r, 3), x.Date);
            costs.Cell(r, 4).Value = x.Description;
            costs.Cell(r, 5).Value = x.Category;
            costs.Cell(r, 6).Value = x.Category2;
            costs.Cell(r, 7).Value = x.Name1;
            costs.Cell(r, 8).Value = x.Name2;
        }
        costs.Cell(3, 3).Value = "31/02/2026";   // not a real date, wrong format
        costs.Cell(4, 3).Value = "15-09-2026";   // text date in dd-MM-yyyy: accepted with a warning
        costs.Cell(5, 1).Value = "1.234";        // ambiguous amount text
        costs.Cell(6, 2).Value = "Euro";         // not a currency code
        costs.Cell(7, 4).Value = "";             // empty description
        for (var c = 1; c <= 8; c++) costs.Cell(12, c).Value = costs.Cell(11, c).Value; // identical purchase
        costs.Cell(2, 9).Value = "made-up note";
        return Save(wb);
    }

    // ---------- made-up data ----------

    public static List<BankMove> GenerateBankMoves(int lastMonth = 10)
    {
        var rng = new Random(20261130);
        var moves = new List<BankMove>();
        string[] shops = ["Example Supermarket", "Corner Bakery (sample)", "Demo Pharmacy", "Sample Bookshop", "Test Petrol Station"];
        for (var month = 8; month <= lastMonth; month++)
        {
            moves.Add(new(new DateOnly(2026, month, 1), 0, 2850.00m, "Salary - Example Employer BV"));
            moves.Add(new(new DateOnly(2026, month, 2), 1, -1150.00m, "Rent - Sample Housing"));
            moves.Add(new(new DateOnly(2026, month, 5), 2, -64.90m, "Energy - Demo Utilities"));
            for (var i = 0; i < 9; i++)
            {
                var day = 6 + i * 2 + rng.Next(0, 2);
                var amount = -Math.Round((decimal)(rng.NextDouble() * 85 + 6), 2);
                moves.Add(new(new DateOnly(2026, month, day), rng.Next(0, 3), amount, shops[rng.Next(shops.Length)]));
            }
            if (month == 9) moves.Add(new(new DateOnly(2026, 9, 20), 0, -40.00m, "Cash withdrawal - Demo ATM"));
            moves.Add(new(new DateOnly(2026, month, 27), 0, -250.00m, "Transfer to savings (sample)"));
        }
        return moves.OrderBy(m => m.Date).ToList();
    }

    public sealed record CostRow(DateOnly Date, string Description, string Category, string Category2, decimal Cost, string Currency, string Name1, string Name2);

    public static List<CostRow> GenerateCosts()
    {
        var rng = new Random(1130);
        (string Desc, string Cat, string Cat2)[] items =
        [
            ("Weekly groceries", "Groceries", "Supermarket"), ("Bread and pastries", "Groceries", "Bakery"),
            ("Train tickets", "Transport", "Public transport"), ("Fuel", "Transport", "Car"),
            ("Cinema evening", "Leisure", "Going out"), ("Paperback novel", "Leisure", "Books"),
            ("Cold medicine", "Health", "Pharmacy"), ("Birthday present", "Gifts", "Family"),
        ];
        string[] names = ["Alex", "Sam", ""];
        var rows = new List<CostRow>();
        for (var i = 0; i < 30; i++)
        {
            var it = items[rng.Next(items.Length)];
            var date = new DateOnly(2026, 8, 1).AddDays(rng.Next(0, 92));
            var cost = Math.Round((decimal)(rng.NextDouble() * 70 + 3), 2);
            var n1 = names[rng.Next(2)];
            var n2 = rng.Next(3) == 0 ? names[1 - Array.IndexOf(names, n1)] : "";
            rows.Add(new(date, it.Desc, it.Cat, it.Cat2, cost, "EUR", n1, n2));
        }
        rows.Add(new(new DateOnly(2026, 9, 18), "Returned shoes (refund)", "Clothing", "Shoes", -39.95m, "EUR", "Sam", ""));
        rows.AddRange(Receipts());
        rows.Add(new(new DateOnly(2026, 10, 3), "Online course (made-up)", "Education", "Courses", 49.00m, "USD", "Alex", ""));
        return rows.OrderBy(r => r.Date).ToList();
    }

    /// <summary>
    /// Costs rows that belong to bank payments (Phase 5 reconciliation demo): per month one receipt with the exact
    /// amount, one payment split into two receipts, the energy bill, and two purchases paid with withdrawn cash.
    /// </summary>
    private static IEnumerable<CostRow> Receipts()
    {
        var shopItems = new Dictionary<string, (string Desc, string Cat, string Cat2)>
        {
            ["Example Supermarket"] = ("Weekly groceries", "Groceries", "Supermarket"),
            ["Corner Bakery (sample)"] = ("Bread and pastries", "Groceries", "Bakery"),
            ["Demo Pharmacy"] = ("Cold medicine", "Health", "Pharmacy"),
            ["Sample Bookshop"] = ("Paperback novel", "Leisure", "Books"),
            ["Test Petrol Station"] = ("Fuel", "Transport", "Car"),
        };
        var moves = GenerateBankMoves();
        foreach (var month in moves.GroupBy(m => m.Date.Month))
        {
            var shops = month.Where(m => shopItems.ContainsKey(m.Description)).ToList();
            var one = shops[0];
            var item = shopItems[one.Description];
            yield return new(one.Date, item.Desc, item.Cat, item.Cat2, -one.Amount, "EUR", "Alex", "");
            var two = shops[1];
            var first = Math.Round(-two.Amount * 0.6m, 2);
            item = shopItems[two.Description];
            yield return new(two.Date, item.Desc, item.Cat, item.Cat2, first, "EUR", "Sam", "");
            yield return new(two.Date, "Cleaning supplies", "Household", "Cleaning", -two.Amount - first, "EUR", "Sam", "");
            var energy = month.Single(m => m.Description.StartsWith("Energy", StringComparison.Ordinal));
            yield return new(energy.Date, "Energy bill", "Housing", "Energy", -energy.Amount, "EUR", "Alex", "Sam");
        }
        yield return new(new DateOnly(2026, 9, 21), "Market stall (paid in cash)", "Groceries", "Market", 12.50m, "EUR", "Alex", "");
        yield return new(new DateOnly(2026, 9, 23), "Haircut (paid in cash)", "Personal care", "Hairdresser", 22.00m, "EUR", "Sam", "");
    }

    // ---------- writing ----------

    /// <summary>Writes moves oldest-first with a consistent balance chain. Returns the last row number.</summary>
    public static int WriteBank(IXLWorksheet ws, string[] headers, IReadOnlyList<BankMove> moves, decimal openingBalance)
    {
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        var balance = openingBalance;
        var row = 1;
        foreach (var m in moves)
        {
            row++;
            var after = balance + m.Amount;
            ws.Cell(row, 1).Value = m.Date.ToDateTime(TimeOnly.MinValue).ToOADate(); // Excel serial, like 44440
            ws.Cell(row, 2).Value = int.Parse(m.Date.AddDays(m.ValueDateOffsetDays).ToString("yyyyMMdd"));
            ws.Cell(row, 3).Value = (double)balance;
            ws.Cell(row, 4).Value = (double)after;
            ws.Cell(row, 5).Value = (double)m.Amount;
            if (headers.Length > 5) ws.Cell(row, 6).Value = m.Description;
            balance = after;
        }
        return row;
    }

    public static void WriteCosts(IXLWorksheet ws, string[] headers, IReadOnlyList<CostRow> rows)
    {
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        for (var i = 0; i < rows.Count; i++)
        {
            var r = i + 2; var x = rows[i];
            SetDate(ws.Cell(r, 1), x.Date);
            ws.Cell(r, 2).Value = x.Description;
            ws.Cell(r, 3).Value = x.Category;
            ws.Cell(r, 4).Value = x.Category2;
            ws.Cell(r, 5).Value = (double)x.Cost;
            ws.Cell(r, 6).Value = x.Currency;
            ws.Cell(r, 7).Value = x.Name1;
            ws.Cell(r, 8).Value = x.Name2;
        }
    }

    public static void SetDate(IXLCell cell, DateOnly date)
    {
        cell.Value = date.ToDateTime(TimeOnly.MinValue);
        cell.Style.DateFormat.Format = "dd-mm-yyyy";
    }

    public static byte[] Save(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
