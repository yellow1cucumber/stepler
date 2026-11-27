using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Stepler.Core.Services;

namespace Stepler.App.Services;

/// <summary>
/// Цветовые схемы и плотность интерфейса. Держит в <c>Application.Resources.MergedDictionaries</c>
/// ровно один словарь схемы (Light/Dark) и один словарь плотности и подменяет их при смене.
/// </summary>
public static class AppearanceService
{
    /// <summary>Ключ-метка словаря схемы, чтобы найти и заменить его.</summary>
    public const string SchemeMarker = "Stepler.Scheme";
    public const string DensityMarker = "Stepler.Density";

    public static IReadOnlyList<string> Schemes => SettingsService.ColorSchemes;

    public static readonly IReadOnlyList<string> TokenKeys =
    [
        "Bg", "Surface", "Surface2", "Hover", "Border", "BorderStrong", "Text", "Text2", "Text3",
        "Accent", "AccentHover", "AccentSoft", "AccentText", "OnAccent",
        "Success", "SuccessSoft", "Warning", "WarningSoft", "Danger", "DangerSoft",
    ];

    public static string DisplayName(string key) => key switch
    {
        "Graphite" => "Графит",
        "Cobalt" => "Кобальт",
        "Ocean" => "Океан",
        "Mint" => "Мята",
        "Indigo" => "Индиго",
        "Plum" => "Слива",
        "Terracotta" => "Терракота",
        _ => key,
    };

    // Порядок значений — как в TokenKeys. Статусы общие для всех схем (макет Penpot, доска 00/00b).
    private const string LightStatus = "#1E8E5F #E5F5EC #B26A00 #FFF3DC #C93A3A #FCEAEA";
    private const string DarkStatus = "#4CC38A #15291F #E8A93A #2E2414 #F07070 #311A1C";

    private static readonly Dictionary<string, (string Light, string Dark)> Palettes = new()
    {
        ["Graphite"] = (
            "#F5F5F5 #FFFFFF #FAFAFA #EFEFEF #E4E4E4 #CFCFCF #141414 #575757 #8F8F8F #1F1F1F #000000 #ECECEC #141414 #FFFFFF",
            "#0E0E0E #161616 #1B1B1B #242424 #2B2B2B #3C3C3C #EDEDED #A8A8A8 #707070 #EDEDED #FFFFFF #2A2A2A #FFFFFF #111111"),
        ["Cobalt"] = (
            "#F4F5F7 #FFFFFF #F7F8FA #EEF0F3 #E2E5EA #CDD2DA #171A1F #525A66 #8A919C #3E6AF0 #2F59D9 #ECF1FE #2648B8 #FFFFFF",
            "#0F1115 #171A1F #1C2026 #242931 #2A3039 #3A414C #E9ECF1 #A6AEBB #6E7684 #7C9BFF #97B0FF #1D2846 #A9BDFF #0B1020"),
        ["Ocean"] = (
            "#F3F6F8 #FFFFFF #F7FAFB #EBF0F3 #DEE5EA #C6D0D8 #13202A #4A5B68 #82929E #0877B8 #06649C #E4F2FA #055A8C #FFFFFF",
            "#0C1217 #121A21 #172029 #1F2A34 #24313C #33434F #E4ECF1 #9DB0BD #677A87 #4DB4EE #73C5F3 #11304A #8FD0F5 #04202F"),
        ["Mint"] = (
            "#F4F5F3 #FFFFFF #F8F9F7 #EDEFEC #E1E4DF #CBD0C8 #161A17 #4F5852 #868F88 #0E8C7B #0B7768 #E3F4F1 #0A6B5E #FFFFFF",
            "#0F1211 #161A19 #1B201E #232927 #29302D #38403C #E7ECE9 #A4AEA8 #6D7771 #3CC8B0 #5BD6C1 #15302B #7FE0CF #06201B"),
        ["Indigo"] = (
            "#F5F5F8 #FFFFFF #F8F8FB #EFEFF5 #E3E3EC #CECEDB #18171F #55536A #8C8AA0 #5B4FE0 #4B40C9 #EFEDFD #3F34B0 #FFFFFF",
            "#100F16 #17161F #1C1B26 #25232F #2B2937 #3B3849 #EAE9F2 #AAA8BD #727089 #968CFF #ADA5FF #25214A #BDB6FF #120E30"),
        ["Plum"] = (
            "#F6F4F5 #FFFFFF #FAF8F9 #F0ECEE #E5DFE2 #D0C8CC #1C1619 #5A4E54 #92868C #A63D78 #8E3165 #F8E9F1 #7F2B5A #FFFFFF",
            "#120E10 #1A1518 #1F191D #2A2227 #30272C #42363C #F0E9EC #B3A5AC #7B6D74 #E07AB2 #E996C3 #3A1C2C #F0A9CE #2A0B1B"),
        ["Terracotta"] = (
            "#F6F4F1 #FFFFFF #FAF8F6 #F0EDE8 #E6E1DA #D2CBC1 #1C1815 #5C544C #948A80 #C8551F #B04716 #FCEEE6 #9A3F13 #FFFFFF",
            "#13110F #1B1815 #201C19 #2A2521 #312B26 #433B34 #F0EBE6 #B5AAA0 #7D7268 #F08A55 #F5A178 #3A2216 #F7B593 #2A1206"),
    };

