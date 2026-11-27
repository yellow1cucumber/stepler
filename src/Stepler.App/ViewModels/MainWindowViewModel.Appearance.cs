using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.Input;
using Stepler.App.Services;
using Stepler.Core.Services;

namespace Stepler.App.ViewModels;

/// <summary>Плитка цветовой схемы в настройках: превью фона, карточки и акцента.</summary>
public sealed record SchemeTile(string Key, string Name, IBrush Bg, IBrush Surface, IBrush Accent, bool IsActive);

/// <summary>Настройки вида: схема, плотность, размер текста, поведение панели результата.</summary>
public partial class MainWindowViewModel
{
    public string ColorScheme
    {
        get => _settings.ColorScheme;
        set
        {
            if (_settings.ColorScheme == value || !SettingsService.ColorSchemes.Contains(value)) return;
            _settings.ColorScheme = value;
            SaveAppearance();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SchemeTiles));
            Status = $"Цветовая схема: {AppearanceService.DisplayName(value)}";
        }
    }

    public int DensityIndex
    {
        get => Math.Max(0, IndexOf(SettingsService.Densities, _settings.Density));
        set
        {
            if (value < 0 || value >= SettingsService.Densities.Count || value == DensityIndex) return;
            _settings.Density = SettingsService.Densities[value];
            SaveAppearance();
            OnPropertyChanged();
        }
    }

    /// <summary>Индекс в SettingsService.UiScales (90/100/110/125 %) для сегментов «Размер текста».</summary>
    public int UiScaleIndex
    {
        get => Math.Max(0, IndexOf(SettingsService.UiScales, _settings.UiScale));
        set
        {
            if (value < 0 || value >= SettingsService.UiScales.Count || value == UiScaleIndex) return;
            _settings.UiScale = SettingsService.UiScales[value];
            _settings.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(UiScale));
        }
    }

    public bool AutoOpenResults
    {
        get => _settings.AutoOpenResults;
        set
        {
            if (_settings.AutoOpenResults == value) return;
            _settings.AutoOpenResults = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>Превью берётся из текущего варианта темы, чтобы плитка выглядела как окно после выбора.</summary>
    public IReadOnlyList<SchemeTile> SchemeTiles
    {
        get
        {
            var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
            return AppearanceService.Schemes.Select(key => new SchemeTile(
                key,
                AppearanceService.DisplayName(key),
                new SolidColorBrush(AppearanceService.Peek(key, "Bg", dark)),
                new SolidColorBrush(AppearanceService.Peek(key, "Surface", dark)),
                new SolidColorBrush(AppearanceService.Peek(key, "Accent", dark)),
                key == _settings.ColorScheme)).ToArray();
        }
    }

    [RelayCommand]
    private void SetColorScheme(string key) => ColorScheme = key;

    private void SaveAppearance()
    {
        _settings.Save();
        _settings.RaiseAppearanceChanged();
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T value)
    {
        for (var i = 0; i < list.Count; i++)
            if (EqualityComparer<T>.Default.Equals(list[i], value)) return i;
        return -1;
    }
}
