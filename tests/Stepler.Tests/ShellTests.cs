using Avalonia;
using Avalonia.Controls;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Stepler.App.Services;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stepler.Agent;
using Stepler.App.ViewModels;
using Stepler.App.Views;
using Stepler.App.Views.Shell;
using Stepler.Core.Services;
using Stepler.Documents;

namespace Stepler.Tests;

/// <summary>Каркас окна: верхняя панель, полоса режимов, центр и панель результата.</summary>
public class ShellTests
{
    internal sealed class Harness : IDisposable
    {
        public string SettingsPath { get; } = Path.Combine(Path.GetTempPath(), "stepler-shell-" + Guid.NewGuid().ToString("N") + ".json");
        public string Folder { get; } = Directory.CreateTempSubdirectory("stepler-shell-").FullName;
        public SettingsService Settings { get; }
        public MainWindowViewModel Vm { get; }
        public MainWindow Window { get; }

        public Harness(double width = 1440, double height = 900, bool withFolder = true, Action<SettingsService>? configure = null,
            Func<SettingsService, MainWindowViewModel>? createVm = null)
        {
            Settings = new SettingsService(SettingsPath);
            configure?.Invoke(Settings);
            Vm = (createVm ?? CreateViewModel)(Settings);
            if (withFolder) Vm.FolderPath = Folder;
            Window = new MainWindow { DataContext = Vm, Width = width, Height = height };
            Window.Show();
            Pump();
        }

        public static MainWindowViewModel CreateViewModel(SettingsService settings)
        {
            var serializer = new YamlGraphSerializer();
            var scanner = new FileScanner();
            return new MainWindowViewModel(
                scanner, serializer, new GraphExecutor(scanner), new RegexPreviewService(),
                new TransactionService(), new OpenCodeBridge(serializer), settings, [new TextContentHandler()]);
        }

        public void Pump()
        {
            for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        }

        public T Find<T>(string name) where T : Control
            => Window.GetVisualDescendants().OfType<T>().FirstOrDefault(x => x.Name == name)
               ?? throw new InvalidOperationException($"Элемент «{name}» не найден.");

        public void Click(Control control)
        {
            var p = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;
            Window.MouseMove(p);
            Window.MouseDown(p, MouseButton.Left);
            Window.MouseUp(p, MouseButton.Left);
            Pump();
        }

        public void Dispose()
        {
            Window.Close();
            if (File.Exists(SettingsPath)) File.Delete(SettingsPath);
            try { Directory.Delete(Folder, true); } catch (IOException) { }
        }
    }

