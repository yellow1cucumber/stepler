namespace Stepler.Core.Models;

/// <summary>Русские названия типов узлов для отображения в интерфейсе.</summary>
public static class NodeTypeNames
{
    public static string Russian(NodeType type) => type switch
    {
        NodeType.FolderSource => "Источник папки",
        NodeType.Filter => "Фильтр",
        NodeType.NameRule => "Правило имени",
        NodeType.ContentRule => "Правило содержимого",
        NodeType.Condition => "Условие",
        NodeType.Merge => "Объединение",
        NodeType.Output => "Вывод",
        _ => type.ToString(),
    };
}
