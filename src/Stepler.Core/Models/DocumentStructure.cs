namespace Stepler.Core.Models;

public sealed class StructureNode
{
    public string Path { get; set; } = string.Empty;
    public string Display { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public List<StructureNode> Children { get; set; } = [];
}

public sealed class DocumentStructure
{
    public string Path { get; set; } = string.Empty;
    public List<StructureNode> Roots { get; set; } = [];
}
