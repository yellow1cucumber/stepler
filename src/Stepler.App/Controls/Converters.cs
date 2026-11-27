using System.Globalization;
using Avalonia.Data.Converters;

namespace Stepler.App.Controls;

public static class Converters
{
    /// <summary>Выключенный шаг в списке бледнее.</summary>
    public static readonly IValueConverter EnabledOpacity = new FuncValueConverter<bool, double>(enabled => enabled ? 1 : 0.55);

    /// <summary>Иконка типа шага.</summary>
    public static readonly IValueConverter NodeIcon = new FuncValueConverter<Core.Models.NodeType, string>(type => type switch
    {
        Core.Models.NodeType.FolderSource => "folder",
        Core.Models.NodeType.Filter => "filter",
        Core.Models.NodeType.NameRule => "rename",
        Core.Models.NodeType.ContentRule => "text",
        Core.Models.NodeType.Condition => "condition",
        Core.Models.NodeType.Merge => "merge",
        _ => "output",
    });

    /// <summary>То же по строковому имени типа (пункты меню «Добавить шаг»).</summary>
    public static readonly IValueConverter NodeIconByName = new FuncValueConverter<string?, string?>(name =>
        Enum.TryParse<Core.Models.NodeType>(name, out var type) ? (string?)NodeIcon.Convert(type, typeof(string), null, CultureInfo.InvariantCulture) : "steps");

    /// <summary>true, если значение совпадает с параметром (сравнение строк): номер режима, имя схемы.</summary>
    public static readonly IValueConverter Is = new FuncValueConverter<object?, object?, bool>(
        (value, parameter) => string.Equals(Convert.ToString(value, CultureInfo.InvariantCulture),
            Convert.ToString(parameter, CultureInfo.InvariantCulture), StringComparison.Ordinal));

    public static readonly IValueConverter IsNot = new FuncValueConverter<object?, object?, bool>(
        (value, parameter) => !string.Equals(Convert.ToString(value, CultureInfo.InvariantCulture),
            Convert.ToString(parameter, CultureInfo.InvariantCulture), StringComparison.Ordinal));

    /// <summary>
    /// Длинный путь «C:\…\родитель\папка»: видны диск и две последние папки.
    /// Своя замена PrefixCharacterEllipsis — та падает в Avalonia на длинных путях с кириллицей.
    /// </summary>
    public static readonly IValueConverter ShortPath = new FuncValueConverter<string?, string>(p => ShortenPath(p ?? string.Empty, 48));

    public static string ShortenPath(string path, int maxLength)
    {
        if (path.Length <= maxLength) return path;
        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 3) return path;
        var root = path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\" + parts[0] : parts[0];
        return $@"{root}\…\{parts[^2]}\{parts[^1]}";
    }
}
