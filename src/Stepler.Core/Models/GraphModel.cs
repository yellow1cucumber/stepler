namespace Stepler.Core.Models;

/// <summary>Единая модель графа — источник истины для всех трёх режимов описания.</summary>
public sealed class GraphModel
{
    public int Version { get; set; } = 1;
    public List<GraphNode> Nodes { get; set; } = [];
    public List<GraphEdge> Edges { get; set; } = [];
}

/// <summary>Уведомляет UI о смене Id/имени/типа, чтобы список узлов обновлялся без пересоздания.</summary>
public sealed class GraphNode : System.ComponentModel.INotifyPropertyChanged
{
    private string _id = string.Empty;
    private string _name = string.Empty;
    private NodeType _type = NodeType.NameRule;

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    private void Changed(params string[] names)
    {
        foreach (var name in names) PropertyChanged?.Invoke(this, new(name));
    }

    public string Id
    {
        get => _id;
        set { _id = value; Changed(nameof(Id), nameof(DisplayName)); }
    }

    /// <summary>Читаемое имя узла. В YAML сохраняется как name.</summary>
    public string Name
    {
        get => _name;
        set { _name = value; Changed(nameof(Name), nameof(DisplayName)); }
    }

    public NodeType Type
    {
        get => _type;
        set { _type = value; Changed(nameof(Type), nameof(TypeTitle), nameof(Summary)); }
    }

    /// <summary>Имя для отображения: пользовательское или «Узел №…».</summary>
    [YamlDotNet.Serialization.YamlIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"Узел №{DisplayNumber}" : Name;

    [YamlDotNet.Serialization.YamlIgnore]
    private string DisplayNumber => Id.StartsWith('n') && int.TryParse(Id.AsSpan(1), out var number)
        ? number.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : Id;

    /// <summary>Русское название типа для списка узлов; в YAML не сериализуется.</summary>
    [YamlDotNet.Serialization.YamlIgnore]
    public string TypeTitle => NodeTypeNames.Russian(Type);

    [YamlDotNet.Serialization.YamlIgnore]
    public double X { get; set; }

    [YamlDotNet.Serialization.YamlIgnore]
    public double Y { get; set; }

    /// <summary>Позиция узла в формате graph.yaml: pos: [x, y].</summary>
    public double[] Pos
    {
        get => [X, Y];
        set
        {
            if (value is { Length: >= 2 })
            {
                X = value[0];
                Y = value[1];
            }
        }
    }
    private bool _enabled = true;
    private int _number;

    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; Changed(nameof(Enabled)); }
    }

    public Dictionary<string, object?> Params { get; set; } = [];

    /// <summary>Порядковый номер в цепочке шагов (с 1); в YAML не сериализуется.</summary>
    [YamlDotNet.Serialization.YamlIgnore]
    public int Number
    {
        get => _number;
        set { if (_number == value) return; _number = value; Changed(nameof(Number)); }
    }

    /// <summary>Тип и главный параметр для карточки шага: «Фильтр · *.txt».</summary>
    [YamlDotNet.Serialization.YamlIgnore]
    public string Summary
    {
        get
        {
            var main = Type switch
            {
                NodeType.FolderSource => Param("root") is { Length: > 0 } root ? root : "рабочая папка",
                NodeType.Filter => Param("pattern"),
                NodeType.Condition => Param("condition"),
                NodeType.NameRule => Param("mode", "replace") switch
                {
                    "template" => Param("template"),
                    "mapping" => Path.GetFileName(Param("mappingFile")),
                    "case" => "регистр",
                    "none" => string.Empty,
                    _ => Arrow(Param("find"), Param("replace")),
                },
                NodeType.ContentRule => Param("mode", "replace") == "delete" ? "удалить «" + Param("find") + "»" : Arrow(Param("find"), Param("replace")),
                _ => string.Empty,
            };
            return string.IsNullOrWhiteSpace(main) ? TypeTitle : $"{TypeTitle} · {main}";
        }
    }

    private static string Arrow(string find, string replace) => string.IsNullOrEmpty(find) ? string.Empty : $"{find} → {replace}";

    /// <summary>Параметры изменились — карточка шага перерисует описание.</summary>
    public void NotifyParamsChanged() => Changed(nameof(Summary));

    public string Param(string key, string fallback = "")
        => Params.TryGetValue(key, out var value) && value is not null ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? fallback : fallback;

    public bool ParamBool(string key, bool fallback = false)
        => Params.TryGetValue(key, out var value) && value is not null && bool.TryParse(Convert.ToString(value), out var result) ? result : fallback;
}

public sealed class GraphEdge
{
    public string From { get; set; } = string.Empty;
    public string FromPort { get; set; } = "out";
    public string To { get; set; } = string.Empty;
    public string ToPort { get; set; } = "in";
}
