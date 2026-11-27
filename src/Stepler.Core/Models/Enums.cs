namespace Stepler.Core.Models;

public enum RuleKind
{
    Name,
    Content,
}

public enum NodeType
{
    FolderSource,
    Filter,
    NameRule,
    ContentRule,
    Condition,
    Merge,
    Output,
}

public enum PlanStatus
{
    Ok,
    Changed,
    Conflict,
    Error,
}

public enum ThemeMode
{
    System,
    Light,
    Dark,
}
