using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Stepler.Core.Models;
using Stepler.Core.Services;
using Stepler.Documents;
using Cell = DocumentFormat.OpenXml.Spreadsheet.Cell;
using Row = DocumentFormat.OpenXml.Spreadsheet.Row;
using WRun = DocumentFormat.OpenXml.Wordprocessing.Run;
using WText = DocumentFormat.OpenXml.Wordprocessing.Text;
using WRpr = DocumentFormat.OpenXml.Wordprocessing.RunProperties;
using WBold = DocumentFormat.OpenXml.Wordprocessing.Bold;

namespace Stepler.Tests;

public class DocumentTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-docs-" + Guid.NewGuid().ToString("N"));

    public DocumentTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void Docx_Handler_PreservesFormatting_AndReplacesText()
    {
        var path = Path.Combine(_root, "sample.docx");
        using (var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(
                new DocumentFormat.OpenXml.Wordprocessing.Body(
                    new DocumentFormat.OpenXml.Wordprocessing.Paragraph(
                        new WRun(new WRpr(new WBold()), new WText("old value")))));
        }

        var handler = new DocxContentHandler();
        var structure = handler.Parse(path, CancellationToken.None);
        var rule = new ContentRule(new RuleSpec("r", "old", "new", false));
        var edits = handler.ComputeEdits(structure, [rule], CancellationToken.None);
        Assert.Single(edits);

        var target = Path.Combine(_root, "sample-out.docx");
        handler.WriteEdits(path, target, edits);

        using var result = WordprocessingDocument.Open(target, false);
        var run = result.MainDocumentPart!.Document!.Body!
            .Elements<DocumentFormat.OpenXml.Wordprocessing.Paragraph>().First().Elements<WRun>().First();
        Assert.Equal("new value", run.Elements<WText>().First().Text);
        Assert.NotNull(run.Elements<WRpr>().FirstOrDefault()?.Elements<WBold>().FirstOrDefault());
    }

    [Fact]
    public void Xlsx_Handler_PreservesFormulas_AndReplacesCellValue()
    {
        var path = Path.Combine(_root, "sample.xlsx");
        using (var workbook = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook))
        {
            var bookPart = workbook.AddWorkbookPart();
            bookPart.Workbook = new Workbook(new Sheets(new Sheet { Id = "rId1", Name = "Sheet1", SheetId = 1 }));
            var sheetPart = bookPart.AddNewPart<WorksheetPart>("rId1");
            sheetPart.Worksheet = new Worksheet(new SheetData(
                new Row(
                    new Cell { CellReference = "A1", DataType = CellValues.String, CellValue = new CellValue("old") },
                    new Cell { CellReference = "B1", CellFormula = new CellFormula("A1"), CellValue = new CellValue("old") })));
        }

        var handler = new XlsxContentHandler();
        var structure = handler.Parse(path, CancellationToken.None);
        var rule = new ContentRule(new RuleSpec("r", "old", "new", false));
        var edits = handler.ComputeEdits(structure, [rule], CancellationToken.None);
        Assert.Single(edits);

        var target = Path.Combine(_root, "sample-out.xlsx");
        handler.WriteEdits(path, target, edits);

        using var result = SpreadsheetDocument.Open(target, false);
        var resultSheet = result.WorkbookPart!.Workbook!.Sheets!.Elements<Sheet>().First();
        var resultPart = (WorksheetPart)result.WorkbookPart.GetPartById(resultSheet.Id!);
        var cells = resultPart.Worksheet!.GetFirstChild<SheetData>()!.Elements<Row>().First().Elements<Cell>().ToList();
        Assert.Equal("new", cells[0].CellValue!.InnerText);
        Assert.Equal("A1", cells[1].CellFormula!.InnerText);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
