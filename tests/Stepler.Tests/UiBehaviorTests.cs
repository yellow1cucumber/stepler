using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit.Highlighting;
using Stepler.Agent;
using Stepler.App.ViewModels;
using Stepler.Core.Services;
using Stepler.Documents;

namespace Stepler.Tests;

public class UiBehaviorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-ui-" + Guid.NewGuid().ToString("N"));
    private string? _otherRoot;
    private readonly string _settingsPath;
    private readonly MainWindowViewModel _vm;
    private readonly SettingsService _settings;

    public UiBehaviorTests()
    {
        Directory.CreateDirectory(_root);
        _settingsPath = _root + "_settings.json";
        var settings = _settings = new SettingsService(_settingsPath);
        var serializer = new YamlGraphSerializer();
        var scanner = new FileScanner();
        _vm = new MainWindowViewModel(
            scanner, serializer, new GraphExecutor(scanner), new RegexPreviewService(),
            new TransactionService(), new OpenCodeBridge(serializer), settings, [new TextContentHandler()]);
    }

    [AvaloniaFact]
    public async Task FileSearch_AndStatusFilter_NarrowTheTable()
    {
        File.WriteAllText(Path.Combine(_root, "old_alpha.txt"), "x");
        File.WriteAllText(Path.Combine(_root, "old_beta.txt"), "y");
        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);

        Assert.Equal(2, _vm.Files.Count);
        Assert.Equal(2, _vm.FilteredFiles.Count);

        _vm.FileSearch = "alpha";
        Assert.Single(_vm.FilteredFiles);
        Assert.Contains("alpha", _vm.FilteredFiles[0].PathBefore, StringComparison.Ordinal);

        _vm.FileSearch = string.Empty;
        _vm.StatusFilter = "error";
        Assert.Empty(_vm.FilteredFiles);
    }

    [AvaloniaFact]
    public async Task FileTree_GroupsFilesByFolder_AndFollowsFilters()
    {
        var nested = Path.Combine(_root, "nested");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(_root, "a.txt"), "x");
        File.WriteAllText(Path.Combine(nested, "b.txt"), "y");

        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);

        _vm.FileTreeShowFullPath = false;
        _vm.ApplyFileTreeSettingsCommand.Execute(null);

        var roots = _vm.FileSource!.Items.ToList();
        Assert.Equal(2, roots.Count);
        var folder = Assert.Single(roots, x => x.IsFolder);
        Assert.Equal("nested", folder.Name);
        Assert.True(folder.IsExpanded);
        Assert.Single(folder.Children);
        Assert.Equal("b.txt", folder.Children[0].Name);
        Assert.Equal("a.txt", Assert.Single(roots, x => !x.IsFolder).Name);

        _vm.FileSearch = "b.txt";
        roots = _vm.FileSource!.Items.ToList();
        Assert.Single(roots);
        Assert.True(roots[0].IsFolder);
        Assert.Equal("b.txt", Assert.Single(roots[0].Children).Name);
    }

    [AvaloniaFact]
    public async Task DroppedFolder_ExtendsScanSet()
    {
        var other = _root + "_other";
        _otherRoot = other;
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(_root, "a.txt"), "x");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "b.txt"), "y");

        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);
        Assert.Single(_vm.Files);

        _vm.AddDroppedPaths([other]);
        await _vm.BuildPlanCommand.ExecuteAsync(null);
        Assert.Equal(2, _vm.Files.Count);
        Assert.Contains(other, _vm.AdditionalFoldersText, StringComparison.Ordinal);

        _vm.ClearAdditionalFoldersCommand.Execute(null);
        await _vm.BuildPlanCommand.ExecuteAsync(null);
        Assert.Single(_vm.Files);
    }

    [AvaloniaFact]
    public void UiOptions_AreRussian_AndMapToInternalValues()
    {
        Assert.Equal("Все", Assert.Single(_vm.StatusFilters, o => o.Value == "all").Title);
        Assert.Equal("Ошибки", Assert.Single(_vm.StatusFilters, o => o.Value == "error").Title);
        Assert.Equal("По статусу", Assert.Single(_vm.SortFields, o => o.Value == "status").Title);
        Assert.Equal("Правило имени", Assert.Single(_vm.NodeTypes, o => o.Value == "NameRule").Title);
        Assert.Equal("Таблица соответствий", Assert.Single(_vm.CaseModes, o => o.Value == "mapping").Title);
        Assert.Equal("Содержит подстроку", Assert.Single(_vm.MappingModes, o => o.Value == "contains").Title);

        _vm.SelectedStatusFilter = _vm.StatusFilters.First(o => o.Value == "changed");
        Assert.Equal("changed", _vm.StatusFilter);
        _vm.SelectedSortField = _vm.SortFields.First(o => o.Value == "edits");
        Assert.Equal("edits", _vm.SortField);
    }

    [AvaloniaFact]
    public async Task AgentStatus_IsAutomaticText_NotRawBoolean()
    {
        Assert.StartsWith("OpenCode:", _vm.AgentStatusText);
        await _vm.RefreshAgentStatusCommand.ExecuteAsync(null);

        Assert.StartsWith("OpenCode:", _vm.AgentStatusText);
        Assert.DoesNotContain("False", _vm.AgentStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("True", _vm.AgentStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OpenCode", _vm.AgentStatusText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task TemplateMode_InForms_DoesNotThrow()
    {
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);

        _vm.SelectedNode = _vm.Nodes.First(n => n.Type == Stepler.Core.Models.NodeType.NameRule);
        _vm.NodeMode = "template";
        await _vm.BuildPlanCommand.ExecuteAsync(null);

        Assert.DoesNotContain("Ошибка", _vm.Status, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void ModeButtons_SelectTabsInRequestedOrder()
    {
        _vm.SetEditorModeCommand.Execute("0");
        Assert.Equal(0, _vm.EditorMode);
        _vm.SetEditorModeCommand.Execute("1");
        Assert.Equal(1, _vm.EditorMode);
        _vm.SetEditorModeCommand.Execute("2");
        Assert.Equal(2, _vm.EditorMode);
        _vm.SetEditorModeCommand.Execute("3");
        Assert.Equal(3, _vm.EditorMode);
        _vm.SetEditorModeCommand.Execute("4");
        Assert.Equal(4, _vm.EditorMode);
        _vm.SetEditorModeCommand.Execute("5");
        Assert.Equal(5, _vm.EditorMode);
        _vm.SetEditorModeCommand.Execute("6");
        Assert.Equal(6, _vm.EditorMode);
    }

    [AvaloniaFact]
    public void UiOptionLists_AreStableInstances()
    {
        Assert.Same(_vm.CaseModes, _vm.CaseModes);
        Assert.Same(_vm.CaseModes[0], _vm.CaseModes[0]);
        Assert.Same(_vm.NodeTypes, _vm.NodeTypes);
        Assert.Same(_vm.NodeTypes[0], _vm.NodeTypes[0]);
        Assert.Same(_vm.MappingModes, _vm.MappingModes);
        Assert.Same(_vm.CaseVariants, _vm.CaseVariants);
        Assert.Same(_vm.StatusFilters, _vm.StatusFilters);
        Assert.Same(_vm.SortFields, _vm.SortFields);
    }

    [AvaloniaFact]
    public void SelectedNode_StaysSelected_WhenTypeOrModeChanges()
    {
        var node = _vm.Nodes.First(n => n.Type == Stepler.Core.Models.NodeType.NameRule);
        _vm.SelectedNode = node;

        _vm.SelectedNodeMode = _vm.CaseModes.First(o => o.Value == "template");
        Assert.Same(node, _vm.SelectedNode);
        Assert.Equal("template", _vm.NodeMode);

        _vm.SelectedNodeType = _vm.NodeTypes.First(o => o.Value == "ContentRule");
        Assert.Same(node, _vm.SelectedNode);
        Assert.Equal(Stepler.Core.Models.NodeType.ContentRule, _vm.NodeType);
    }

    [AvaloniaFact]
    public void NodeDescriptions_ExplainTypeAndModeInRussian()
    {
        _vm.SelectedNode = _vm.Nodes.First(n => n.Type == Stepler.Core.Models.NodeType.NameRule);

        Assert.Contains("Меняет имя", _vm.NodeTypeDescription, StringComparison.Ordinal);
        Assert.Contains("Заменяет", _vm.NodeModeDescription, StringComparison.Ordinal);

        _vm.NodeMode = "template";
        Assert.Contains("{index}", _vm.NodeModeDescription, StringComparison.Ordinal);
        Assert.True(_vm.IsTemplateMode);
        Assert.False(_vm.IsReplaceMode);
    }

    [AvaloniaFact]
    public void Help_IsShortScannable_AndDoesNotExposeDeveloperDocuments()
    {
        var text = _vm.Description + " " + string.Join(" ", _vm.HelpSections
            .Select(s => s.Title + " " + s.Body + " " + s.Example));

        Assert.NotEmpty(_vm.Description);
        Assert.True(_vm.HelpSections.Count >= 8);
        Assert.All(_vm.HelpSections, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            Assert.False(string.IsNullOrWhiteSpace(s.Body));
            Assert.True(s.Body.Length < 260, $"Раздел «{s.Title}» слишком длинный.");
        });
        Assert.Contains("Шаг 1. Укажите папку", text, StringComparison.Ordinal);
        Assert.Contains("Все типы узлов", text, StringComparison.Ordinal);
        Assert.Contains("Удаление параграфа / строки", text, StringComparison.Ordinal);
        Assert.Contains("Прогресс и отчёт", text, StringComparison.Ordinal);
        Assert.Contains("Полоса режимов", text, StringComparison.Ordinal);
        foreach (var type in Enum.GetNames<Stepler.Core.Models.NodeType>())
            Assert.Contains(Stepler.Core.Models.NodeTypeNames.Russian(
                Enum.Parse<Stepler.Core.Models.NodeType>(type)), text, StringComparison.Ordinal);
        Assert.Contains("old_report.txt", text, StringComparison.Ordinal);
        Assert.Contains("{name}_{index}{ext}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("TECH_SPEC", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("USER_GUIDE", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("docs/", text, StringComparison.OrdinalIgnoreCase);
    }

    [AvaloniaFact]
    public void YamlHighlighting_IsRegisteredForEditor()
    {
        var definition = HighlightingManager.Instance.GetDefinition("YAML");
        Assert.NotNull(definition);
        Assert.NotEmpty(definition.MainRuleSet.Rules);
        Assert.NotEmpty(definition.MainRuleSet.Spans);
    }

    [AvaloniaFact]
    public void RegexPreview_UpdatesAutomatically_OnInputChanges()
    {
        Assert.Contains("new_report.txt", _vm.RegexResult, StringComparison.Ordinal);

        _vm.Pattern = "report";
        Assert.Contains("old_new_.txt", _vm.RegexResult, StringComparison.Ordinal);

        _vm.Replacement = "R";
        Assert.Contains("old_R.txt", _vm.RegexResult, StringComparison.Ordinal);

        _vm.Pattern = "(";
        Assert.False(string.IsNullOrWhiteSpace(_vm.RegexError));
        Assert.Equal(string.Empty, _vm.RegexResult);
    }

    [AvaloniaFact]
    public void Apply_AndPreview_DisabledWithoutFolder()
    {
        _vm.FolderPath = string.Empty;
        Assert.False(_vm.ApplyCommand.CanExecute(null));
        Assert.False(_vm.BuildPlanCommand.CanExecute(null));
        _vm.FolderPath = _root;
        Assert.True(_vm.BuildPlanCommand.CanExecute(null));
        Assert.False(_vm.ApplyCommand.CanExecute(null)); // плана ещё нет
    }

    [AvaloniaFact]
    public async Task Apply_DisabledWhilePlanBuilds()
    {
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
        _vm.FolderPath = _root;
        var running = _vm.BuildPlanCommand.ExecuteAsync(null);
        Assert.False(_vm.ApplyCommand.CanExecute(null));
        Assert.False(_vm.BuildPlanCommand.CanExecute(null));
        await running;
        Assert.True(_vm.ApplyCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Apply_DisabledAfterEditingStepOrFolder()
    {
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);
        Assert.True(_vm.ApplyCommand.CanExecute(null));

        _vm.SelectedNode = _vm.Nodes[^1];
        _vm.NodeName = "Переименованный шаг";
        Assert.True(_vm.IsPlanStale);
        Assert.False(_vm.ApplyCommand.CanExecute(null));

        await _vm.BuildPlanCommand.ExecuteAsync(null);
        Assert.True(_vm.ApplyCommand.CanExecute(null));

        _otherRoot = Path.Combine(Path.GetTempPath(), "stepler-ui-other-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_otherRoot);
        _vm.FolderPath = _otherRoot;
        Assert.False(_vm.ApplyCommand.CanExecute(null));

        await _vm.ApplyCommand.ExecuteAsync(null); // прямой вызов (горячая клавиша) тоже не применяет устаревший план
        Assert.True(File.Exists(Path.Combine(_root, "old_a.txt")));
    }

    [AvaloniaFact]
    public async Task SecondPreview_KeepsBusyUntilItFinishes()
    {
        for (var i = 0; i < 3000; i++) File.WriteAllText(Path.Combine(_root, $"old_{i}.txt"), "x");
        _vm.FolderPath = _root;
        var busyDroppedWithoutPlan = false;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsBusy) && !_vm.IsBusy && !_vm.HasPlan)
                busyDroppedWithoutPlan = true;
        };

        var first = _vm.BuildPlanCommand.ExecuteAsync(null);
        var second = _vm.BuildPlanCommand.ExecuteAsync(null); // отменяет первый
        await first;
        await second;

        Assert.False(busyDroppedWithoutPlan, "IsBusy сброшен отменённым запуском, пока второй ещё шёл");
        Assert.False(_vm.IsBusy);
        Assert.Equal(3000, _vm.Files.Count);
        Assert.Equal("Готово", _vm.ProgressText);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
        if (_otherRoot is not null && Directory.Exists(_otherRoot))
            Directory.Delete(_otherRoot, recursive: true);
        if (File.Exists(_settingsPath))
            File.Delete(_settingsPath);
    }

    [AvaloniaFact]
    public async Task EditDuringPreview_KeepsApplyDisabled()
    {
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);

        var running = _vm.BuildPlanCommand.ExecuteAsync(null);
        _vm.SelectedNode = _vm.Nodes[^1];
        _vm.NodeName = "Правка во время расчёта";
        await running;

        Assert.True(_vm.IsPlanStale);
        Assert.False(_vm.ApplyCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task UndoRedo_DisabledWhileBusy()
    {
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
        _vm.FolderPath = _root;
        var running = _vm.BuildPlanCommand.ExecuteAsync(null);
        Assert.False(_vm.UndoCommand.CanExecute(null));
        Assert.False(_vm.RedoCommand.CanExecute(null));
        await running;
        Assert.True(_vm.UndoCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task SettingsEditDuringApply_DoesNotStartPreview()
    {
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);
        var previewStarted = false;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.ProgressText) && _vm.ProgressText == "Построение плана…") previewStarted = true;
        };

        var apply = _vm.ApplyCommand.ExecuteAsync(null);
        Assert.False(apply.IsCompleted);
        _vm.ExcludeGlobs = "*.bak"; // во время записи пересчёт не должен стартовать и сбрасывать IsBusy
        Assert.False(previewStarted, "пересчёт стартовал, пока «Применить» ещё писал файлы");
        Assert.True(_vm.IsBusy);
        await apply;
    }

    [AvaloniaFact]
    public void OpenMissingRecentFolder_RemovesIt()
    {
        var missing = Path.Combine(Path.GetTempPath(), "stepler-missing-" + Guid.NewGuid().ToString("N"));
        _settings.AddRecentFolder(missing);
        _vm.OpenRecentFolderCommand.Execute(missing);
        Assert.DoesNotContain(missing, _vm.RecentFolders);
    }

    [AvaloniaFact]
    public async Task TypingExcludeGlobs_RescansOnceAfterPause()
    {
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
        _vm.FolderPath = _root;
        await _vm.BuildPlanCommand.ExecuteAsync(null);
        var starts = 0;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.ProgressText) && _vm.ProgressText == "Построение плана…") starts++;
        };

        foreach (var text in new[] { "*", "*.", "*.b", "*.ba", "*.bak" }) _vm.ExcludeGlobs = text;
        Assert.Equal(0, starts); // по буквам не пересчитываем
        await Task.Delay(MainWindowViewModel.RescanDelay + TimeSpan.FromMilliseconds(200));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, starts);
    }

    [AvaloniaFact]
    public void SchemeTiles_RefreshWhenSystemThemeFlips()
    {
        var app = Application.Current!;
        var seen = false;
        _vm.PropertyChanged += (_, e) => seen |= e.PropertyName == nameof(MainWindowViewModel.SchemeTiles);
        var before = app.RequestedThemeVariant;
        try
        {
            app.RequestedThemeVariant = app.ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Assert.True(seen);
        }
        finally { app.RequestedThemeVariant = before; }
    }

    [AvaloniaFact]
    public void Startup_OpensDefaultFolder_InsteadOfLast()
    {
        var other = Directory.CreateTempSubdirectory("stepler-default-").FullName;
        try
        {
            var path = Path.Combine(Path.GetTempPath(), "stepler-start-" + Guid.NewGuid().ToString("N") + ".json");
            new SettingsService(path) { LastFolder = _root, DefaultFolder = other }.Save();
            Assert.Equal(other, ShellTests.Harness.CreateViewModel(new SettingsService(path)).FolderPath);

            // Папку по умолчанию удалили — открывается последняя.
            Directory.Delete(other);
            Assert.Equal(_root, ShellTests.Harness.CreateViewModel(new SettingsService(path)).FolderPath);
            File.Delete(path);
        }
        finally { if (Directory.Exists(other)) Directory.Delete(other); }
    }

    [AvaloniaFact]
    public void UseCurrentAsDefault_AndHistoryCommands()
    {
        _vm.ChooseFolder(_root);
        _vm.UseCurrentFolderAsDefaultCommand.Execute(null);
        Assert.Equal(_root, _vm.DefaultFolder);
        Assert.Equal(_root, new SettingsService(_settingsPath).DefaultFolder);

        _vm.RemoveRecentFolderCommand.Execute(_root);
        Assert.Empty(_vm.RecentFolders);

        _vm.ChooseFolder(_root);
        _vm.ClearRecentFoldersCommand.Execute(null);
        Assert.False(_vm.HasRecentFolders);
    }
}
