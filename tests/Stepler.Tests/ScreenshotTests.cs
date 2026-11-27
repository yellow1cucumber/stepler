using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Stepler.App.Services;
using Stepler.App.ViewModels;

namespace Stepler.Tests;

/// <summary>
/// Снимки всех режимов для сверки с макетом глазами. Запуск: dotnet test --filter Category=Screenshots.
/// PNG пишутся в artifacts/screens/ в корне репозитория.
/// </summary>
[Trait("Category", "Screenshots")]
public class ScreenshotTests
{
    private static readonly string OutDir = Path.Combine(FindRepoRoot(), "artifacts", "screens");

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Stepler.slnx")) && !Directory.Exists(Path.Combine(dir.FullName, "src", "Stepler.App")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }

    [AvaloniaTheory]
    [InlineData(1280, 800)]
    [InlineData(1440, 900)]
    public async Task AllModes(int width, int height)
    {
        Directory.CreateDirectory(OutDir);
        var app = Application.Current!;
        try
        {
            foreach (var (variant, tag) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
            {
                app.RequestedThemeVariant = variant;

                using (var empty = new ShellTests.Harness(width, height, withFolder: false))
                    Save(empty, $"{width}-{tag}-00-empty");

                using var h = new ShellTests.Harness(width, height);
                for (var i = 0; i < 12; i++) File.WriteAllText(Path.Combine(h.Folder, $"old_report_{i}.txt"), "old value");
                h.Vm.SelectedNode = h.Vm.Nodes[^1];
                await h.Vm.BuildPlanCommand.ExecuteAsync(null);
                h.Vm.IsResultOpen = false;
                h.Pump();

                foreach (var (mode, name) in new[] { (0, "steps"), (1, "graph"), (2, "agent"), (3, "yaml"), (4, "regex"), (5, "settings"), (6, "help") })
                {
                    h.Vm.EditorMode = mode;
                    h.Pump();
                    Save(h, $"{width}-{tag}-{mode + 1:00}-{name}");
                }

                h.Vm.EditorMode = EditorModes.Steps;
                h.Vm.IsResultOpen = true;
                h.Pump();
                Save(h, $"{width}-{tag}-08-result");
            }
        }
        finally
        {
            app.RequestedThemeVariant = ThemeVariant.Default;
            AppearanceService.Apply(app, "Graphite", "Normal");
        }
    }

    private static void Save(ShellTests.Harness h, string name)
    {
        h.Pump();
        var frame = h.Window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Кадр не отрисован");
        frame.Save(Path.Combine(OutDir, name + ".png"));
    }

    /// <summary>
    /// Снимки для веб-справки (src/Stepler.App/Assets/help/assets). Пишут в исходники, поэтому запускаются
    /// только явно: $env:STEPLER_HELP_SCREENS="1"; dotnet test --filter "FullyQualifiedName~HelpImages".
    /// </summary>
    [AvaloniaFact]
    public async Task HelpImages()
    {
        if (Environment.GetEnvironmentVariable("STEPLER_HELP_SCREENS") != "1") return;
        var outDir = Path.Combine(FindRepoRoot(), "src", "Stepler.App", "Assets", "help", "assets");
        var app = Application.Current!;
        app.RequestedThemeVariant = ThemeVariant.Light;
        AppearanceService.Apply(app, "Graphite", "Normal");
        try
        {
            using var h = new ShellTests.Harness(1440, 900, configure: settings =>
            {
                settings.RecentFoldersLimit = 10;
                foreach (var f in new[] { @"D:\Архив\Договоры 2025", @"D:\Документы\Сметы", @"\\server\Отдел продаж\Прайс-листы", @"D:\Документы\Отчёты 2026" })
                    settings.AddRecentFolder(f);
                settings.DefaultFolder = @"D:\Документы\Отчёты 2026";
            }, createVm: settings =>
            {
                var serializer = new Stepler.Core.Services.YamlGraphSerializer();
                var scanner = new Stepler.Core.Services.FileScanner();
                Stepler.Core.Interfaces.IContentHandler[] handlers =
                    [new Stepler.Documents.TextContentHandler(), new Stepler.Documents.DocxContentHandler(), new Stepler.Documents.XlsxContentHandler()];
                return new MainWindowViewModel(scanner, serializer, new Stepler.Core.Services.GraphExecutor(scanner, handlers),
                    new Stepler.Core.Services.RegexPreviewService(), new Stepler.Core.Services.TransactionService(),
                    new Stepler.Agent.OpenCodeBridge(serializer), settings, handlers);
            });
            foreach (var name in new[] { "old_отчёт_январь", "old_отчёт_февраль", "old_отчёт_март", "old_смета", "old_акт_сверки", "old_договор_поставки" })
                File.WriteAllText(Path.Combine(h.Folder, name + ".txt"), "Номер: old_2026-01\nКлиент: old_client\nСумма: 120 000 ₽\n");
            File.WriteAllText(Path.Combine(h.Folder, "readme.md"), "Папка с отчётами за квартал.\n");
            // На снимке не должно быть временного пути с именем пользователя.
            h.Find<Avalonia.Controls.TextBlock>("FolderText").Text = @"D:\Документы\Отчёты 2026";

            h.Vm.SelectedNode = h.Vm.Nodes[1];
            await h.Vm.BuildPlanCommand.ExecuteAsync(null);
            h.Vm.IsResultOpen = false;
            h.Pump();
            Save(h, outDir, "01-forms");

            h.Vm.EditorMode = EditorModes.Graph;
            Save(h, outDir, "02-graph");

            h.Vm.EditorMode = EditorModes.Regex;
            h.Vm.Sample = "old_отчёт_январь.txt";
            Save(h, outDir, "03-regex");

            h.Vm.EditorMode = EditorModes.Settings;
            h.Pump();
            h.Find<Avalonia.Controls.ListBox>("SettingsNav").SelectedIndex = 1; // «Папки»
            Save(h, outDir, "04-settings");

            h.Vm.EditorMode = EditorModes.Help;
            Save(h, outDir, "05-help");

            h.Vm.EditorMode = EditorModes.Steps;
            h.Vm.IsResultOpen = true;
            Save(h, outDir, "06-result");

            h.Vm.IsResultOpen = false;
            h.Vm.EditorMode = EditorModes.Agent;
            h.Vm.LastAgentRequest = "Во всех отчётах замени префикс old_ на new_ — и в именах файлов, и в тексте.";
            h.Vm.AgentReply = "Предлагаю два шага:\n1. Правило имени: найти «old_», заменить на «new_».\n" +
                              "2. Правило содержимого для txt, docx и xlsx: та же замена в тексте.\n" +
                              "Нажмите «Поставить в «Шаги»», затем «Предпросмотр», чтобы проверить результат.";
            Save(h, outDir, "07-agent");
        }
        finally
        {
            app.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    private static void Save(ShellTests.Harness h, string dir, string name)
    {
        h.Pump();
        h.Pump();
        var frame = h.Window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Кадр не отрисован");
        frame.Save(Path.Combine(dir, name + ".png"));
    }
}