    /// <summary>Тексты, которые не помещаются по ширине (ни переноса, ни места) — то, что пользователь видит обрезанным.</summary>
    internal static List<string> ClippedTexts(Visual root)
        => root.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text) && t.TextWrapping == Avalonia.Media.TextWrapping.NoWrap
                        && t.TextTrimming == Avalonia.Media.TextTrimming.None && t.Bounds.Width > 0
                        && t.DesiredSize.Width > t.Bounds.Width + 0.5)
            .Select(t => $"{t.Text} ({t.DesiredSize.Width:0}>{t.Bounds.Width:0})")
            .ToList();

    [AvaloniaFact]
    public void RailItem_SwitchesCentralView()
    {
        using var h = new Harness();
        var forms = h.Window.CurrentView;
        Assert.IsType<FormsView>(forms);

        h.Click(h.Find<Button>("RailItem_1"));
        Assert.Equal(EditorModes.Graph, h.Vm.EditorMode);
        Assert.IsType<GraphView>(h.Window.CurrentView);
        Assert.Contains("active", h.Find<Button>("RailItem_1").Classes);
        Assert.DoesNotContain("active", h.Find<Button>("RailItem_0").Classes);

        h.Click(h.Find<Button>("RailItem_0"));
        Assert.Same(forms, h.Window.CurrentView);
    }

    [AvaloniaFact]
    public void EmptyState_VisibleOnlyWithoutFolder()
    {
        using var h = new Harness(withFolder: false);
        Assert.True(h.Find<EmptyState>("EmptyState").IsVisible);
        Assert.False(h.Find<ContentControl>("ModeHost").IsVisible);

        h.Vm.EditorMode = EditorModes.Settings; // настройки доступны и без папки
        h.Pump();
        Assert.False(h.Find<EmptyState>("EmptyState").IsVisible);
        Assert.IsType<SettingsView>(h.Window.CurrentView);

        h.Vm.EditorMode = EditorModes.Steps;
        h.Vm.FolderPath = h.Folder;
        h.Pump();
        Assert.False(h.Find<EmptyState>("EmptyState").IsVisible);
        Assert.True(h.Find<ContentControl>("ModeHost").IsVisible);
    }

    [AvaloniaFact]
    public void RailLabels_CanBeHidden()
    {
        using var h = new Harness();
        Assert.Equal(80, h.Find<Border>("RailRoot").Bounds.Width);
        h.Vm.ShowRailLabels = false;
        h.Pump();
        Assert.Equal(56, h.Find<Border>("RailRoot").Bounds.Width);
        Assert.False(new SettingsService(h.SettingsPath).ShowRailLabels);
    }

    [AvaloniaFact]
    public void Shell_FitsAt1280()
    {
        using var h = new Harness(1280, 800);
        Assert.Empty(ClippedTexts(h.Find<TopBar>("TopBar")));
        Assert.Empty(ClippedTexts(h.Find<ActivityRail>("Rail")));
        Assert.Empty(ClippedTexts(h.Find<ResultDrawer>("ResultDrawer")));
    }

    [AvaloniaFact]
    public void RecentFolder_FromMenu_OpensAndMovesToTop()
    {
        using var h = new Harness(withFolder: false);
        var other = Directory.CreateTempSubdirectory("stepler-recent-").FullName;
        try
        {
            h.Vm.ChooseFolder(other);
            h.Vm.ChooseFolder(h.Folder);
            Assert.Equal([h.Folder, other], h.Vm.RecentFolders);

            h.Vm.OpenRecentFolderCommand.Execute(other);
            Assert.Equal(other, h.Vm.FolderPath);
            Assert.Equal(other, h.Vm.RecentFolders[0]);

            h.Vm.OpenRecentFolderCommand.Execute(Path.Combine(other, "нет-такой"));
            Assert.Equal(other, h.Vm.FolderPath); // несуществующая папка не открывается
        }
        finally { Directory.Delete(other, true); }
    }

    [AvaloniaFact]
    public void GraphNode_DragsWithMouse()
    {
        using var h = new Harness();
        h.Vm.EditorMode = EditorModes.Graph;
        h.Pump();

        var node = h.Vm.Nodes[1];
        var (x0, y0) = (node.X, node.Y);
        var header = h.Window.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == node.DisplayName && t.IsEffectivelyVisible && t.FindAncestorOfType<GraphView>() is not null
                        && t.FindAncestorOfType<StepEditor>() is null);
        var p = header.TranslatePoint(new Point(20, header.Bounds.Height / 2), h.Window)!.Value;

        h.Window.MouseMove(p); // Nodify читает позицию из предыдущего движения — как у реальной мыши
        h.Window.MouseDown(p, MouseButton.Left);
        for (var i = 1; i <= 10; i++) h.Window.MouseMove(p + new Point(12 * i, 8 * i), RawInputModifiers.LeftMouseButton);
        h.Window.MouseUp(p + new Point(120, 80), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(node.X > x0 + 50 && node.Y > y0 + 30, $"узел не сдвинулся: {node.X},{node.Y}");
        Assert.Same(node, h.Vm.SelectedNode); // выбранный на холсте узел открыт в инспекторе
    }

    [AvaloniaFact]
    public void NodeList_DropReordersNodes()
    {
        using var h = new Harness();
        var list = h.Find<ListBox>("NodeList");
        var first = h.Vm.Nodes[0];
        var lastContainer = list.ContainerFromIndex(h.Vm.Nodes.Count - 1)!;
        var target = lastContainer.TranslatePoint(new Point(10, lastContainer.Bounds.Height - 2), h.Window)!.Value;

        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(DataFormat.CreateStringApplicationFormat("stepler-node"), first.Id));
        h.Window.DragDrop(target, RawDragEventType.DragEnter, data, DragDropEffects.Move, RawInputModifiers.None);
        h.Window.DragDrop(target, RawDragEventType.Drop, data, DragDropEffects.Move, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(first, h.Vm.Nodes[^1]);
    }

    [AvaloniaFact]
    public void AddStepMenu_ListsEveryNodeType()
    {
        using var h = new Harness();
        Assert.Equal(Enum.GetValues<Stepler.Core.Models.NodeType>().Length, h.Vm.NodeTypes.Count);
        var before = h.Vm.Nodes.Count;
        h.Click(h.Find<Button>("AddStepButton"));
        var items = h.Find<ItemsControl>("AddStepMenu");
        Assert.Equal(h.Vm.NodeTypes.Count, items.ItemCount);
        var merge = items.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Tag, "Merge"));
        merge.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); // пункт во всплывающем окне
        Assert.Equal(before + 1, h.Vm.Nodes.Count);
        Assert.Equal(Stepler.Core.Models.NodeType.Merge, h.Vm.SelectedNode!.Type);
    }

    [AvaloniaFact]
    public void StepHeader_ShowsPositionAndCount()
    {
        using var h = new Harness();
        h.Vm.SelectedNode = h.Vm.Nodes[1];
        h.Pump();
        Assert.Equal($"Шаг 2 из {h.Vm.Nodes.Count}", h.Find<TextBlock>("StepPosition").Text);
        Assert.Equal(2, h.Vm.Nodes[1].Number);
    }

    [AvaloniaFact]
    public void StepCard_SummaryFollowsParams()
    {
        using var h = new Harness();
        h.Vm.AddNodeCommand.Execute("Filter");
        var filter = h.Vm.SelectedNode!;
        h.Vm.NodePattern = "*.docx";
        h.Pump();
        Assert.Equal("Фильтр · *.docx", filter.Summary);
        Assert.Contains(h.Find<ListBox>("NodeList").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Фильтр · *.docx");
    }

    [AvaloniaFact]
    public async Task Example_ShowsHintWithoutPlan_AndRowsWithPlan()
    {
        using var h = new Harness();
        h.Vm.SelectedNode = h.Vm.Nodes[^1];
        h.Pump();
        Assert.True(h.Find<TextBlock>("ExampleHint").IsVisible);

        for (var i = 0; i < 5; i++) File.WriteAllText(Path.Combine(h.Folder, $"old_{i}.txt"), "x");
        await h.Vm.BuildPlanCommand.ExecuteAsync(null);
        h.Pump();
        Assert.False(h.Find<TextBlock>("ExampleHint").IsVisible);
        Assert.InRange(h.Vm.StepExample.Count, 1, MainWindowViewModel.MaxExampleRows);

        h.Vm.NodeName = "другое имя"; // план устарел — пример прячется
        h.Pump();
        Assert.True(h.Find<TextBlock>("ExampleHint").IsVisible);
    }

    [AvaloniaFact]
    public void EmptyState_ListsAtMostFiveRecentFolders()
    {
        using var h = new Harness(withFolder: false, configure: s =>
        {
            foreach (var n in Enumerable.Range(1, 8)) s.AddRecentFolder(@"C:\work\" + n);
        });
        Assert.Equal(5, h.Find<ItemsControl>("RecentList").ItemCount);
    }

    [AvaloniaFact]
    public void StepsView_NoClippedText_At1280()
    {
        using var h = new Harness(1280, 800);
        foreach (var node in h.Vm.Nodes.ToList())
        {
            h.Vm.SelectedNode = node;
            h.Pump();
            Assert.Empty(ClippedTexts(h.Window.CurrentView!));
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Preview_OpensDrawer_OnlyWhenSettingOn(bool autoOpen)
    {
        using var h = new Harness(configure: s => s.AutoOpenResults = autoOpen);
        File.WriteAllText(Path.Combine(h.Folder, "old_a.txt"), "x");
        Assert.False(h.Vm.IsResultOpen);
        await h.Vm.BuildPlanCommand.ExecuteAsync(null);
        h.Pump();
        Assert.Equal(autoOpen, h.Vm.IsResultOpen);
        Assert.Equal(autoOpen, h.Find<Grid>("ResultBody").IsVisible);
    }

    [AvaloniaFact]
    public void ResultHeader_Click_TogglesDrawer()
    {
        using var h = new Harness();
        h.Click(h.Find<Button>("ResultToggle"));
        Assert.True(h.Vm.IsResultOpen);
        Assert.True(h.Find<ResultDrawer>("ResultDrawer").Bounds.Height > 200);
        h.Click(h.Find<Button>("ResultToggle"));
        Assert.False(h.Vm.IsResultOpen);
        Assert.Equal(48, h.Find<ResultDrawer>("ResultDrawer").Bounds.Height, 0);
    }

    [AvaloniaFact]
    public void DrawerHeight_PersistsAfterSplitterDrag()
    {
        using var h = new Harness();
        h.Vm.IsResultOpen = true;
        h.Pump();
        var start = h.Find<ResultDrawer>("ResultDrawer").Bounds.Height;
        Assert.Equal(320, start, 0);

        var splitter = h.Find<GridSplitter>("ResultSplitter");
        var p = splitter.TranslatePoint(new Point(400, 2), h.Window)!.Value;
        h.Window.MouseMove(p);
        h.Window.MouseDown(p, MouseButton.Left);
        for (var i = 1; i <= 10; i++) h.Window.MouseMove(p - new Point(0, 10 * i), RawInputModifiers.LeftMouseButton);
        h.Window.MouseUp(p - new Point(0, 100), MouseButton.Left);
        h.Pump();

        Assert.Equal(420, h.Vm.ResultPanelHeight, 1);
        Assert.Equal(420, new SettingsService(h.SettingsPath).ResultPanelHeight, 1);
    }

    [AvaloniaFact]
    public void DrawerHeight_ClampedToWindow()
    {
        using var h = new Harness(1280, 720, configure: s => s.ResultPanelHeight = 800);
        h.Vm.IsResultOpen = true;
        h.Pump();
        h.Pump();
        var center = h.Find<ContentControl>("ModeHost");
        Assert.True(center.Bounds.Height >= MainWindow.MinContentHeight - 1, $"центр сжат до {center.Bounds.Height}");
    }

    [AvaloniaFact]
    public void GraphNode_DragsWithoutPriorMove()
    {
        using var h = new Harness();
        h.Vm.EditorMode = EditorModes.Graph;
        h.Pump();

        var node = h.Vm.Nodes[1];
        var (x0, y0) = (node.X, node.Y);
        var header = h.Window.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == node.DisplayName && t.IsEffectivelyVisible && t.FindAncestorOfType<GraphView>() is not null
                        && t.FindAncestorOfType<StepEditor>() is null);
        var p = header.TranslatePoint(new Point(20, header.Bounds.Height / 2), h.Window)!.Value;

        // Касание, перо или первый щелчок после фокуса окна: нажатие без предыдущего движения.
        h.Window.MouseDown(p, MouseButton.Left);
        for (var i = 1; i <= 10; i++) h.Window.MouseMove(p + new Point(12 * i, 8 * i), RawInputModifiers.LeftMouseButton);
        h.Window.MouseUp(p + new Point(120, 80), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(node.X > x0 + 50 && node.Y > y0 + 30, $"узел не сдвинулся: {node.X},{node.Y}");
    }

    [AvaloniaFact]
    public void AgentView_ShowsRequestAndReplyBubbles()
    {
        using var h = new Harness();
        h.Vm.EditorMode = EditorModes.Agent;
        h.Pump();
        var request = h.Find<Border>("RequestBubble");
        var reply = h.Find<Border>("ReplyCard");
        Assert.False(request.IsVisible);
        Assert.False(reply.IsVisible);

        h.Vm.LastAgentRequest = "Замени old_ на new_";
        h.Vm.AgentReply = "Предлагаю шаг «Найти и заменить».";
        h.Pump();
        Assert.True(request.IsVisible);
        Assert.True(reply.IsVisible);
    }

    [AvaloniaTheory]
    [InlineData(EditorModes.Agent)]
    [InlineData(EditorModes.Yaml)]
    [InlineData(EditorModes.Regex)]
    [InlineData(EditorModes.Help)]
    public void ToolViews_NoClippedText_At1280(int mode)
    {
        using var h = new Harness(1280, 800);
        h.Vm.EditorMode = mode;
        h.Pump();
        Assert.Empty(ClippedTexts(h.Window.CurrentView!));
    }

    [AvaloniaFact]
    public void SchemeTile_Click_AppliesAndPersists()
    {
        var app = Application.Current!;
        using var h = new Harness();
        // В приложении эту подписку делает App; в тесте окно живёт со своим SettingsService.
        h.Settings.AppearanceChanged += () => AppearanceService.Apply(app, h.Settings.ColorScheme, h.Settings.Density);
        try
        {
            h.Vm.EditorMode = EditorModes.Settings;
            h.Pump();
            Button Tile() => h.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("schemeTile") && Equals(b.Tag, "Plum"));
            Assert.DoesNotContain("active", Tile().Classes);
            h.Click(Tile());
            h.Pump();

            Assert.Contains("active", Tile().Classes); // плитки пересобираются, ищем заново
            Assert.True(app.TryGetResource("Accent", app.ActualThemeVariant, out var accent));
            Assert.Equal(AppearanceService.Peek("Plum", "Accent", app.ActualThemeVariant == ThemeVariant.Dark), ((SolidColorBrush)accent!).Color);
            Assert.Equal("Plum", new SettingsService(h.SettingsPath).ColorScheme);
        }
        finally
        {
            AppearanceService.Apply(app, "Graphite", "Normal");
        }
    }

    [AvaloniaFact]
    public void SettingsNav_ShowsSixSections()
    {
        using var h = new Harness();
        h.Vm.EditorMode = EditorModes.Settings;
        h.Pump();
        var nav = h.Find<ListBox>("SettingsNav");
        Assert.Equal(["Оформление", "Папки", "Обход файлов", "История изменений", "Агент", "Дерево файлов"],
            nav.Items.Cast<ListBoxItem>().Select(i => (string)i.Content!).ToArray());
        nav.SelectedIndex = 1;
        h.Pump();
        Assert.True(h.Find<StackPanel>("SettingsSection_1").IsVisible);
        Assert.NotNull(h.Find<ItemsControl>("FolderHistoryList"));
        Assert.False(h.Find<StackPanel>("SettingsSection_0").IsVisible);
    }

    [AvaloniaFact]
    public void SettingsView_NoClippedText_At1280()
    {
        using var h = new Harness(1280, 800);
        h.Vm.EditorMode = EditorModes.Settings;
        h.Pump();
        var nav = h.Find<ListBox>("SettingsNav");
        for (var i = 0; i < 6; i++)
        {
            nav.SelectedIndex = i;
            h.Pump();
            Assert.Empty(ClippedTexts(h.Window.CurrentView!));
        }
    }

    [AvaloniaFact]
    public void Shell_FitsSmallScreenAt125Percent()
    {
        // 1280×800 при масштабе Windows 125 % — около 1024×600 DIP рабочей области.
        using var h = new Harness(1024, 600);
        Assert.True(h.Window.Bounds.Width <= 1024 && h.Window.Bounds.Height <= 600, $"окно {h.Window.Bounds.Size} больше экрана");
        Assert.Empty(ClippedTexts(h.Find<TopBar>("TopBar")));
        var apply = h.Find<Button>("ApplyButton");
        var right = apply.TranslatePoint(new Point(apply.Bounds.Width, 0), h.Window)!.Value.X;
        Assert.True(right <= h.Window.Bounds.Width, "«Применить» за краем окна");
    }

    [AvaloniaFact]
    public void DrawerHeight_FollowsWindowResize()
    {
        using var h = new Harness(1440, 900, configure: s => s.ResultPanelHeight = 600);
        h.Vm.IsResultOpen = true;
        h.Pump();
        h.Window.Height = 620;
        h.Pump();
        h.Pump();
        var drawer = h.Find<ResultDrawer>("ResultDrawer");
        var bottom = drawer.TranslatePoint(new Point(0, drawer.Bounds.Height), h.Window)!.Value.Y;
        Assert.True(bottom <= h.Window.Bounds.Height + 1, $"низ панели {bottom} за краем окна {h.Window.Bounds.Height}");
    }

    [AvaloniaFact]
    public void AgentStatusDot_FollowsSchemeTokens()
    {
        var app = Application.Current!;
        using var h = new Harness();
        h.Vm.EditorMode = EditorModes.Agent;
        h.Pump();
        var dot = h.Find<Ellipse>("AgentStatusDot");

        h.Vm.AgentAvailable = true;
        h.Pump();
        Assert.True(app.TryGetResource("Success", app.ActualThemeVariant, out var ok));
        Assert.Equal(((SolidColorBrush)ok!).Color, ((SolidColorBrush)dot.Fill!).Color);

        h.Vm.AgentAvailable = false;
        h.Pump();
        Assert.True(app.TryGetResource("Text3", app.ActualThemeVariant, out var off));
        Assert.Equal(((SolidColorBrush)off!).Color, ((SolidColorBrush)dot.Fill!).Color);
    }

    [AvaloniaFact]
    public void SourceStep_EmptyRoot_ShowsWorkingFolder()
    {
        using var h = new Harness();
        h.Vm.SelectedNode = h.Vm.Nodes[0];
        h.Pump();
        var root = h.Find<TextBox>("NodeRootBox");
        Assert.Contains(h.Folder, root.Watermark);

        h.Vm.FolderPath = h.Folder + "_другая";
        h.Pump();
        Assert.Contains(h.Folder + "_другая", root.Watermark);
    }
}
