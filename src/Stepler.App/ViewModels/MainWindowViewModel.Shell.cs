using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stepler.App.ViewModels;

/// <summary>Номера режимов полосы слева; хранятся в <see cref="MainWindowViewModel.EditorMode"/>.</summary>
public static class EditorModes
{
    public const int Steps = 0, Graph = 1, Agent = 2, Yaml = 3, Regex = 4, Settings = 5, Help = 6;
}

/// <summary>Каркас окна: папка, полоса режимов, панель результата.</summary>
public partial class MainWindowViewModel
{
    [ObservableProperty] private bool isResultOpen;

    /// <summary>Шаги, папки или настройки обхода изменились после предпросмотра — план нельзя применять.</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private bool isPlanStale;

    public bool CanPreview => HasFolder && !IsBusy;
    public bool CanApply => HasFolder && !IsBusy && Files.Count > 0 && !IsPlanStale;

    public bool HasFolder => !string.IsNullOrWhiteSpace(FolderPath);

    /// <summary>Пустое состояние занимает центр только в «Шагах» без папки; настройки и справка доступны всегда.</summary>
    public bool ShowEmptyState => !HasFolder && EditorMode == EditorModes.Steps;

    public IReadOnlyList<string> RecentFolders => _settings.RecentFolders.ToArray();
    public bool HasRecentFolders => _settings.RecentFolders.Count > 0;

    public bool ShowRailLabels
    {
        get => _settings.ShowRailLabels;
        set
        {
            if (_settings.ShowRailLabels == value) return;
            _settings.ShowRailLabels = value;
            _settings.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(RailWidth));
        }
    }

    public double RailWidth => ShowRailLabels ? 80 : 56;

    public double ResultPanelHeight
    {
        get => _settings.ResultPanelHeight;
        set
        {
            var clamped = Math.Clamp(value, Core.Services.SettingsService.MinResultPanelHeight, Core.Services.SettingsService.MaxResultPanelHeight);
            if (Math.Abs(_settings.ResultPanelHeight - clamped) < 0.5) return;
            _settings.ResultPanelHeight = clamped;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public double UiScale => _settings.UiScale;

    public bool HasPlan => Files.Count > 0;
    public int ChangedCount => Files.Count(f => f.IsChanged);
    public int ConflictCount => Files.Count(f => f.Status == Core.Models.PlanStatus.Conflict);
    public int ErrorCount => Files.Count(f => f.Status == Core.Models.PlanStatus.Error);
    public bool HasConflicts => ConflictCount > 0;
    public bool HasErrors => ErrorCount > 0;
    public string ChangedText => Plural(ChangedCount, "изменение", "изменения", "изменений");
    public string ConflictText => Plural(ConflictCount, "конфликт", "конфликта", "конфликтов");
    public string ErrorText => Plural(ErrorCount, "ошибка", "ошибки", "ошибок");
    public string FilesChipText => Plural(Files.Count, "файл", "файла", "файлов");

    private void NotifyPlanChanged()
    {
        foreach (var name in new[] { nameof(PlanSummary), nameof(HasPlan), nameof(ChangedCount), nameof(ConflictCount),
                     nameof(ErrorCount), nameof(HasConflicts), nameof(HasErrors), nameof(ChangedText), nameof(ConflictText), nameof(ErrorText), nameof(FilesChipText) })
            OnPropertyChanged(name);
        NotifyExampleChanged();
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>«1 файл», «3 файла», «12 файлов».</summary>
    public static string Plural(int n, string one, string few, string many)
    {
        var tens = n % 100;
        var units = n % 10;
        var word = tens is >= 11 and <= 14 ? many : units == 1 ? one : units is >= 2 and <= 4 ? few : many;
        return $"{n} {word}";
    }

    partial void OnEditorModeChanged(int value) => OnPropertyChanged(nameof(ShowEmptyState));

    /// <summary>Папка выбрана в диалоге или из списка недавних — запоминается в недавних.</summary>
    public void ChooseFolder(string path)
    {
        FolderPath = path;
        _settings.AddRecentFolder(path);
        OnPropertyChanged(nameof(RecentFolders));
        OnPropertyChanged(nameof(HasRecentFolders));
        Status = $"Папка выбрана: {path}";
    }

    [RelayCommand]
    private void OpenRecentFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!Directory.Exists(path))
        {
            Status = $"Папка не найдена и убрана из недавних: {path}";
            _settings.RemoveRecentFolder(path);
            OnPropertyChanged(nameof(RecentFolders));
            OnPropertyChanged(nameof(HasRecentFolders));
            return;
        }
        ChooseFolder(path);
    }

    [RelayCommand]
    private void ToggleResult() => IsResultOpen = !IsResultOpen;

    public string DefaultFolder
    {
        get => _settings.DefaultFolder;
        set
        {
            value = value?.Trim() ?? string.Empty;
            if (_settings.DefaultFolder == value) return;
            _settings.DefaultFolder = value;
            _settings.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDefaultFolder));
        }
    }

    public bool HasDefaultFolder => !string.IsNullOrEmpty(_settings.DefaultFolder);

    /// <summary>Индекс в SettingsService.RecentFoldersLimits (5/10/20) для сегментов «Хранить в истории».</summary>
    public int RecentFoldersLimitIndex
    {
        get => Math.Max(0, IndexOf(Core.Services.SettingsService.RecentFoldersLimits, _settings.RecentFoldersLimit));
        set
        {
            if (value < 0 || value >= Core.Services.SettingsService.RecentFoldersLimits.Count || value == RecentFoldersLimitIndex) return;
            _settings.RecentFoldersLimit = Core.Services.SettingsService.RecentFoldersLimits[value];
            _settings.Save();
            OnPropertyChanged();
            NotifyRecentFoldersChanged();
        }
    }

    [RelayCommand]
    private void UseCurrentFolderAsDefault()
    {
        if (!HasFolder) return;
        DefaultFolder = FolderPath;
        Status = $"Папка по умолчанию: {FolderPath}";
    }

    [RelayCommand]
    private void ResetDefaultFolder() => DefaultFolder = string.Empty;

    [RelayCommand]
    private void RemoveRecentFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _settings.RemoveRecentFolder(path);
        NotifyRecentFoldersChanged();
    }

    [RelayCommand]
    private void ClearRecentFolders()
    {
        _settings.ClearRecentFolders();
        NotifyRecentFoldersChanged();
        Status = "История папок очищена";
    }

    private void NotifyRecentFoldersChanged()
    {
        OnPropertyChanged(nameof(RecentFolders));
        OnPropertyChanged(nameof(HasRecentFolders));
    }
}
