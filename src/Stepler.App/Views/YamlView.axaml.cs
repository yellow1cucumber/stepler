using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using AvaloniaEdit.Highlighting;
using Stepler.App.ViewModels;

namespace Stepler.App.Views;

/// <summary>
/// TextEditor.Text — обычное CLR-свойство, привязка XAML к нему недоступна.
/// Синхронизируем текст вручную, сохраняя одну модель графа для всех режимов.
/// </summary>
public partial class YamlView : UserControl
{
    private MainWindowViewModel? _vm;

    public YamlView()
    {
        InitializeComponent();
        YamlEditor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition("YAML");
        YamlEditor.TextChanged += (_, _) =>
        {
            if (_vm is not null && !string.Equals(_vm.YamlText, YamlEditor.Text, StringComparison.Ordinal))
                _vm.YamlText = YamlEditor.Text;
        };
        DataContextChanged += (_, _) => Attach(DataContext as MainWindowViewModel);
    }

    private void Attach(MainWindowViewModel? vm)
    {
        if (_vm is not null) _vm.PropertyChanged -= VmPropertyChanged;
        _vm = vm;
        if (_vm is null) return;
        _vm.PropertyChanged += VmPropertyChanged;
        SyncFromVm();
    }

    private void VmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.YamlText)) SyncFromVm();
    }

    private void SyncFromVm()
    {
        if (_vm is not null && !string.Equals(YamlEditor.Text, _vm.YamlText, StringComparison.Ordinal))
            YamlEditor.Text = _vm.YamlText;
    }

    private async void CopyClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(YamlEditor.Text);
        if (_vm is not null) _vm.Status = "YAML скопирован";
    }

    private async void SaveClick(object? sender, RoutedEventArgs e) => await Shell.Pickers.SaveGraphAsync(this);
}
