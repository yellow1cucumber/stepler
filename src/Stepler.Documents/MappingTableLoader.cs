using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Stepler.Core.Interfaces;

namespace Stepler.Documents;

/// <summary>
/// Читает таблицу соответствий из CSV (разделитель , ; или таб) либо из первого листа XLSX.
/// Каждая строка — пара «было → стало»; значения очищаются от разделителей путей.
/// </summary>
public sealed class MappingTableLoader : IMappingTableLoader
{
    public IReadOnlyDictionary<string, string> Load(string path, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new FileNotFoundException("Файл таблицы соответствий не найден.", path);

        var fullPath = Path.GetFullPath(path);
        return string.Equals(Path.GetExtension(fullPath), ".xlsx", StringComparison.OrdinalIgnoreCase)
            ? LoadXlsx(fullPath, ct)
            : LoadCsv(fullPath);
    }

    private static IReadOnlyDictionary<string, string> LoadCsv(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        var separator = DetectSeparator(lines.FirstOrDefault() ?? string.Empty);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cells = SplitCsvLine(line, separator);
            if (cells.Count < 2) continue;
            var key = cells[0].Trim();
            var value = Sanitize(cells[1].Trim());
            if (key.Length == 0) continue;
            result[key] = value;
        }
        return result;
    }

    private static IReadOnlyDictionary<string, string> LoadXlsx(string path, CancellationToken ct)
    {
        using var workbook = SpreadsheetDocument.Open(path, false);
        var sheets = workbook.WorkbookPart?.Workbook?.Sheets?.Elements<Sheet>().ToList() ?? [];
        if (sheets.Count == 0) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var part = workbook.WorkbookPart?.GetPartById(sheets[0].Id!) as WorksheetPart;
        var rows = part?.Worksheet?.GetFirstChild<SheetData>()?.Elements<Row>().ToList() ?? [];
        var table = workbook.WorkbookPart?.SharedStringTablePart?.SharedStringTable;

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            var cells = row.Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>().ToList();
            if (cells.Count < 2) continue;
            var key = ReadCell(cells[0], table).Trim();
            var value = Sanitize(ReadCell(cells[1], table).Trim());
            if (key.Length == 0) continue;
            result[key] = value;
        }
        return result;
    }

    private static string ReadCell(DocumentFormat.OpenXml.Spreadsheet.Cell cell, SharedStringTable? table)
    {
        var raw = cell.CellValue?.InnerText ?? string.Empty;
        if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            return table?.Elements<SharedStringItem>().ElementAtOrDefault(index)?.InnerText ?? raw;
        return cell.DataType?.Value == CellValues.InlineString ? cell.InlineString?.InnerText ?? raw : raw;
    }

    /// <summary>Значения таблицы становятся именами, поэтому разделители путей недопустимы.</summary>
    private static string Sanitize(string value)
    {
        if (value is "." or "..") return "_";
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || char.IsControl(chars[i]))
                chars[i] = '_';
        }
        return new string(chars);
    }

    private static char DetectSeparator(string header)
    {
        var counts = new Dictionary<char, int> { [','] = 0, [';'] = 0, ['\t'] = 0 };
        var quoted = false;
        foreach (var ch in header)
        {
            if (ch == '"') quoted = !quoted;
            else if (!quoted && counts.ContainsKey(ch)) counts[ch]++;
        }
        return counts.OrderByDescending(x => x.Value).First().Key;
    }

    private static List<string> SplitCsvLine(string line, char separator)
    {
        var cells = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (ch == separator && !quoted) { cells.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        cells.Add(sb.ToString());
        return cells;
    }
}
