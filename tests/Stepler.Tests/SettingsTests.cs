using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Tests;

public class SettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "stepler-settings-" + Guid.NewGuid().ToString("N") + ".json");

    [Fact]
    public void NewSettings_FullPathIsDisabledByDefault()
        => Assert.False(new SettingsService(_path).FileTreeShowFullPath);

    [Fact]
    public void NewSettings_RoundTripAllOptions()
    {
        var settings = new SettingsService(_path)
        {
            ScanDepth = 12,
            ExcludeGlobs = "*.bak; temp/**",
            AgentCheckIntervalSeconds = 3,
            KeepTransactions = 4,
            AgentBaseUrl = "http://localhost:4097",
            AgentUsername = "tester",
            AgentPassword = "secret",
            AgentModel = "opencode/mimo-v2.6-flash-free",
            FileTreeGroupByFolder = false,
            FileTreeShowFullPath = false,
            FileTreeShowStatus = false,
            FileTreeShowEdits = false,
            FileTreeShowReason = false,
            FileTreeExpandAll = false,
        };
        settings.Save();

        var loaded = new SettingsService(_path);
        Assert.Equal(12, loaded.ScanDepth);
        Assert.Equal("*.bak; temp/**", loaded.ExcludeGlobs);
        Assert.Equal(3, loaded.AgentCheckIntervalSeconds);
        Assert.Equal(4, loaded.KeepTransactions);
        Assert.Equal("http://localhost:4097", loaded.AgentBaseUrl);
        Assert.Equal("tester", loaded.AgentUsername);
        Assert.Equal("secret", loaded.AgentPassword);
        Assert.Equal("opencode/mimo-v2.6-flash-free", loaded.AgentModel);
        Assert.False(loaded.FileTreeGroupByFolder);
        Assert.False(loaded.FileTreeShowFullPath);
        Assert.False(loaded.FileTreeShowStatus);
        Assert.False(loaded.FileTreeShowEdits);
        Assert.False(loaded.FileTreeShowReason);
        Assert.False(loaded.FileTreeExpandAll);
    }

    [Fact]
    public void Appearance_RoundTrips()
    {
        var settings = new SettingsService(_path)
        {
            ColorScheme = "Plum",
            Density = "Compact",
            UiScale = 1.25,
            ShowRailLabels = false,
            AutoOpenResults = false,
            ResultPanelHeight = 420,
        };
        settings.Save();

        var loaded = new SettingsService(_path);
        Assert.Equal("Plum", loaded.ColorScheme);
        Assert.Equal("Compact", loaded.Density);
        Assert.Equal(1.25, loaded.UiScale);
        Assert.False(loaded.ShowRailLabels);
        Assert.False(loaded.AutoOpenResults);
        Assert.Equal(420, loaded.ResultPanelHeight);
    }

    [Theory]
    [InlineData("{\"ColorScheme\":\"Розовая\",\"Density\":\"Huge\",\"UiScale\":3,\"ResultPanelHeight\":-5}")]
    [InlineData("{\"ColorScheme\":null,\"Density\":null,\"UiScale\":0,\"ResultPanelHeight\":100000,\"RecentFolders\":null}")]
    public void Appearance_InvalidValues_FallBackToDefaults(string json)
    {
        File.WriteAllText(_path, json);
        var loaded = new SettingsService(_path);
        Assert.Equal("Graphite", loaded.ColorScheme);
        Assert.Equal("Normal", loaded.Density);
        Assert.Equal(1.0, loaded.UiScale);
        Assert.InRange(loaded.ResultPanelHeight, 160, 800);
        Assert.True(loaded.ShowRailLabels);
        Assert.True(loaded.AutoOpenResults);
        Assert.Empty(loaded.RecentFolders);
    }

    [Fact]
    public void RecentFolders_KeepsFiveNewestWithoutDuplicates()
    {
        var settings = new SettingsService(_path);
        foreach (var name in new[] { "a", "b", "c", "d", "e", "f", "g" })
            settings.AddRecentFolder(@"C:\work\" + name);
        settings.AddRecentFolder(@"C:\WORK\C");

        Assert.Equal(5, settings.RecentFolders.Count);
        Assert.Equal(@"C:\WORK\C", settings.RecentFolders[0]);
        Assert.Single(settings.RecentFolders, f => f.Equals(@"C:\work\c", StringComparison.OrdinalIgnoreCase));

        var loaded = new SettingsService(_path);
        Assert.Equal(settings.RecentFolders, loaded.RecentFolders);
    }

    [Fact]
    public void RecentFolders_OverLimitInFile_TrimmedToFive()
    {
        File.WriteAllText(_path, "{\"RecentFolders\":[\"1\",\"2\",\"3\",\"4\",\"5\",\"6\",\"7\",\"\",\"2\"]}");
        Assert.Equal(["1", "2", "3", "4", "5"], new SettingsService(_path).RecentFolders);
    }

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    [Fact]
    public void ScanDepthZero_SurvivesRestart()
    {
        new SettingsService(_path) { ScanDepth = 0 }.Save();
        Assert.Equal(0, new SettingsService(_path).ScanDepth);
    }

    [Fact]
    public void OneBadField_KeepsTheOthers()
    {
        File.WriteAllText(_path, """
            { "Theme": "Dark", "ColorScheme": 5, "AgentPassword": "secret", "RecentFolders": ["D:/a"], "ScanDepth": "x" }
            """);
        var s = new SettingsService(_path);
        Assert.Equal(ThemeMode.Dark, s.Theme);
        Assert.Equal("Graphite", s.ColorScheme);
        Assert.Equal("secret", s.AgentPassword);
        Assert.Equal(["D:/a"], s.RecentFolders);
        Assert.Equal(64, s.ScanDepth);
    }

    [Fact]
    public void UnreadableFile_IsBackedUpBeforeOverwrite()
    {
        File.WriteAllText(_path, "{ not json");
        new SettingsService(_path).Save();
        Assert.Equal("{ not json", File.ReadAllText(_path + ".bad"));
        File.Delete(_path + ".bad");
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(5000)]
    public void ResultPanelHeight_OutOfRange_LoadsDefault(double height)
    {
        File.WriteAllText(_path, $$"""{ "ResultPanelHeight": {{height}} }""");
        Assert.Equal(320, new SettingsService(_path).ResultPanelHeight);
    }

    [Fact]
    public void RemoveRecentFolder_DropsItAndSaves()
    {
        var s = new SettingsService(_path);
        s.AddRecentFolder("D:/a");
        s.AddRecentFolder("D:/b");
        s.RemoveRecentFolder("d:/A");
        Assert.Equal(["D:/b"], new SettingsService(_path).RecentFolders);
    }

    [Fact]
    public void DefaultFolderAndHistoryLimit_RoundTrip()
    {
        new SettingsService(_path) { DefaultFolder = "D:/Отчёты", RecentFoldersLimit = 20 }.Save();
        var s = new SettingsService(_path);
        Assert.Equal("D:/Отчёты", s.DefaultFolder);
        Assert.Equal(20, s.RecentFoldersLimit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(500)]
    public void HistoryLimit_OnlyAllowedValues(int limit)
    {
        File.WriteAllText(_path, $$"""{ "RecentFoldersLimit": {{limit}} }""");
        Assert.Equal(SettingsService.DefaultRecentFoldersLimit, new SettingsService(_path).RecentFoldersLimit);
    }

    [Fact]
    public void HistoryKeepsUpToLimit_AndClears()
    {
        var s = new SettingsService(_path) { RecentFoldersLimit = 10 };
        foreach (var n in Enumerable.Range(1, 12)) s.AddRecentFolder("D:/" + n);
        Assert.Equal(10, s.RecentFolders.Count);
        Assert.Equal("D:/12", s.RecentFolders[0]);
        Assert.Equal(10, new SettingsService(_path).RecentFolders.Count);

        s.RecentFoldersLimit = 5;
        Assert.Equal(5, s.RecentFolders.Count);

        s.ClearRecentFolders();
        Assert.Empty(new SettingsService(_path).RecentFolders);
    }
}
