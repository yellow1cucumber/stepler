using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Stepler.App.ViewModels;

namespace Stepler.App.Views;

public partial class StepEditor : UserControl
{
    /// <summary>Узкий режим для инспектора графа: поля «Найти» и «Заменить» друг под другом.</summary>
    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<StepEditor, bool>(nameof(Compact));

    private static readonly FilePickerFileType MappingFiles = new("Таблица соответствий")
    {
        Patterns = ["*.csv", "*.xlsx"],
        MimeTypes = ["text/csv", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"],
    };

    public StepEditor() => InitializeComponent();

    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != CompactProperty) return;
        // В узкой колонке два поля в ряд не помещаются — ставим «Заменить» под «Найти».
        var replace = (Control)FindReplaceGrid.Children[1];
        FindReplaceGrid.ColumnDefinitions = Compact ? new ColumnDefinitions("*") : new ColumnDefinitions("*,16,*");
        Grid.SetColumn(replace, Compact ? 0 : 2);
        Grid.SetRow(replace, Compact ? 1 : 0);
        FindReplaceGrid.RowDefinitions = Compact ? new RowDefinitions("Auto,Auto") : new RowDefinitions("Auto");
        replace.Margin = Compact ? new Thickness(0, 12, 0, 0) : default;
        // В узкой колонке у переключателя нет подписи — она в подсказке; пример в одну колонку.
        EnabledSwitch.OnContent = Compact ? null : "Включён";
        EnabledSwitch.OffContent = Compact ? null : "Выключен";
        Classes.Set("compact", Compact);
    }

    private async void PickMappingFileClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Таблица соответствий (CSV или XLSX)",
            FileTypeFilter = [MappingFiles],
            AllowMultiple = false,
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path && DataContext is MainWindowViewModel vm)
            vm.SetMappingFileCommand.Execute(path);
    }
}