    private static readonly string[] AccentBrushKeys =
    [
        "SystemControlHighlightAccentBrush", "SystemControlBackgroundAccentBrush", "SystemControlForegroundAccentBrush",
        "ToggleSwitchFillOn", "ToggleSwitchStrokeOn",
        "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundStrokeChecked",
        "CheckBoxCheckBackgroundFillIndeterminate", "CheckBoxCheckBackgroundStrokeIndeterminate",
        "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedStroke",
        "TextControlBorderBrushFocused", "ProgressBarForeground", "SliderTrackValueFill", "SliderThumbBackground",
        "ComboBoxItemBackgroundSelected",
    ];

    private static readonly string[] AccentHoverBrushKeys =
    [
        "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed", "ToggleSwitchStrokeOnPointerOver", "ToggleSwitchStrokeOnPressed",
        "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed",
        "CheckBoxCheckBackgroundStrokeCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPressed",
        "RadioButtonOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedFillPressed",
        "RadioButtonOuterEllipseCheckedStrokePointerOver", "RadioButtonOuterEllipseCheckedStrokePressed",
        "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed",
    ];

    private static readonly string[] OnAccentBrushKeys =
    [
        "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchKnobFillOnPressed",
        "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed",
        "RadioButtonCheckGlyphFill", "RadioButtonCheckGlyphFillPointerOver", "RadioButtonCheckGlyphFillPressed",
    ];

    private static readonly Dictionary<string, double> DensityFactor = new()
    {
        ["Compact"] = 0.75, ["Normal"] = 1.0, ["Comfortable"] = 1.25,
    };

    /// <summary>Подключает схему и плотность; неизвестные имена заменяются на Графит и «Обычно».</summary>
    public static void Apply(Application app, string scheme, string density)
    {
        Replace(app, SchemeMarker, BuildScheme(Palettes.ContainsKey(scheme) ? scheme : "Graphite"));
        Replace(app, DensityMarker, BuildDensity(DensityFactor.ContainsKey(density) ? density : "Normal"));
    }

    /// <summary>Цвет токена схемы без подключения (для плиток выбора схемы).</summary>
    public static Color Peek(string scheme, string token, bool dark)
    {
        var (light, darkHex) = Palettes.TryGetValue(scheme, out var p) ? p : Palettes["Graphite"];
        var values = Split(dark ? darkHex : light, dark);
        return Color.Parse(values[TokenKeys.ToList().IndexOf(token)]);
    }

    private static void Replace(Application app, string marker, ResourceDictionary fresh)
    {
        var merged = app.Resources.MergedDictionaries;
        var old = merged.OfType<ResourceDictionary>().FirstOrDefault(d => d.ContainsKey(marker));
        if (old is null) merged.Add(fresh);
        else merged[merged.IndexOf(old)] = fresh;
    }

    private static string[] Split(string palette, bool dark)
        => (palette + " " + (dark ? DarkStatus : LightStatus)).Split(' ');

    private static ResourceDictionary BuildScheme(string scheme)
    {
        var (light, dark) = Palettes[scheme];
        var dict = new ResourceDictionary { [SchemeMarker] = scheme };
        dict.ThemeDictionaries[ThemeVariant.Light] = BuildVariant(Split(light, false));
        dict.ThemeDictionaries[ThemeVariant.Dark] = BuildVariant(Split(dark, true));
        return dict;
    }

    private static ResourceDictionary BuildVariant(string[] values)
    {
        var dict = new ResourceDictionary();
        for (var i = 0; i < TokenKeys.Count; i++)
        {
            var color = Color.Parse(values[i]);
            dict[TokenKeys[i] + "Color"] = color;
            dict[TokenKeys[i]] = new SolidColorBrush(color);
        }
        // Fluent берёт акцент (выделение, флажки, ползунки) из этих ключей.
        var accent = (Color)dict["AccentColor"]!;
        foreach (var key in new[] { "SystemAccentColor", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3",
                     "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3" })
            dict[key] = accent;
        // Кисти Fluent, которые берут системный акцент напрямую: без них флажки и переключатели оставались синими.
        foreach (var key in AccentBrushKeys) dict[key] = dict["Accent"];
        foreach (var key in AccentHoverBrushKeys) dict[key] = dict["AccentHover"];
        foreach (var key in OnAccentBrushKeys) dict[key] = dict["OnAccent"];
        return dict;
    }

    private static ResourceDictionary BuildDensity(string density)
    {
        var k = DensityFactor[density];
        var (height, small) = density switch { "Compact" => (32d, 28d), "Comfortable" => (44d, 36d), _ => (40d, 32d) };
        return new ResourceDictionary
        {
            [DensityMarker] = density,
            ["ControlHeight"] = height,
            ["ControlHeightSm"] = small,
            ["CardPadding"] = new Thickness(Math.Round(20 * k)),
            ["PagePadding"] = new Thickness(Math.Round(32 * k), Math.Round(28 * k)),
            ["GapS"] = Math.Round(8 * k),
            ["GapM"] = Math.Round(12 * k),
            ["GapL"] = Math.Round(20 * k),
            ["RadiusS"] = new CornerRadius(8),
            ["RadiusM"] = new CornerRadius(12),
        };
    }
}
