namespace FinanceCommandCenter.Core.Import;

/// <summary>How a dataset was (or was not) found in the workbook.</summary>
public enum DetectionStatus
{
    /// <summary>All required columns found on exactly one sheet.</summary>
    Recognised,
    /// <summary>No sheet looks like this dataset.</summary>
    NotFound,
    /// <summary>A sheet partly matches: required headers are missing or renamed. Mapping must be confirmed.</summary>
    NeedsMapping,
    /// <summary>Several sheets match equally well.</summary>
    Ambiguous,
}

public sealed record SheetDetection(
    DatasetKind Kind,
    DetectionStatus Status,
    string? SheetName,
    int HeaderRowNumber,
    IReadOnlyDictionary<string, int> ColumnIndexes,
    IReadOnlyList<string> MissingRequired,
    IReadOnlyList<string> MissingOptional,
    IReadOnlyList<string> ExtraHeaders,
    bool MatchedByName,
    string Explanation)
{
    public bool IsUsable => Status == DetectionStatus.Recognised;
}

/// <summary>
/// Finds the bank and Costs sheets by their column headers first and their names second (SPEC §2, D17).
/// Column order does not matter. Header text tolerates only whitespace and capitalisation differences.
/// </summary>
public static class SheetDetector
{
    /// <summary>The header row must be within the first rows of the sheet.</summary>
    public const int HeaderSearchRows = 10;

    public static IReadOnlyList<SheetDetection> Detect(RawWorkbook workbook) =>
        Schemas.All.Select(schema => Detect(workbook, schema)).ToList();

    /// <param name="aliases">
    /// Header names the user confirmed earlier for a column (normalised header → column key), e.g.
    /// "subcategory" → Categories2. Remembered per dataset so the next import is recognised without asking.
    /// </param>
    public static SheetDetection Detect(RawWorkbook workbook, DatasetSchema schema, IReadOnlyDictionary<string, string>? aliases = null)
    {
        var candidates = workbook.Sheets
            .Select(sheet => Evaluate(sheet, schema, aliases))
            .Where(c => c is not null)
            .Select(c => c!)
            .ToList();

        var complete = candidates.Where(c => c.MissingRequired.Count == 0 && c.DuplicateHeaders.Count == 0).ToList();
        if (complete.Count > 1)
        {
            var byName = complete.Where(c => Schemas.SheetNameMatches(c.Sheet.Name, schema)).ToList();
            if (byName.Count == 1) complete = byName;
        }

        if (complete.Count == 1)
        {
            var c = complete[0];
            var byName = Schemas.SheetNameMatches(c.Sheet.Name, schema);
            var explanation = byName
                ? $"Found on sheet '{c.Sheet.Name}' (header row {c.HeaderRow})."
                : $"Found on sheet '{c.Sheet.Name}' by its column headers (the usual name is '{schema.PreferredSheetNames[0]}').";
            return new SheetDetection(schema.Kind, DetectionStatus.Recognised, c.Sheet.Name, c.HeaderRow, c.Columns,
                [], c.MissingOptional, c.Extra, byName, explanation);
        }

        if (complete.Count > 1)
        {
            var names = string.Join("', '", complete.Select(c => c.Sheet.Name));
            return Empty(schema, DetectionStatus.Ambiguous,
                $"Several sheets look like {schema.DisplayName}: '{names}'. Remove or rename the extra sheet.");
        }

        // No complete match: report the best partial match so the user can see what is missing.
        var best = candidates
            .OrderByDescending(c => c.MatchedRequired)
            .ThenByDescending(c => Schemas.SheetNameMatches(c.Sheet.Name, schema))
            .FirstOrDefault();
        var requiredCount = schema.RequiredColumns.Count();
        if (best is not null && (best.MatchedRequired * 2 >= requiredCount || Schemas.SheetNameMatches(best.Sheet.Name, schema)))
        {
            var problems = new List<string>();
            if (best.MissingRequired.Count > 0) problems.Add("missing columns: " + string.Join(", ", best.MissingRequired));
            if (best.DuplicateHeaders.Count > 0) problems.Add("repeated columns: " + string.Join(", ", best.DuplicateHeaders));
            return new SheetDetection(schema.Kind, DetectionStatus.NeedsMapping, best.Sheet.Name, best.HeaderRow, best.Columns,
                best.MissingRequired, best.MissingOptional, best.Extra, Schemas.SheetNameMatches(best.Sheet.Name, schema),
                $"Sheet '{best.Sheet.Name}' looks like {schema.DisplayName} but has {string.Join("; ", problems)}. " +
                "Import is stopped until the columns are fixed or the mapping is confirmed.");
        }

        return Empty(schema, DetectionStatus.NotFound, $"No sheet with the {schema.DisplayName} columns was found.");
    }

    private static SheetDetection Empty(DatasetSchema schema, DetectionStatus status, string explanation) =>
        new(schema.Kind, status, null, 0, new Dictionary<string, int>(), [], [], [], false, explanation);

    private sealed record Candidate(
        RawSheet Sheet, int HeaderRow, Dictionary<string, int> Columns, int MatchedRequired,
        List<string> MissingRequired, List<string> MissingOptional, List<string> Extra, List<string> DuplicateHeaders);

    private static Candidate? Evaluate(RawSheet sheet, DatasetSchema schema, IReadOnlyDictionary<string, string>? aliases)
    {
        Candidate? best = null;
        foreach (var row in sheet.Rows.Take(HeaderSearchRows))
        {
            var columns = new Dictionary<string, int>();
            var duplicates = new List<string>();
            var extra = new List<string>();
            for (var i = 0; i < row.Cells.Count; i++)
            {
                var cell = row.Cells[i];
                if (cell.Kind != CellKind.Text) continue;
                var normalized = Schemas.NormalizeHeader(cell.Text);
                if (normalized.Length == 0) continue;
                var spec = schema.Columns.FirstOrDefault(c => Schemas.NormalizeHeader(c.Header) == normalized)
                           ?? (aliases is not null && aliases.TryGetValue(normalized, out var key)
                               ? schema.Columns.FirstOrDefault(c => c.Key == key)
                               : null);
                if (spec is null) { extra.Add(cell.Text.Trim()); continue; }
                if (!columns.TryAdd(spec.Key, i)) duplicates.Add(spec.Header);
            }

            var matchedRequired = schema.RequiredColumns.Count(c => columns.ContainsKey(c.Key));
            if (matchedRequired == 0) continue;
            if (best is not null && matchedRequired <= best.MatchedRequired) continue;

            best = new Candidate(sheet, row.RowNumber, columns, matchedRequired,
                schema.RequiredColumns.Where(c => !columns.ContainsKey(c.Key)).Select(c => c.Header).ToList(),
                schema.Columns.Where(c => !c.Required && !columns.ContainsKey(c.Key)).Select(c => c.Header).ToList(),
                extra, duplicates);
        }
        return best;
    }
}
