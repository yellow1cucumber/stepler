using Stepler.Core.Services;

namespace Stepler.Tests;

public class ScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-scan-" + Guid.NewGuid().ToString("N"));

    public ScannerTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub", "deep"));
        File.WriteAllText(Path.Combine(_root, "a.txt"), "x");
        File.WriteAllText(Path.Combine(_root, "sub", "b.txt"), "x");
        File.WriteAllText(Path.Combine(_root, "sub", "d.bak"), "x");
        File.WriteAllText(Path.Combine(_root, "sub", "deep", "c.tmp"), "x");
    }

    [Fact]
    public void Scan_RespectsMaxDepth()
    {
        var files = new FileScanner().Scan(_root, [".txt", ".bak", ".tmp"], maxDepth: 1);
        Assert.Equal(3, files.Count);
        Assert.DoesNotContain(files, p => p.EndsWith("c.tmp", StringComparison.Ordinal));
    }

    [Fact]
    public void Scan_RespectsGlobExclusions()
    {
        var files = new FileScanner().Scan(
            _root, [".txt", ".bak", ".tmp"], excludeGlobs: ["*.bak", "**/*.tmp"]);
        Assert.Equal(2, files.Count);
        Assert.All(files, p => Assert.EndsWith(".txt", p, StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
