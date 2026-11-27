using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Stepler.Core.Models;

namespace Stepler.Core.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    // Тема читается и числом, и строкой («Dark») — файл могли править руками.
    private static readonly JsonSerializerOptions ReadOptions = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly string _path;

    public SettingsService(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Stepler", "settings.json");
        Load();
    }

    public ThemeMode Theme { get; private set; } = ThemeMode.System;
    public string Encoding { get; set; } = "utf-8";
    public int KeepTransactions { get; set; } = 10;
    public bool IncludeFormulas { get; set; }
    public bool IncludeDocxFields { get; set; }
    public string? LastFolder { get; set; }
    public int ScanDepth { get; set; } = 64;
    public string ExcludeGlobs { get; set; } = string.Empty;
    public int AgentCheckIntervalSeconds { get; set; } = 10;
    public string AgentBaseUrl { get; set; } = "http://127.0.0.1:4096";
    public string AgentUsername { get; set; } = "opencode";
    public string AgentPassword { get; set; } = string.Empty;
    public string AgentModel { get; set; } = "opencode/big-pickle";

    // Отображение дерева файлов (настройки шестерни).
    public bool FileTreeGroupByFolder { get; set; } = true;
    public bool FileTreeShowFullPath { get; set; }
    public bool FileTreeShowStatus { get; set; } = true;
    public bool FileTreeShowEdits { get; set; } = true;
    public bool FileTreeShowReason { get; set; } = true;
    public bool FileTreeExpandAll { get; set; } = true;

    public static readonly IReadOnlyList<string> ColorSchemes =
        ["Graphite", "Cobalt", "Ocean", "Mint", "Indigo", "Plum", "Terracotta"];
    public static readonly IReadOnlyList<string> Densities = ["Compact", "Normal", "Comfortable"];
    public static readonly IReadOnlyList<double> UiScales = [0.9, 1.0, 1.1, 1.25];
    /// <summary>Сколько папок хранить в истории: 5, 10 или 20.</summary>
    public static readonly IReadOnlyList<int> RecentFoldersLimits = [5, 10, 20];
    public const int DefaultRecentFoldersLimit = 5;
    public const double MinResultPanelHeight = 160, MaxResultPanelHeight = 800;

    // Вид. Сеттеры не проверяют значения: недопустимые отбрасываются при чтении файла.
    public string ColorScheme { get; set; } = "Graphite";
    public string Density { get; set; } = "Normal";
    public double UiScale { get; set; } = 1.0;
    public bool ShowRailLabels { get; set; } = true;
    public bool AutoOpenResults { get; set; } = true;
    public double ResultPanelHeight { get; set; } = 320;

    /// <summary>Папка, которая открывается при запуске; пусто — последняя открытая.</summary>
    public string DefaultFolder { get; set; } = string.Empty;

    private int _recentFoldersLimit = DefaultRecentFoldersLimit;
    /// <summary>Уменьшение лимита сразу обрезает историю; сохранение — за вызывающим.</summary>
    public int RecentFoldersLimit
    {
        get => _recentFoldersLimit;
        set
        {
            _recentFoldersLimit = RecentFoldersLimits.Contains(value) ? value : DefaultRecentFoldersLimit;
            TrimRecentFolders();
        }
    }

    private List<string> _recentFolders = [];
    public IReadOnlyList<string> RecentFolders => _recentFolders;

    private void TrimRecentFolders()
    {
        if (_recentFolders.Count > _recentFoldersLimit)
            _recentFolders.RemoveRange(_recentFoldersLimit, _recentFolders.Count - _recentFoldersLimit);
    }

    public void ClearRecentFolders()
    {
        _recentFolders.Clear();
        Save();
    }

    /// <summary>Ставит папку первой в истории (без дублей, не больше лимита) и сохраняет.</summary>
    public void AddRecentFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _recentFolders.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
        _recentFolders.Insert(0, path);
        TrimRecentFolders();
        Save();
    }

    /// <summary>Убирает папку из недавних (например, её удалили с диска) и сохраняет.</summary>
    public void RemoveRecentFolder(string path)
    {
        if (_recentFolders.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)) > 0) Save();
    }

    /// <summary>Схема, плотность или масштаб изменились — вид надо перерисовать.</summary>
    public event Action? AppearanceChanged;

    public void RaiseAppearanceChanged() => AppearanceChanged?.Invoke();

    public event Action<ThemeMode>? ThemeChanged;

    public void SetTheme(ThemeMode theme)
    {
        if (Theme == theme) return;
        Theme = theme;
        ThemeChanged?.Invoke(theme);
        Save();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(new SettingsDto
        {
            Theme = Theme,
            Encoding = Encoding,
            KeepTransactions = KeepTransactions,
            IncludeFormulas = IncludeFormulas,
            IncludeDocxFields = IncludeDocxFields,
            LastFolder = LastFolder,
            DefaultFolder = DefaultFolder,
            RecentFoldersLimit = RecentFoldersLimit,
            ScanDepth = ScanDepth,
            ExcludeGlobs = ExcludeGlobs,
            AgentCheckIntervalSeconds = AgentCheckIntervalSeconds,
            AgentBaseUrl = AgentBaseUrl,
            AgentUsername = AgentUsername,
            AgentPassword = AgentPassword,
            AgentModel = AgentModel,
            FileTreeGroupByFolder = FileTreeGroupByFolder,
            FileTreeShowFullPath = FileTreeShowFullPath,
            FileTreeShowStatus = FileTreeShowStatus,
            FileTreeShowEdits = FileTreeShowEdits,
            FileTreeShowReason = FileTreeShowReason,
            FileTreeExpandAll = FileTreeExpandAll,
            ColorScheme = ColorScheme,
            Density = Density,
            UiScale = UiScale,
            ShowRailLabels = ShowRailLabels,
            AutoOpenResults = AutoOpenResults,
            ResultPanelHeight = ResultPanelHeight,
            RecentFolders = _recentFolders,
        }, Options));
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            var dto = ReadTolerant(File.ReadAllText(_path));
            if (dto is null) return;
            Theme = dto.Theme;
            Encoding = dto.Encoding ?? Encoding;
            KeepTransactions = dto.KeepTransactions > 0 ? dto.KeepTransactions : 10;
            IncludeFormulas = dto.IncludeFormulas;
            IncludeDocxFields = dto.IncludeDocxFields;
            LastFolder = dto.LastFolder;
            ScanDepth = dto.ScanDepth is >= 0 and var depth ? depth : 64; // 0 — только выбранная папка
            ExcludeGlobs = dto.ExcludeGlobs ?? string.Empty;
            AgentCheckIntervalSeconds = dto.AgentCheckIntervalSeconds > 0 ? dto.AgentCheckIntervalSeconds : 10;
            AgentBaseUrl = string.IsNullOrWhiteSpace(dto.AgentBaseUrl) ? AgentBaseUrl : dto.AgentBaseUrl;
            AgentUsername = string.IsNullOrWhiteSpace(dto.AgentUsername) ? AgentUsername : dto.AgentUsername;
            AgentPassword = dto.AgentPassword ?? string.Empty;
            AgentModel = string.IsNullOrWhiteSpace(dto.AgentModel) ? AgentModel : dto.AgentModel;
            FileTreeGroupByFolder = dto.FileTreeGroupByFolder ?? FileTreeGroupByFolder;
            FileTreeShowFullPath = dto.FileTreeShowFullPath ?? FileTreeShowFullPath;
            FileTreeShowStatus = dto.FileTreeShowStatus ?? FileTreeShowStatus;
            FileTreeShowEdits = dto.FileTreeShowEdits ?? FileTreeShowEdits;
            FileTreeShowReason = dto.FileTreeShowReason ?? FileTreeShowReason;
            FileTreeExpandAll = dto.FileTreeExpandAll ?? FileTreeExpandAll;
            ColorScheme = ColorSchemes.Contains(dto.ColorScheme) ? dto.ColorScheme! : ColorScheme;
            Density = Densities.Contains(dto.Density) ? dto.Density! : Density;
            UiScale = UiScales.Contains(dto.UiScale ?? 0) ? dto.UiScale!.Value : UiScale;
            ShowRailLabels = dto.ShowRailLabels ?? ShowRailLabels;
            AutoOpenResults = dto.AutoOpenResults ?? AutoOpenResults;
            if (dto.ResultPanelHeight is { } h and >= MinResultPanelHeight and <= MaxResultPanelHeight)
                ResultPanelHeight = h;
            DefaultFolder = dto.DefaultFolder?.Trim() ?? string.Empty;
            RecentFoldersLimit = dto.RecentFoldersLimit ?? DefaultRecentFoldersLimit;
            _recentFolders = (dto.RecentFolders ?? [])
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(RecentFoldersLimit)
                .ToList();
        }
        catch (JsonException)
        {
            // Файл не читается целиком: сохраняем копию, чтобы автосохранение не стёрло пароль и недавние папки.
            try { File.Copy(_path, _path + ".bad", overwrite: true); } catch (IOException) { }
        }
    }

    /// <summary>Поле неверного типа отбрасывается по одному, остальные настройки сохраняются.</summary>
    private static SettingsDto? ReadTolerant(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject root) return null;
        foreach (var prop in typeof(SettingsDto).GetProperties())
        {
            if (!root.TryGetPropertyValue(prop.Name, out var value) || value is null) continue;
            try { value.Deserialize(prop.PropertyType, ReadOptions); }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                root.Remove(prop.Name);
            }
        }
        return root.Deserialize<SettingsDto>(ReadOptions);
    }

    private sealed class SettingsDto
    {
        public ThemeMode Theme { get; set; }
        public string? Encoding { get; set; }
        public int KeepTransactions { get; set; }
        public bool IncludeFormulas { get; set; }
        public bool IncludeDocxFields { get; set; }
        public string? LastFolder { get; set; }
        public string? DefaultFolder { get; set; }
        public int? RecentFoldersLimit { get; set; }
        public int? ScanDepth { get; set; }
        public string? ExcludeGlobs { get; set; }
        public int AgentCheckIntervalSeconds { get; set; }
        public string? AgentBaseUrl { get; set; }
        public string? AgentUsername { get; set; }
        public string? AgentPassword { get; set; }
        public string? AgentModel { get; set; }
        public bool? FileTreeGroupByFolder { get; set; }
        public bool? FileTreeShowFullPath { get; set; }
        public bool? FileTreeShowStatus { get; set; }
        public bool? FileTreeShowEdits { get; set; }
        public bool? FileTreeShowReason { get; set; }
        public bool? FileTreeExpandAll { get; set; }
        public string? ColorScheme { get; set; }
        public string? Density { get; set; }
        public double? UiScale { get; set; }
        public bool? ShowRailLabels { get; set; }
        public bool? AutoOpenResults { get; set; }
        public double? ResultPanelHeight { get; set; }
        public List<string>? RecentFolders { get; set; }
    }
}
