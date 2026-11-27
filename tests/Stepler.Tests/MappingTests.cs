using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Stepler.Core.Models;
using Stepler.Core.Services;
using Stepler.Documents;

namespace Stepler.Tests;

public class MappingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-mapping-" + Guid.NewGuid().ToString("N"));

    public MappingTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void CsvMapping_ExactName_IsApplied()
    {
        var map = Path.Combine(_root, "map.csv");
        File.WriteAllText(map, "old;new\nold_report;report_final\n", System.Text.Encoding.UTF8);
        var file = Path.Combine(_root, "old.txt");
        File.WriteAllText(file, "x");

        var plans = Execute(file, map, "exact");
        Assert.Equal("new.txt", Path.GetFileName(plans[0].PathAfter));
    }

    [Fact]
    public void CsvMapping_Contains_ReplacesLongestKeyFirst()
    {
        var map = Path.Combine(_root, "map.csv");
        File.WriteAllText(map, "old_report,документ\nreport,отчёт\n", System.Text.Encoding.UTF8);
        var file = Path.Combine(_root, "old_report_2026.txt");
        File.WriteAllText(file, "x");

        var plans = Execute(file, map, "contains");
        Assert.Equal("документ_2026.txt", Path.GetFileName(plans[0].PathAfter));
    }

    [Fact]
    public void XlsxMapping_ReadsFirstSheet()
    {
        var map = Path.Combine(_root, "map.xlsx");
        using (var workbook = SpreadsheetDocument.Create(map, SpreadsheetDocumentType.Workbook))
        {
            var part = workbook.AddWorkbookPart();
            part.Workbook = new Workbook(new Sheets(new Sheet { Id = "rId1", Name = "Map", SheetId = 1 }));
            var sheet = part.AddNewPart<WorksheetPart>("rId1");
            sheet.Worksheet = new Worksheet(new SheetData(
                new Row(new Cell { CellReference = "A1", DataType = CellValues.String, CellValue = new CellValue("было") },
                        new Cell { CellReference = "B1", DataType = CellValues.String, CellValue = new CellValue("стало") }),
                new Row(new Cell { CellReference = "A2", DataType = CellValues.String, CellValue = new CellValue("old") },
                        new Cell { CellReference = "B2", DataType = CellValues.String, CellValue = new CellValue("new") })));
        }
        var file = Path.Combine(_root, "old.txt");
        File.WriteAllText(file, "x");

        var plans = Execute(file, map, "exact");
        Assert.Equal("new.txt", Path.GetFileName(plans[0].PathAfter));
    }

    [Fact]
    public void CsvMapping_PathSeparatorsInValue_AreSanitized()
    {
        var map = Path.Combine(_root, "map.csv");
        File.WriteAllText(map, "old;..\\evil\n", System.Text.Encoding.UTF8);
        var file = Path.Combine(_root, "old.txt");
        File.WriteAllText(file, "x");

        var plans = Execute(file, map, "exact");
        Assert.Equal(".._evil.txt", Path.GetFileName(plans[0].PathAfter));
        Assert.NotEqual(PlanStatus.Error, plans[0].Status);
    }

    [Fact]
    public void MissingMappingFile_ThrowsWithClearMessage()
    {
        var file = Path.Combine(_root, "old.txt");
        File.WriteAllText(file, "x");
        var executor = new GraphExecutor(new FileScanner(), [], new MappingTableLoader());
        var graph = Graph(Path.Combine(_root, "missing.csv"), "exact");

        var ex = Assert.Throws<FileNotFoundException>(() => executor.Execute(graph, [file]));
        Assert.Contains("не найден", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private IReadOnlyList<FilePlan> Execute(string file, string map, string mode)
    {
        var executor = new GraphExecutor(new FileScanner(), [], new MappingTableLoader());
        return executor.Execute(Graph(map, mode), [file]);
    }

    private static GraphModel Graph(string map, string mode)
        => new()
        {
            Nodes =
            [
                new GraphNode
                {
                    Id = "n1", Type = NodeType.NameRule,
                    Params = new Dictionary<string, object?>
                    {
                        ["mode"] = "mapping",
                        ["mappingFile"] = map,
                        ["mappingMode"] = mode,
                    },
                },
            ],
            Edges = [],
        };

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
