using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Stepler.App.ViewModels;

namespace Stepler.App.Views;

public partial class MainWindow : Window
{
    /// <summary>Наименьшая высота центральной области, когда панель результата раскрыта.</summary>
    public const double MinContentHeight = 200;

    // Каждый вид создаётся один раз: при переключении режимов не теряются текст YAML, прокрутка и выбор.
    private readonly Dictionary<int, Control> _views = [];
    private MainWindowViewModel? _vm;

    public MainWindow()
    {
        InitializeComponent();
        ShellGrid.RowDefinitions[1].MinHeight = MinContentHeight;
        SizeChanged += (_, _) => UpdateResultRow(); // окно стало меньше — панель не должна выталкивать центр
        ResultSplitter.DragCompleted += (_, _) =>
        {
            if (_vm is not null) _vm.ResultPanelHeight = ShellGrid.RowDefinitions[3].ActualHeight;
        };
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
            _vm = DataContext as MainWindowViewModel;
            foreach (var view in _views.Values) view.DataContext = _vm;
            if (_vm is null) return;
            _vm.PropertyChanged += OnViewModelChanged;
            ShowMode(_vm.EditorMode);
            UpdateResultRow();
        };
    }

    /// <summary>Вид центральной области для текущего режима.</summary>
    public Control? CurrentView => ModeHost.Content as Control;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _vm?.StartAgentMonitoring();
        _vm?.StartHelpServer();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        _vm?.StopAgentMonitoring();
        _vm?.StopHelpServer();
        base.OnClosing(e);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        if (e.PropertyName == nameof(MainWindowViewModel.EditorMode)) ShowMode(_vm.EditorMode);
        else if (e.PropertyName is nameof(MainWindowViewModel.IsResultOpen) or nameof(MainWindowViewModel.ResultPanelHeight) or nameof(MainWindowViewModel.UiScale)) UpdateResultRow();
    }

    private void ShowMode(int mode) => ModeHost.Content = View(mode);

    private Control View(int mode)
    {
        if (!_views.TryGetValue(mode, out var view))
        {
            view = mode switch
            {
                EditorModes.Graph => new GraphView(),
                EditorModes.Agent => new AgentView(),
                EditorModes.Yaml => new YamlView(),
                EditorModes.Regex => new RegexView(),
                EditorModes.Settings => new SettingsView(),
                EditorModes.Help => new HelpView(),
                _ => new FormsView(),
            };
            view.DataContext = _vm;
            _views[mode] = view;
        }
        return view;
    }

    /// <summary>Свёрнутая панель — только строка 48 px; раскрытая — сохранённая высота, но центр не меньше 200 px.</summary>
    private void UpdateResultRow()
    {
        if (_vm is null) return;
        var row = ShellGrid.RowDefinitions[3];
        if (!_vm.IsResultOpen)
        {
            row.Height = GridLength.Auto;
            return;
        }
        var available = Bounds.Height / Math.Max(_vm.UiScale, 0.1) - 60 - MinContentHeight - 5;
        var height = available > 48 ? Math.Min(_vm.ResultPanelHeight, available) : _vm.ResultPanelHeight;
        row.Height = new GridLength(height, GridUnitType.Pixel);
    }

    private void WindowDragOver(object? sender, DragEventArgs e)
    {
        // Принимаем только файлы и папки из проводника.
        if (!e.DataTransfer.Contains(DataFormat.File)) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void WindowDrop(object? sender, DragEventArgs e)
    {
        if (_vm is null || e.DataTransfer.TryGetFiles() is not { } items) return;
        _vm.AddDroppedPaths(items.Select(x => x.TryGetLocalPath()).OfType<string>());
        e.Handled = true;
    }
}
