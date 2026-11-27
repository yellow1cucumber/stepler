namespace Stepler.App.ViewModels;

/// <summary>Строка секции «Пример»: как было и как станет.</summary>
public sealed record ExampleRow(string Before, string After);

/// <summary>Режим «Шаги»: заголовок редактора и пример из готового плана.</summary>
public partial class MainWindowViewModel
{
    public const int MaxExampleRows = 3;

    public bool HasSelectedNode => SelectedNode is not null;

    public string StepPositionText => SelectedNode is { } node
        ? $"Шаг {Nodes.IndexOf(node) + 1} из {Nodes.Count}"
        : $"Шагов: {Nodes.Count}";

    /// <summary>До трёх изменённых файлов из текущего плана. Пусто, если плана нет или он устарел.</summary>
    public IReadOnlyList<ExampleRow> StepExample => IsPlanStale
        ? []
        : Files.Where(f => f.IsChanged).Take(MaxExampleRows).Select(ToExample).ToList();

    public bool HasStepExample => StepExample.Count > 0;

    private static ExampleRow ToExample(Core.Models.FilePlan plan)
    {
        var before = Path.GetFileName(plan.PathBefore);
        var after = Path.GetFileName(plan.PathAfter);
        if (string.Equals(before, after, StringComparison.Ordinal) && plan.Edits.Count > 0)
            return new ExampleRow($"{before}: {plan.Edits[0].OldValue}", plan.Edits[0].NewValue);
        return new ExampleRow(before, after);
    }

    /// <summary>Выбор узла на холсте графа — тот же выбранный шаг, что и в списке.</summary>
    public NodeVm? SelectedGraphNode
    {
        get => NodeViewModels.FirstOrDefault(v => ReferenceEquals(v.Model, SelectedNode));
        set { if (value is not null) SelectedNode = value.Model; }
    }

    /// <summary>«Выровнять»: шаги в ряд слева направо в порядке цепочки.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ArrangeNodes()
    {
        for (var i = 0; i < NodeViewModels.Count; i++)
            NodeViewModels[i].Location = new Avalonia.Point(40 + i * 260, 60 + (i % 2) * 40);
        Status = "Узлы выровнены";
    }

    partial void OnIsPlanStaleChanged(bool value) => NotifyExampleChanged();

    private void NotifyExampleChanged()
    {
        OnPropertyChanged(nameof(StepExample));
        OnPropertyChanged(nameof(HasStepExample));
    }

    /// <summary>Подсказка в пустом поле «Корневая папка»: какая папка будет использована на самом деле.</summary>
    public string NodeRootHint => HasFolder ? $"Рабочая папка: {FolderPath}" : "Рабочая папка не выбрана";
}
