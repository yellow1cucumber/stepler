namespace Stepler.Core.Models;

public sealed record FilePlan(
    string PathBefore,
    string PathAfter,
    IReadOnlyList<ContentEdit> Edits,
    PlanStatus Status,
    string? Message)
{
    public bool IsChanged =>
        !string.Equals(PathBefore, PathAfter, StringComparison.OrdinalIgnoreCase) || Edits.Count > 0;

    // Плоские свойства для контролов с разбором выражений (TreeDataGrid).
    public string StatusText => Status switch
    {
        PlanStatus.Ok => "Без изменений",
        PlanStatus.Changed => "Изменён",
        PlanStatus.Conflict => "Конфликт",
        PlanStatus.Error => "Ошибка",
        _ => Status.ToString(),
    };
    public string MessageText => Message ?? string.Empty;
    public int EditCount => Edits.Count;
}

/// <summary>Описание правила, sufficient для повторного применения при Apply/Redo.</summary>
public sealed record RuleSpec(
    string Id,
    string Find,
    string Replace,
    bool IsRegex,
    bool IgnoreCase = false,
    bool WholeWord = false,
    bool Multiline = false,
    bool Singleline = false,
    string Mode = "replace");

public sealed record ContentEdit(
    string NodePath,
    string OldValue,
    string NewValue,
    string RuleId,
    RuleSpec? Rule = null,
    bool Delete = false);

public sealed record ValidationIssue(string Path, string Message, bool IsError);

public sealed record ApplyProgress(int Done, int Total, string Current);

public sealed record RegexMatchInfo(int Index, int Length, string Value, IReadOnlyList<string> Groups);

public sealed class RegexPreviewResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public string Replaced { get; init; } = string.Empty;
    public IReadOnlyList<RegexMatchInfo> Matches { get; init; } = [];
    public IReadOnlyList<string> Explanation { get; init; } = [];
}

public sealed class RegexFlags
{
    public bool IgnoreCase { get; set; }
    public bool Multiline { get; set; }
    public bool Singleline { get; set; }
    public bool CultureInvariant { get; set; }
}

public sealed record AgentReply(string Text, string? SuggestedYaml, bool NeedsConfirmation);

public sealed class JournalEntry
{
    public JournalEntry(string kind, string pathBefore, string pathAfter, string backupBefore, string backupAfter,
        string hashBefore, string hashAfter, IReadOnlyList<ContentEdit> edits)
    {
        Kind = kind;
        PathBefore = pathBefore;
        PathAfter = pathAfter;
        BackupBefore = backupBefore;
        BackupAfter = backupAfter;
        HashBefore = hashBefore;
        HashAfter = hashAfter;
        Edits = edits;
    }

    public string Kind { get; set; }
    public string PathBefore { get; set; }
    public string PathAfter { get; set; }
    public string BackupBefore { get; set; }
    public string BackupAfter { get; set; }
    public string HashBefore { get; set; }
    public string HashAfter { get; set; }
    public IReadOnlyList<ContentEdit> Edits { get; set; }
}

public sealed class Journal
{
    public string Id { get; set; } = string.Empty;
    public string Root { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; }
    public string Status { get; set; } = "applied";
    public List<JournalEntry> Entries { get; set; } = [];
}
