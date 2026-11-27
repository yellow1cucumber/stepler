using System.Net.Http;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Stepler.Agent;
using Stepler.App.Services;
using Stepler.App.ViewModels;
using Stepler.Core.Models;
using Stepler.Core.Services;
using Stepler.Documents;
using WRun = DocumentFormat.OpenXml.Wordprocessing.Run;
using WText = DocumentFormat.OpenXml.Wordprocessing.Text;

namespace Stepler.Tests;

public class FeatureTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-features-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly MainWindowViewModel _vm;

    public FeatureTests()
    {
        Directory.CreateDirectory(_root);
        _settingsPath = _root + "_settings.json";
        var settings = new SettingsService(_settingsPath);
        var serializer = new YamlGraphSerializer();
        var scanner = new FileScanner();
        _vm = new MainWindowViewModel(
            scanner, serializer, new GraphExecutor(scanner), new RegexPreviewService(),
            new TransactionService(), new OpenCodeBridge(serializer), settings,
            [new TextContentHandler(), new DocxContentHandler()]);
    }

    [AvaloniaFact]
    public void GraphNodes_HaveReadableDefaultNames()
    {
        Assert.Equal("Узел №1", new GraphNode { Id = "n1" }.DisplayName);
        Assert.Equal("Узел №12", new GraphNode { Id = "n12" }.DisplayName);
        Assert.Equal("Моё правило", new GraphNode { Id = "n3", Name = "Моё правило" }.DisplayName);
        Assert.All(_vm.Nodes, node => Assert.False(string.IsNullOrWhiteSpace(node.DisplayName)));
    }

    [AvaloniaFact]
    public void Forms_CanReorderNodesByMouseDrag()
    {
        var second = _vm.Nodes[1];
        var third = _vm.Nodes[2];

        _vm.ReorderNode(second, _vm.Nodes[0], after: false);
        Assert.Same(second, _vm.Nodes[0]);

        _vm.ReorderNode(second, third, after: true);
        Assert.Same(second, _vm.Nodes[_vm.Nodes.IndexOf(third) + 1]);
        Assert.Same(second, _vm.SelectedNode);
    }

    [AvaloniaFact]
    public void Forms_ModesAndFieldsDependOnNodeType()
    {
        var nameNode = _vm.Nodes.First(n => n.Type == NodeType.NameRule);
        _vm.SelectedNode = nameNode;

        Assert.True(_vm.HasMode);
        Assert.True(_vm.IsNameRule);
        Assert.False(_vm.IsFolderSourceMode);
        Assert.False(_vm.IsFilterMode);
        Assert.False(_vm.IsConditionMode);
        Assert.False(_vm.IsPassiveNode);
        Assert.Contains(_vm.CaseModes, o => o.Value == "mapping");
        Assert.True(_vm.IsNameTargetMode);
        Assert.False(_vm.IsScopeMode);
        Assert.True(_vm.IsReplaceMode);

        _vm.NodeMode = "case";
        Assert.False(_vm.IsReplaceMode);
        Assert.False(_vm.IsReplaceTextMode);

        _vm.NodeMode = "replace";
        Assert.True(_vm.IsReplaceMode);
        Assert.True(_vm.IsReplaceTextMode);
        Assert.True(_vm.IsRegexOptionsMode);

        var contentNode = _vm.Nodes.First(n => n.Type == NodeType.ContentRule);
        _vm.SelectedNode = contentNode;
        Assert.Equal(3, _vm.CaseModes.Count);
        Assert.DoesNotContain(_vm.CaseModes, o => o.Value == "mapping");
        Assert.DoesNotContain(_vm.CaseModes, o => o.Value == "template");
        Assert.False(_vm.IsMappingMode);
        Assert.False(_vm.IsNameTargetMode);
        Assert.True(_vm.IsScopeMode);

        _vm.NodeMode = "delete";
        Assert.True(_vm.IsDeleteMode);
        Assert.True(_vm.IsReplaceMode);
        Assert.False(_vm.IsReplaceTextMode);

        _vm.AddNodeCommand.Execute("Filter");
        var filter = _vm.SelectedNode!;
        Assert.Equal(NodeType.Filter, filter.Type);
        Assert.Empty(_vm.CaseModes);
        Assert.False(_vm.HasMode);
        Assert.True(_vm.IsFilterMode);
        Assert.False(_vm.IsReplaceMode);
        Assert.Equal("*", _vm.NodePattern);
    }

    [AvaloniaFact]
    public void Forms_TypeSpecificParametersAreStoredInNode()
    {
        var source = _vm.Nodes.First(n => n.Type == NodeType.FolderSource);
        _vm.SelectedNode = source;
        _vm.NodeRoot = _root;
        _vm.NodeRecursive = false;

        Assert.Equal(_root, source.Param("root"));
        Assert.False(source.ParamBool("recursive", true));

        _vm.AddNodeCommand.Execute("Filter");
        var filter = _vm.SelectedNode!;
        _vm.NodePattern = "*.txt";
        Assert.Equal("*.txt", filter.Param("pattern"));

        _vm.AddNodeCommand.Execute("Condition");
        var condition = _vm.SelectedNode!;
        _vm.NodeCondition = "size > 0";
        Assert.Equal("size > 0", condition.Param("condition"));
    }

    [AvaloniaFact]
    public void ContentRule_SupportsDeleteModeInForms()
    {
        _vm.SelectedNode = _vm.Nodes.First(n => n.Type == NodeType.ContentRule);

        Assert.Contains(Assert.Single(_vm.CaseModes, o => o.Value == "delete"), _vm.CaseModes);
        _vm.NodeMode = "delete";

        Assert.True(_vm.IsDeleteMode);
        Assert.False(_vm.IsReplaceTextMode);
        Assert.True(_vm.IsReplaceMode);
        Assert.Contains("Удаляет", _vm.NodeModeDescription, StringComparison.Ordinal);
        Assert.Contains("удаляет абзац/строку", _vm.NodeTypeDescription, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void DocxStructure_HidesRunDuplicates_AndDeleteRemovesWholeParagraph()
    {
        var path = Path.Combine(_root, "commission.docx");
        using (var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(
                new DocumentFormat.OpenXml.Wordprocessing.Body(
                    new DocumentFormat.OpenXml.Wordprocessing.Paragraph(
                        new WRun(new WText("Комиссия в составе: ")),
                        new WRun(new WText("Иванов, Петров"))),
                    new DocumentFormat.OpenXml.Wordprocessing.Paragraph(
                        new WRun(new WText("Сохранить этот абзац")))));
        }

        var handler = new DocxContentHandler();
        var structure = handler.Parse(path, CancellationToken.None);

        Assert.Equal(2, structure.Roots.Count);
        Assert.Equal("paragraph[0]", structure.Roots[0].Path);
        Assert.Contains("Комиссия в составе: Иванов, Петров", structure.Roots[0].Display, StringComparison.Ordinal);
        Assert.DoesNotContain("Run", structure.Roots[0].Display, StringComparison.Ordinal);
        Assert.Equal(2, structure.Roots[0].Children.Count);

        var rule = new ContentRule(new RuleSpec("del", "Комиссия в составе", "", false, Mode: "delete"));
        var edits = handler.ComputeEdits(structure, [rule], CancellationToken.None);
        var edit = Assert.Single(edits);
        Assert.True(edit.Delete);

        var target = Path.Combine(_root, "commission-out.docx");
        handler.WriteEdits(path, target, edits);
        using var result = WordprocessingDocument.Open(target, false);
        var paragraphs = result.MainDocumentPart!.Document!.Body!
            .Elements<DocumentFormat.OpenXml.Wordprocessing.Paragraph>().ToList();
        Assert.Single(paragraphs);
        Assert.Contains("Сохранить этот абзац", paragraphs[0].InnerText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Preview_UpdatesProgressAndCompletionReport()
    {
        File.WriteAllText(Path.Combine(_root, "a.txt"), "old");
        _vm.FolderPath = _root;

        await _vm.BuildPlanCommand.ExecuteAsync(null);

        Assert.Equal(100, _vm.ProgressPercent);
        Assert.Equal("Готово", _vm.ProgressText);
        Assert.True(_vm.HasReport);
        Assert.Contains("Предпросмотр готов", _vm.ReportText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task FileTree_GearSettings_ToggleFullPathAndPersist()
    {
        File.WriteAllText(Path.Combine(_root, "sample.txt"), "x");
        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);

        var row = Assert.Single(_vm.FileSource!.Items);
        Assert.Equal("sample.txt", row.Name);
        Assert.Equal("sample.txt", _vm.FileTreeBeforeDisplay(row));
        Assert.Equal("sample.txt", _vm.FileTreeAfterDisplay(row));

        var original = row.Plan!;
        var renamed = original with { PathAfter = Path.Combine(_root, "renamed.txt") };
        _vm.Files[_vm.Files.IndexOf(original)] = renamed;

        _vm.FileTreeShowFullPath = true;
        _vm.ApplyFileTreeSettingsCommand.Execute(null);

        row = Assert.Single(_vm.FileSource!.Items);
        Assert.Contains(_root, _vm.FileTreeBeforeDisplay(row), StringComparison.Ordinal);
        Assert.Contains(_root, _vm.FileTreeAfterDisplay(row), StringComparison.Ordinal);
        Assert.EndsWith("renamed.txt", _vm.FileTreeAfterDisplay(row), StringComparison.Ordinal);

        _vm.FileTreeShowFullPath = false;
        _vm.FileTreeExpandAll = false;
        _vm.ApplyFileTreeSettingsCommand.Execute(null);

        row = Assert.Single(_vm.FileSource!.Items);
        Assert.Equal("sample.txt", row.Name);
        Assert.Equal("sample.txt", _vm.FileTreeBeforeDisplay(row));
        Assert.Equal("renamed.txt", _vm.FileTreeAfterDisplay(row));

        var loaded = new SettingsService(_settingsPath);
        Assert.False(loaded.FileTreeShowFullPath);
        Assert.False(loaded.FileTreeExpandAll);
    }

    [AvaloniaFact]
    public void Settings_ExposeFreeOpenCodeModels()
    {
        Assert.NotEmpty(_vm.FreeModels);
        Assert.Contains(_vm.FreeModels, o => o.Value == "opencode/big-pickle");
        Assert.Contains(_vm.FreeModels, o => o.Value.Contains("free", StringComparison.OrdinalIgnoreCase));

        _vm.SelectedAgentModel = _vm.FreeModels.First(o => o.Value == "opencode/mimo-v2.6-flash-free");
        Assert.Equal("opencode/mimo-v2.6-flash-free", _vm.AgentModel);

        _vm.SaveSettingsCommand.Execute(null);
        Assert.Equal("opencode/mimo-v2.6-flash-free", new SettingsService(_settingsPath).AgentModel);
    }

    [AvaloniaFact]
    public void WebHelp_StartsLocalServer_AndServesDetailedPage()
    {

        _vm.StartHelpServer();
        Assert.StartsWith("http://127.0.0.1:", _vm.HelpUrl, StringComparison.Ordinal);

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var html = client.GetStringAsync(_vm.HelpUrl).GetAwaiter().GetResult();
            var css = client.GetStringAsync(_vm.HelpUrl + "assets/help.css").GetAwaiter().GetResult();
            var screenshot = client.GetByteArrayAsync(_vm.HelpUrl + "assets/01-forms.png").GetAwaiter().GetResult();

            Assert.Contains("Все семь типов узлов", html, StringComparison.Ordinal);
            Assert.Contains("opencode/big-pickle", html, StringComparison.Ordinal);
            Assert.Contains("assets/01-forms.png", html, StringComparison.Ordinal);
            Assert.DoesNotContain("docs/", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("--accent:", css, StringComparison.Ordinal);
            Assert.True(screenshot.Length > 1000);
        }
        finally
        {
            _vm.StopHelpServer();
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        if (File.Exists(_settingsPath)) File.Delete(_settingsPath);
    }
}
