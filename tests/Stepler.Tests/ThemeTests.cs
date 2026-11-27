using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Stepler.Agent;
using Stepler.App.Services;
using Stepler.App.ViewModels;
using Stepler.App.Views;
using Stepler.Core.Services;
using Stepler.Documents;

namespace Stepler.Tests;

public class ThemeTests
{
    [AvaloniaFact]
    public void LightAndDarkThemes_ResolveDistinctTokens_AndWindowRenders()
    {
        var settingsPath = Path.Combine(Path.GetTempPath(), "stepler-theme-" + Guid.NewGuid().ToString("N") + ".json");
        var settings = new SettingsService(settingsPath);
        var serializer = new YamlGraphSerializer();
        var scanner = new FileScanner();
        var vm = new MainWindowViewModel(
            scanner, serializer, new GraphExecutor(scanner), new RegexPreviewService(),
            new TransactionService(), new OpenCodeBridge(serializer), settings, [new TextContentHandler()]);

        var window = new MainWindow { DataContext = vm };
        window.Show();
        window.Measure(new Size(1400, 900));
        window.Arrange(new Rect(0, 0, 1400, 900));
        Dispatcher.UIThread.RunJobs();

        var app = Application.Current!;
        app.RequestedThemeVariant = ThemeVariant.Light;
        Dispatcher.UIThread.RunJobs();
        var found = ((Avalonia.Controls.IResourceHost)app).TryGetResource("Bg", ThemeVariant.Light, out var lightValue);
        var light = lightValue as SolidColorBrush;

        app.RequestedThemeVariant = ThemeVariant.Dark;
        Dispatcher.UIThread.RunJobs();
        var foundDark = ((Avalonia.Controls.IResourceHost)app).TryGetResource("Bg", ThemeVariant.Dark, out var darkValue);
        var dark = darkValue as SolidColorBrush;

        Assert.True(found, "Светлая тема не содержит Bg");
        Assert.True(foundDark, "Тёмная тема не содержит Bg");
        Assert.NotNull(light);
        Assert.NotNull(dark);
        Assert.NotEqual(light!.Color, dark!.Color);
        Assert.Equal("#FF0E0E0E", dark.Color.ToString(), ignoreCase: true);

        window.Close();
        if (File.Exists(settingsPath)) File.Delete(settingsPath);
    }
    private static Color Brush(string key, ThemeVariant variant)
    {
        Assert.True(((IResourceHost)Application.Current!).TryGetResource(key, variant, out var value), $"Нет ресурса {key} ({variant})");
        return Assert.IsType<SolidColorBrush>(value).Color;
    }

    [AvaloniaFact]
    public void EveryScheme_DefinesAllTokens_InLightAndDark()
    {
        Assert.Equal(["Graphite", "Cobalt", "Ocean", "Mint", "Indigo", "Plum", "Terracotta"], AppearanceService.Schemes);
        try
        {
            foreach (var scheme in AppearanceService.Schemes)
            {
                AppearanceService.Apply(Application.Current!, scheme, "Normal");
                foreach (var key in AppearanceService.TokenKeys)
                {
                    Brush(key, ThemeVariant.Light);
                    Brush(key, ThemeVariant.Dark);
                }
                Assert.NotEqual(Brush("Bg", ThemeVariant.Light), Brush("Bg", ThemeVariant.Dark));
            }
        }
        finally { AppearanceService.Apply(Application.Current!, "Graphite", "Normal"); }
    }

    [AvaloniaFact]
    public void SwitchingScheme_ChangesAccent_InOpenWindow()
    {
        var app = Application.Current!;
        app.RequestedThemeVariant = ThemeVariant.Light;
        var border = new Border { Width = 10, Height = 10 };
        border.Bind(Border.BackgroundProperty, border.GetResourceObservable("Accent"));
        var window = new Window { Content = border };
        window.Show();
        try
        {
            AppearanceService.Apply(app, "Graphite", "Normal");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse("#1F1F1F"), ((SolidColorBrush)border.Background!).Color);

            AppearanceService.Apply(app, "Cobalt", "Normal");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse("#3E6AF0"), ((SolidColorBrush)border.Background!).Color);
            Assert.Equal(Color.Parse("#3E6AF0"), Brush("Accent", ThemeVariant.Light));
            Assert.Single(app.Resources.MergedDictionaries, d => d is ResourceDictionary r && r.ContainsKey(AppearanceService.SchemeMarker));
        }
        finally
        {
            AppearanceService.Apply(app, "Graphite", "Normal");
            app.RequestedThemeVariant = ThemeVariant.Default;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SwitchingDensity_ChangesControlHeight()
    {
        var app = Application.Current!;
        double Height() => app.TryGetResource("ControlHeight", null, out var v) ? (double)v! : -1;
        try
        {
            AppearanceService.Apply(app, "Graphite", "Normal");
            Assert.Equal(40, Height());
            AppearanceService.Apply(app, "Graphite", "Compact");
            Assert.Equal(32, Height());
            AppearanceService.Apply(app, "Graphite", "Comfortable");
            Assert.Equal(44, Height());
        }
        finally { AppearanceService.Apply(app, "Graphite", "Normal"); }
    }
}
