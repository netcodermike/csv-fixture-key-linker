using System.Text.Json;
using Microsoft.VisualBasic.FileIO;
using System.Text;

try
{
    if (args.Length != 1)
        throw new ArgumentException("Pass one path to a JSON input file, such as sample.json.");
    string path = Path.GetFullPath(args[0]);
    using var data = JsonDocument.Parse(File.ReadAllText(path));
    Console.WriteLine(JsonSerializer.Serialize(
        Analyze(data.RootElement, Path.GetDirectoryName(path)!),
        new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    return 0;
}
catch (Exception error) when (error is IOException or JsonException or FormatException
                               or ArgumentException or InvalidOperationException
                               or KeyNotFoundException or ArithmeticException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

static string RequiredText(JsonElement item, string property)
{
    string? value = item.GetProperty(property).GetString();
    if (string.IsNullOrWhiteSpace(value))
        throw new ArgumentException($"{property} needs a value.");
    return value;
}

static object Analyze(JsonElement input, string directory)
{
    var tables = new Dictionary<string, FixtureTable>(StringComparer.Ordinal);
    var issues = new List<Issue>();
    foreach (JsonElement entry in input.GetProperty("tables").EnumerateArray())
    {
        string name = RequiredText(entry, "name");
        string key = RequiredText(entry, "key");
        string relative = RequiredText(entry, "path");
        if (!tables.TryAdd(name, ReadTable(name, key, ResolveCsv(directory, relative), issues)))
            throw new ArgumentException($"Duplicate table '{name}'.");
    }
    if (tables.Count == 0)
        throw new ArgumentException("List at least one table.");

    var links = new HashSet<(string Table, string Column, string Target)>();
    foreach (JsonElement entry in input.GetProperty("relationships").EnumerateArray())
    {
        string source = RequiredText(entry, "fromTable");
        string column = RequiredText(entry, "fromColumn");
        string target = RequiredText(entry, "toTable");
        bool allowBlank = entry.TryGetProperty("allowBlank", out JsonElement rule) && rule.GetBoolean();
        if (!tables.TryGetValue(source, out FixtureTable? from) || !tables.TryGetValue(target, out FixtureTable? to))
            throw new ArgumentException($"Unknown table in the relationship '{source}' to '{target}'.");
        if (!from.Columns.TryGetValue(column, out int index))
            throw new ArgumentException($"Column '{source}.{column}' does not exist.");
        if (!links.Add((source, column, target)))
            throw new ArgumentException($"Duplicate relationship '{source}.{column}' to '{target}'.");

        for (int row = 0; row < from.Rows.Count; row++)
        {
            string key = from.Rows[row][index];
            if (key.Length == 0 && allowBlank)
                continue;
            if (key.Length == 0 || !to.Keys.TryGetValue(key, out int count))
                issues.Add(new Issue("unresolved-reference", source, row + 1, column, key, target));
            else if (count > 1)
                issues.Add(new Issue("ambiguous-reference", source, row + 1, column, key, target));
        }
    }

    return new
    {
        tableCount = tables.Count,
        relationshipCount = links.Count,
        dataRecordCount = tables.Values.Sum(table => table.Rows.Count),
        issueCount = issues.Count,
        clean = issues.Count == 0,
        issues
    };
}

static string ResolveCsv(string directory, string relative)
{
    if (Path.IsPathRooted(relative))
        throw new ArgumentException("CSV paths must be relative to the manifest.");
    string full = Path.GetFullPath(relative, directory);
    string normalized = Path.GetRelativePath(directory, full);
    if (normalized == ".." || normalized.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        throw new ArgumentException("CSV paths must stay inside the manifest directory.");
    return full;
}

static FixtureTable ReadTable(string name, string key, string path, List<Issue> issues)
{
    using var parser = new TextFieldParser(path, new UTF8Encoding(false, true));
    parser.SetDelimiters(",");
    parser.TrimWhiteSpace = false;
    try
    {
        string[] headers = parser.ReadFields() ?? [];
        if (headers.Length == 0 || headers.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException($"Table '{name}' needs a nonempty header for every column.");
        if (headers.Distinct(StringComparer.Ordinal).Count() != headers.Length)
            throw new ArgumentException($"Table '{name}' has duplicate column names.");
        var columns = headers.Select((header, index) => (header, index))
            .ToDictionary(column => column.header, column => column.index, StringComparer.Ordinal);
        if (!columns.TryGetValue(key, out int keyIndex))
            throw new ArgumentException($"Primary key column '{key}' is missing in '{name}'.");

        var rows = new List<string[]>();
        var keys = new Dictionary<string, int>(StringComparer.Ordinal);
        while (!parser.EndOfData)
        {
            string[] row = parser.ReadFields() ?? [];
            int record = rows.Count + 1;
            if (row.Length != headers.Length)
                throw new ArgumentException($"Record {record} in '{name}' has an unexpected column count.");
            rows.Add(row);
            string keyValue = row[keyIndex];
            if (keyValue.Length == 0)
                issues.Add(new Issue("missing-primary-key", name, record, key, keyValue, null));
            else if (keys.TryGetValue(keyValue, out int count))
            {
                keys[keyValue] = count + 1;
                issues.Add(new Issue("duplicate-primary-key", name, record, key, keyValue, null));
            }
            else
                keys.Add(keyValue, 1);
        }
        return new FixtureTable(columns, rows, keys);
    }
    catch (MalformedLineException error)
    {
        throw new ArgumentException($"Table '{name}' has invalid CSV near line {error.LineNumber}.", error);
    }
}

sealed record FixtureTable(Dictionary<string, int> Columns, List<string[]> Rows, Dictionary<string, int> Keys);
sealed record Issue(string Kind, string Table, int Record, string Column, string Value, string? TargetTable);
