using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Stepler.App.ViewModels;

namespace Stepler.App.Views.Shell;

/// <summary>Системные диалоги выбора папки и graph.yaml — общие для верхней панели, пустого состояния и списка шагов.</summary>
public static class Pickers
{
    private static readonly FilePickerFileType YamlFiles = new("YAML")
    {
        Patterns = ["*.yaml", "*.yml"],
        MimeTypes = ["application/yaml", "text/yaml"],
    };

    public static async Task PickFolderAsync(Control owner)
    {
        if (TopLevel.GetTopLevel(owner) is not { } top || owner.DataContext is not MainWindowViewModel vm) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Выберите папку с файлами",
            AllowMultiple = false,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) vm.ChooseFolder(path);
    }

    public static async Task OpenGraphAsync(Control owner)
    {
        if (TopLevel.GetTopLevel(owner) is not { } top || owner.DataContext is not MainWindowViewModel vm) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Открыть граф",
            FileTypeFilter = [YamlFiles],
            AllowMultiple = false,
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) vm.OpenGraph(path);
    }

    public static async Task SaveGraphAsync(Control owner)
    {
        if (TopLevel.GetTopLevel(owner) is not { } top || owner.DataContext is not MainWindowViewModel vm) return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить граф",
            SuggestedFileName = "graph.yaml",
            FileTypeChoices = [YamlFiles],
        });
        if (file?.TryGetLocalPath() is { } path) vm.SaveGraph(path);
    }
}
