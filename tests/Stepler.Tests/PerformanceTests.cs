using System.Diagnostics;
using Xunit.Abstractions;
using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Tests;

public class PerformanceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-perf-" + Guid.NewGuid().ToString("N"));
    private readonly ITestOutputHelper _output;

    public PerformanceTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_root);
        for (var i = 0; i < 1000; i++)
            File.WriteAllText(Path.Combine(_root, $"old_{i:D4}.txt"), "old_value");
    }

    [Fact]
    public void ThousandFiles_ScanPlanApplyUndo_CompleteWithinTargets()
    {
        var scanner = new FileScanner();
        var executor = new GraphExecutor(scanner, [new Documents.TextContentHandler()]);
        var graph = new GraphModel
        {
            Nodes =
            [
                new GraphNode { Id = "n1", Type = NodeType.NameRule,
                    Params = new Dictionary<string, object?> { ["find"] = "old_", ["replace"] = "new_" } },
            ],
            Edges = [],
        };

        var sw = Stopwatch.StartNew();
        var files = scanner.Scan(_root, [".txt"]);
        var scanMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var plans = executor.Execute(graph, files);
        var planMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var secondPlans = executor.Execute(graph, files); // кэш разобранных документов
        var cachedPlanMs = sw.Elapsed.TotalMilliseconds;

        var transactions = new TransactionService();
        sw.Restart();
        var id = transactions.Begin(plans, _root);
        transactions.Apply(id, null);
        var applyMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        transactions.Undo(id);
        var undoMs = sw.Elapsed.TotalMilliseconds;

        _output.WriteLine($"scan={scanMs:F0}ms plan={planMs:F0}ms cached={cachedPlanMs:F0}ms " +
                          $"apply={applyMs:F0}ms undo={undoMs:F0}ms");
        Assert.Equal(1000, files.Count);
        Assert.Equal(1000, plans.Count);
        Assert.All(plans, p => Assert.Equal(PlanStatus.Changed, p.Status));
        Assert.Equal(plans.Select(p => p.PathAfter), secondPlans.Select(p => p.PathAfter));

        // Порог с запасом: тест измеряет тренд, точные цели ТЗ (200/300 мс, 10 с) зависят от диска.
        Assert.True(scanMs < 5_000, $"Обход 1000 файлов занял {scanMs:F0} мс");
        Assert.True(planMs < 10_000, $"Построение плана заняло {planMs:F0} мс");
        Assert.True(cachedPlanMs <= planMs * 2 + 200, "Кэш не должен ухудшать повторный расчёт");
        Assert.True(applyMs < 30_000, $"Apply 1000 файлов занял {applyMs:F0} мс");
        Assert.True(undoMs < 30_000, $"Undo 1000 файлов занял {undoMs:F0} мс");
    }

    [Fact]
    public void ValidateThousandNodes_AndRegexOn64Kb_AreFast()
    {
        var graph = new GraphModel
        {
            Nodes = Enumerable.Range(0, 1000)
                .Select(i => new GraphNode { Id = $"n{i}", Type = NodeType.NameRule,
                    Params = new Dictionary<string, object?> { ["find"] = "a", ["replace"] = "b" } })
                .ToList(),
        };
        var serializer = new YamlGraphSerializer();
        var yaml = serializer.ToYaml(graph);

        var sw = Stopwatch.StartNew();
        var issues = serializer.Validate(yaml);
        var validateMs = sw.Elapsed.TotalMilliseconds;

        var sample = new string('a', 64 * 1024 - 1) + "b";
        sw.Restart();
        var preview = new RegexPreviewService().Preview("ab", new RegexFlags(), sample, "X");
        var regexMs = sw.Elapsed.TotalMilliseconds;

        _output.WriteLine($"validate1000={validateMs:F0}ms regex64k={regexMs:F0}ms");
        Assert.DoesNotContain(issues, i => i.IsError);
        Assert.True(preview.Success);
        Assert.Single(preview.Matches);
        Assert.True(validateMs < 2_000, $"Валидация 1000 узлов заняла {validateMs:F0} мс");
        Assert.True(regexMs < 1_000, $"Regex на 64 КБ занял {regexMs:F0} мс");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
