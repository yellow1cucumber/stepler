using System.Collections.ObjectModel;
using Stepler.Core.Models;

namespace Stepler.App.ViewModels;

/// <summary>Строка иерархического дерева файлов: папка или файл с планом.</summary>
public sealed class FileTreeRow
{
    public string Name { get; init; } = string.Empty;
    public bool IsFolder { get; init; }
    public FilePlan? Plan { get; init; }

    public string PathBefore => IsFolder ? Name : Plan?.PathBefore ?? string.Empty;
    public string PathAfter => IsFolder ? string.Empty : Plan?.PathAfter ?? string.Empty;
    public string StatusText => IsFolder ? string.Empty : Plan?.StatusText ?? string.Empty;
    public string MessageText => IsFolder ? string.Empty : Plan?.MessageText ?? string.Empty;
    public int EditCount => IsFolder ? 0 : Plan?.EditCount ?? 0;
    public string EditCountText => IsFolder ? string.Empty : EditCount.ToString();

    public ObservableCollection<FileTreeRow> Children { get; } = [];
    public bool HasChildren => Children.Count > 0;

    public bool IsExpanded { get; set; } = true;
}
