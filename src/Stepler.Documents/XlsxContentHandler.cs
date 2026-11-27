using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Cell = DocumentFormat.OpenXml.Spreadsheet.Cell;
using Row = DocumentFormat.OpenXml.Spreadsheet.Row;
using Text = DocumentFormat.OpenXml.Spreadsheet.Text;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Documents;

/// <summary>Заменяет значения ячеек. Формулы по умолчанию не трогаются.</summary>
public sealed class XlsxContentHandler : IContentHandler
{
    public bool CanHandle(string extension)
        => string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase);

    public DocumentStructure Parse(string path, CancellationToken ct)
    {
        using var workbook = SpreadsheetDocument.Open(path, false);
        var result = new DocumentStructure { Path = path };
        var sheets = workbook.WorkbookPart?.Workbook?.Sheets?.Elements<Sheet>().ToList() ?? [];
        var table = workbook.WorkbookPart?.SharedStringTablePart?.SharedStringTable;

        for (var si = 0; si < sheets.Count; si++)
        {
            ct.ThrowIfCancellationRequested();
            var sheetNode = new StructureNode
            {
                Path = $"sheet[{si}]",
                Display = sheets[si].Name?.Value ?? $"Sheet {si + 1}",
            };
            var part = workbook.WorkbookPart?.GetPartById(sheets[si].Id!) as WorksheetPart;
            var rows = part?.Worksheet?.GetFirstChild<SheetData>()?.Elements<Row>().ToList() ?? [];
            for (var ri = 0; ri < rows.Count; ri++)
            {
                var rowNode = new StructureNode { Path = $"sheet[{si}].row[{ri}]", Display = $"Строка {(rows[ri].RowIndex?.Value ?? (uint)(ri + 1))}" };
                var cells = rows[ri].Elements<Cell>().ToList();
                for (var ci = 0; ci < cells.Count; ci++)
                {
                    var cell = cells[ci];
                    if (cell.CellFormula is not null)
                        continue;
                    var reference = cell.CellReference?.Value ?? ColumnName(ci + 1);
                    var value = ReadCell(cell, table);
                    rowNode.Children.Add(new StructureNode
                    {
                        Path = $"sheet[{si}].row[{ri}].cell[{reference}]",
                        Display = $"{reference}: {Trim(value)}",
                        OldValue = value,
                    });
                }
                if (rowNode.Children.Count > 0)
                    sheetNode.Children.Add(rowNode);
            }
            if (sheetNode.Children.Count > 0)
                result.Roots.Add(sheetNode);
        }
        return result;
    }

    public IReadOnlyList<ContentEdit> ComputeEdits(DocumentStructure doc, IReadOnlyList<IContentRule> rules, CancellationToken ct)
    {
        var edits = new List<ContentEdit>();
        var deleteRules = rules.Where(r => r.Spec.Mode == "delete").ToList();
        foreach (var sheet in doc.Roots)
        foreach (var row in sheet.Children)
        foreach (var cell in row.Children)
        {
            ct.ThrowIfCancellationRequested();
            var original = cell.OldValue ?? string.Empty;
            var deleteRule = deleteRules.FirstOrDefault(r => RuleEngine.Matches(r.Spec, original));
            if (deleteRule is not null)
            {
                edits.Add(new ContentEdit(cell.Path, original, string.Empty, deleteRule.Id, deleteRule.Spec, Delete: true));
                continue;
            }

            var current = original;
            IContentRule? last = null;
            foreach (var rule in rules)
                current = (last = rule).Apply(current);
            if (!string.Equals(original, current, StringComparison.Ordinal) && last is not null)
                edits.Add(new ContentEdit(cell.Path, original, current, last.Id, last.Spec));
        }
        return edits;
    }

    public void WriteEdits(string sourcePath, string tempPath, IReadOnlyList<ContentEdit> edits)
    {
        File.Copy(sourcePath, tempPath, overwrite: true);
        using var workbook = SpreadsheetDocument.Open(tempPath, true);
        var sheets = workbook.WorkbookPart?.Workbook?.Sheets?.Elements<Sheet>().ToList() ?? [];
        var table = workbook.WorkbookPart?.SharedStringTablePart?.SharedStringTable;

        foreach (var edit in edits)
        {
            var parts = edit.NodePath.Split(['[', ']', '.'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 6 || parts[0] != "sheet" || parts[2] != "row" || parts[4] != "cell")
                continue;
            if (!int.TryParse(parts[1], out var si) || !int.TryParse(parts[3], out var ri) || si >= sheets.Count)
                continue;

            var part = workbook.WorkbookPart?.GetPartById(sheets[si].Id!) as WorksheetPart;
            var rows = part?.Worksheet?.GetFirstChild<SheetData>()?.Elements<Row>().ToList() ?? [];
            if (ri >= rows.Count) continue;
            var cells = rows[ri].Elements<Cell>().ToList();
            var cell = cells.FirstOrDefault(c => string.Equals(c.CellReference?.Value, parts[5], StringComparison.OrdinalIgnoreCase));
            if (cell is null || cell.CellFormula is not null)
                continue;

            if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(cell.CellValue?.InnerText, out var index))
            {
                var item = table?.Elements<SharedStringItem>().ElementAtOrDefault(index);
                if (item is not null)
                {
                    item.RemoveAllChildren<Text>();
                    item.Append(new Text(edit.NewValue));
                }
            }
            else if (cell.DataType?.Value == CellValues.InlineString)
            {
                cell.InlineString = new InlineString(new Text(edit.NewValue));
            }
            else
            {
                cell.CellValue = new CellValue(edit.NewValue);
                cell.DataType = CellValues.String;
            }
        }
    }

    private static string ReadCell(Cell cell, SharedStringTable? table)
    {
        var raw = cell.CellValue?.InnerText ?? string.Empty;
        if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(raw, out var index))
            return table?.Elements<SharedStringItem>().ElementAtOrDefault(index)?.InnerText ?? raw;
        return cell.DataType?.Value == CellValues.InlineString
            ? cell.InlineString?.InnerText ?? raw
            : raw;
    }

    private static string ColumnName(int column)
    {
        var name = string.Empty;
        while (column > 0)
        {
            column--;
            name = (char)('A' + column % 26) + name;
            column /= 26;
        }
        return name;
    }

    private static string Trim(string value)
        => value.Length <= 100 ? value : value[..100] + "…";
}
