using Avalonia.Headless.XUnit;
using Stepler.Core.Models;

namespace Stepler.Tests;

public class LocalizationTests
{
    [Theory]
    [InlineData(PlanStatus.Ok, "Без изменений")]
    [InlineData(PlanStatus.Changed, "Изменён")]
    [InlineData(PlanStatus.Conflict, "Конфликт")]
    [InlineData(PlanStatus.Error, "Ошибка")]
    public void PlanStatus_HasRussianLabel(PlanStatus status, string expected)
    {
        var plan = new FilePlan("a.txt", "a.txt", [], status, null);
        Assert.Equal(expected, plan.StatusText);
    }

    [Theory]
    [InlineData(NodeType.FolderSource, "Источник папки")]
    [InlineData(NodeType.NameRule, "Правило имени")]
    [InlineData(NodeType.ContentRule, "Правило содержимого")]
    [InlineData(NodeType.Output, "Вывод")]
    public void NodeType_HasRussianLabel(NodeType type, string expected)
        => Assert.Equal(expected, NodeTypeNames.Russian(type));

    // Dock убран: в справке не должно остаться вкладок, зон и раскладок, а «Формы» стали «Шагами».
    private static readonly string[] DockWords = ["вкладк", "раскладк", "VS Code", "«Формы»", "отдельном окне"];

    [AvaloniaFact]
    public void Help_HasNoDockInstructions()
    {
        var vm = ShellTests.Harness.CreateViewModel(new Stepler.Core.Services.SettingsService(
            Path.Combine(Path.GetTempPath(), "stepler-help-" + Guid.NewGuid().ToString("N") + ".json")));
        var inApp = string.Join(' ', vm.HelpSections.Select(s => $"{s.Title} {s.Body} {s.Example}"));
        var web = File.ReadAllText(FindRepoFile("src/Stepler.App/Assets/help/index.html"));

        foreach (var word in DockWords)
        {
            Assert.DoesNotContain(word, inApp, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(word, web, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string FindRepoFile(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException(relative);
    }

    [Theory]
    [InlineData(@"C:\Work", @"C:\Work")]
    [InlineData(@"C:\Users\someone\Documents\Проекты 2026\Отчёты за квартал\Январь", @"C:\…\Отчёты за квартал\Январь")]
    [InlineData(@"\\server\share\Отдел продаж\Архив договоров\2019\Подписанные", @"\\server\…\2019\Подписанные")]
    public void ShortPath_KeepsRootAndLastTwoFolders(string path, string expected)
        => Assert.Equal(expected, Stepler.App.Controls.Converters.ShortenPath(path, 40));
}
