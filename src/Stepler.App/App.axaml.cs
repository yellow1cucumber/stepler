using System.Xml;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Media;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using Microsoft.Extensions.DependencyInjection;
using Stepler.Agent;
using Stepler.App.Services;
using Stepler.App.ViewModels;
using Stepler.App.Views;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;
using Stepler.Core.Services;
using Stepler.Documents;

namespace Stepler.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private OpenCodeServerLauncher? _openCodeLauncher;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        AppearanceService.Apply(this, "Graphite", "Normal");
        RegisterYamlHighlighting();
    }

    /// <summary>Регистрирует подсветку YAML до создания главного окна.</summary>
    private static void RegisterYamlHighlighting()
    {
        if (HighlightingManager.Instance.GetDefinition("YAML") is not null) return;
        using var stream = AssetLoader.Open(new Uri("avares://Stepler.App/Assets/YAML-Mode.xshd"));
        using var reader = XmlReader.Create(stream);
        var definition = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        HighlightingManager.Instance.RegisterHighlighting("YAML", [".yaml", ".yml"], definition);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        DisableAvaloniaDataAnnotationValidation();

        _services = BuildServices();
        var settings = _services.GetRequiredService<SettingsService>();
        settings.ThemeChanged += ApplyTheme;
        ApplyTheme(settings.Theme);
        settings.AppearanceChanged += () => AppearanceService.Apply(this, settings.ColorScheme, settings.Density);
        AppearanceService.Apply(this, settings.ColorScheme, settings.Density);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var viewModel = _services.GetRequiredService<MainWindowViewModel>();
            _openCodeLauncher = _services.GetRequiredService<OpenCodeServerLauncher>();
            desktop.MainWindow = new MainWindow { DataContext = viewModel };
            desktop.Exit += (_, _) =>
            {
                _openCodeLauncher?.Dispose();
                _services?.Dispose();
            };
            _ = StartOpenCodeServerAsync(viewModel, settings.AgentBaseUrl);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Поднимает локальный OpenCode до первой проверки статуса агентом.</summary>
    private async Task StartOpenCodeServerAsync(MainWindowViewModel viewModel, string baseUrl)
    {
        if (_openCodeLauncher is null) return;
        viewModel.AgentStatusText = "OpenCode: запуск сервера…";

        var result = await _openCodeLauncher.StartAsync(baseUrl);
        // Пароль сервиса появляется в ~/.config/opencode/service.json при запуске.
        viewModel.ConfigureAgentConnection();
        await viewModel.RefreshAgentStatusAsync();

        if (result == OpenCodeServerStartResult.NotFound)
            viewModel.AgentStatusText = "OpenCode: не найден — автономный режим";
        else if (result == OpenCodeServerStartResult.Failed)
            viewModel.AgentStatusText = "OpenCode: сервер не ответил — автономный режим";
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<IFileScanner, FileScanner>();
        services.AddSingleton<IGraphSerializer, YamlGraphSerializer>();
        services.AddSingleton<IRegexPreviewService, RegexPreviewService>();
        services.AddSingleton<IContentHandler, TextContentHandler>();
        services.AddSingleton<IContentHandler, DocxContentHandler>();
        services.AddSingleton<IContentHandler, XlsxContentHandler>();
        services.AddSingleton<IMappingTableLoader, MappingTableLoader>();
        services.AddSingleton<IGraphExecutor, GraphExecutor>();
        services.AddSingleton<ITransactionService>(sp => new TransactionService(
            sp.GetServices<IContentHandler>(),
            keepTransactions: sp.GetRequiredService<SettingsService>().KeepTransactions));
        services.AddSingleton<IAgentBridge, OpenCodeBridge>();
        services.AddSingleton<OpenCodeServerLauncher>();
        services.AddTransient<MainWindowViewModel>();
        return services.BuildServiceProvider();
    }

    private void ApplyTheme(ThemeMode mode)
        => RequestedThemeVariant = mode switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };

    private static void DisableAvaloniaDataAnnotationValidation()
    {
        var dataValidationPluginsToRemove = BindingPlugins.DataValidators
            .OfType<DataAnnotationsValidationPlugin>().ToArray();
        foreach (var plugin in dataValidationPluginsToRemove)
            BindingPlugins.DataValidators.Remove(plugin);
    }
}
