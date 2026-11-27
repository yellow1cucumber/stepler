using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stepler.App.Services;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly IFileScanner _scanner;
    private readonly IGraphSerializer _serializer;
    private readonly IGraphExecutor _executor;
    private readonly IRegexPreviewService _regex;
    private readonly ITransactionService _transactions;
    private readonly IAgentBridge _agent;
    private readonly SettingsService _settings;
    private readonly IReadOnlyDictionary<string, IContentHandler> _handlers;

    private GraphModel _graph = CreateStarterGraph();
    private string _yamlText = string.Empty;
    private GraphNode? _selectedNode;
    private FilePlan? _selectedPlan;
    private string _status = "Готово";
    private string? _lastTransaction;
    private CancellationTokenSource? _planCts;
    private bool _bulkUpdatingFiles;
    private DispatcherTimer? _agentTimer;
    private LocalHelpServer? _helpServer;
    private bool _loaded;
    private readonly ObservableCollection<GraphNode> _nodes = [];

    private IReadOnlyList<string> ParsedGlobs => ExcludeGlobs.Split([';', ',', '\n'], StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.Trim())
        .Where(x => x.Length > 0)
        .ToList();

    public MainWindowViewModel(
        IFileScanner scanner,
        IGraphSerializer serializer,
        IGraphExecutor executor,
        IRegexPreviewService regex,
        ITransactionService transactions,
        IAgentBridge agent,
        SettingsService settings,
        IEnumerable<IContentHandler> handlers)
    {
        _scanner = scanner;
        _serializer = serializer;
        _executor = executor;
        _regex = regex;
        _transactions = transactions;
        _agent = agent;
        _settings = settings;
        _handlers = handlers.ToDictionary(h => h.GetType().Name, StringComparer.OrdinalIgnoreCase);
        _yamlText = serializer.ToYaml(_graph);
        SyncNodes();
        // Папка по умолчанию, если она есть на диске; иначе — последняя открытая.
        FolderPath = Directory.Exists(settings.DefaultFolder) ? settings.DefaultFolder : settings.LastFolder ?? string.Empty;
        ScanDepth = settings.ScanDepth;
        ExcludeGlobs = settings.ExcludeGlobs;
        AgentCheckIntervalSeconds = settings.AgentCheckIntervalSeconds;
        KeepTransactions = settings.KeepTransactions;
        AgentBaseUrl = settings.AgentBaseUrl;
        AgentUsername = settings.AgentUsername;
        AgentPassword = settings.AgentPassword;
        AgentModel = settings.AgentModel;
        FileTreeGroupByFolder = settings.FileTreeGroupByFolder;
        FileTreeShowFullPath = settings.FileTreeShowFullPath;
        FileTreeShowStatus = settings.FileTreeShowStatus;
        FileTreeShowEdits = settings.FileTreeShowEdits;
        FileTreeShowReason = settings.FileTreeShowReason;
        FileTreeExpandAll = settings.FileTreeExpandAll;
        _transactions.SetKeepTransactions(settings.KeepTransactions);
        ConfigureAgentConnection();
        Files.CollectionChanged += (_, _) =>
        {
            if (_bulkUpdatingFiles) return;
            NotifyPlanChanged();
            ApplyFileFilters();
        };
        RebuildFileSource();
        RebuildGraphView();
        RestoreLastTransaction();
        PreviewRegex();
        // «Системная» тема: Windows переключила светлую/тёмную — превью плиток схем тоже.
        if (Avalonia.Application.Current is { } app)
            app.ActualThemeVariantChanged += (_, _) => OnPropertyChanged(nameof(SchemeTiles));
        _loaded = true;
    }

    partial void OnFolderPathChanged(string value)
    {
        OnPropertyChanged(nameof(HasFolder));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(NodeRootHint));
        if (Files.Count > 0 || IsBusy) IsPlanStale = true;
        _transactions.UseRoot(value);
        RestoreLastTransaction();
    }

    private void RestoreLastTransaction()
        => _lastTransaction = _transactions.ListTransactions().FirstOrDefault();

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand)), NotifyCanExecuteChangedFor(nameof(BuildPlanCommand)), NotifyCanExecuteChangedFor(nameof(UndoCommand)), NotifyCanExecuteChangedFor(nameof(RedoCommand))]
    private string folderPath = string.Empty;
    [ObservableProperty] private int editorMode;
    [ObservableProperty] private string status = "Готово";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand)), NotifyCanExecuteChangedFor(nameof(BuildPlanCommand)), NotifyCanExecuteChangedFor(nameof(UndoCommand)), NotifyCanExecuteChangedFor(nameof(RedoCommand))]
    private bool isBusy;
    [ObservableProperty] private string pattern = @"old_";
    [ObservableProperty] private string sample = "old_report.txt";
    [ObservableProperty] private string replacement = "new_";
    [ObservableProperty] private bool regexIgnoreCase = true;
    [ObservableProperty] private bool regexMultiline;
    [ObservableProperty] private bool regexSingleline;
    [ObservableProperty] private string regexResult = string.Empty;
    [ObservableProperty] private string regexError = string.Empty;
    [ObservableProperty] private string agentInput = string.Empty;
    [ObservableProperty] private string agentReply = string.Empty;
    [ObservableProperty] private bool agentAvailable;
    [ObservableProperty] private string agentStatusText = "OpenCode: проверка…";
    [ObservableProperty] private int scanDepth = 64;
    [ObservableProperty] private string excludeGlobs = string.Empty;
    [ObservableProperty] private int agentCheckIntervalSeconds = 10;
    [ObservableProperty] private int keepTransactions = 10;
    [ObservableProperty] private string agentBaseUrl = "http://127.0.0.1:4096";
    [ObservableProperty] private string agentUsername = "opencode";
    [ObservableProperty] private string agentPassword = string.Empty;
    [ObservableProperty] private string fileSearch = string.Empty;
    [ObservableProperty] private string statusFilter = "all";
    [ObservableProperty] private string sortField = "path";
    [ObservableProperty] private string agentModel = "opencode/big-pickle";

    // Прогресс и отчёт показываются в нижней панели.
    [ObservableProperty] private double progressPercent;
    [ObservableProperty] private string progressText = "Ожидание";
    [ObservableProperty] private bool hasReport;
    [ObservableProperty] private string reportText = string.Empty;
    [ObservableProperty] private string helpUrl = string.Empty;

    // Настройки отображения дерева файлов (шестерня в заголовке дерева).
    [ObservableProperty] private bool fileTreeGroupByFolder = true;
    [ObservableProperty] private bool fileTreeShowFullPath;
    [ObservableProperty] private bool fileTreeShowStatus = true;
    [ObservableProperty] private bool fileTreeShowEdits = true;
    [ObservableProperty] private bool fileTreeShowReason = true;
    [ObservableProperty] private bool fileTreeExpandAll = true;

    // Экземпляры опций должны быть стабильными: ComboBox сравнивает SelectedItem по ссылке.
    // Пересоздание списка при каждом чтении заставляло выбор «прыгать» между узлами.
    private static readonly IReadOnlyList<UiOption> StatusFiltersList =
    [
        new("all", "Все"),
        new("changed", "Изменённые"),
        new("conflict", "Конфликты"),
        new("error", "Ошибки"),
    ];

    private static readonly IReadOnlyList<UiOption> SortFieldsList =
    [
        new("path", "По пути"),
        new("status", "По статусу"),
        new("edits", "По числу правок"),
    ];

    private static readonly IReadOnlyList<UiOption> NameModesList =
    [
        new("replace", "Замена"),
        new("mapping", "Таблица соответствий"),
        new("case", "Регистр"),
        new("template", "Шаблон"),
        new("none", "Без изменений"),
        new("lower", "Нижний регистр"),
        new("upper", "Верхний регистр"),
        new("title", "Заглавные слова"),
        new("snake", "snake_case"),
        new("kebab", "kebab-case"),
    ];

    private static readonly IReadOnlyList<UiOption> NoModesList = [];

    private static readonly IReadOnlyList<UiOption> ContentModesList =
    [
        new("replace", "Замена"),
        new("delete", "Удаление параграфа / строки"),
        new("none", "Без изменений"),
    ];

    private static readonly IReadOnlyList<UiOption> MappingModesList =
    [
        new("exact", "Точное совпадение"),
        new("contains", "Содержит подстроку"),
    ];

    private static readonly IReadOnlyList<UiOption> CaseVariantsList =
    [
        new("none", "Как есть"),
        new("lower", "нижний_регистр"),
        new("upper", "ВЕРХНИЙ_РЕГИСТР"),
        new("title", "Заглавные Слова"),
        new("snake", "через_подчёркивание"),
        new("kebab", "через-дефис"),
    ];

    private static readonly IReadOnlyList<UiOption> NodeTypesList = Enum.GetValues<NodeType>()
        .Select(t => new UiOption(t.ToString(), NodeTypeNames.Russian(t))).ToList();

    /// <summary>Бесплатные чат-модели OpenCode провайдера opencode. Обновляются кнопкой «Обновить список».</summary>
    private static readonly IReadOnlyList<UiOption> FreeModelsList =
    [
        new("opencode/big-pickle", "Big Pickle (бесплатная)"),
        new("opencode/mimo-v2.6-flash-free", "MiMo V2.6 Flash Free"),
        new("opencode/deepseek-v4.1-flash-free", "DeepSeek V4.1 Flash Free"),
        new("opencode/iceman-free", "Iceman Free"),
        new("opencode/beam-free", "Beam Free"),
        new("opencode/flint-40b-free", "Flint 40B Free"),
        new("opencode/nemotron-3.5-super-vl-free", "Nemotron 3.5 Super VL Free"),
        new("opencode/nemotron-3.5-lightning-free", "Nemotron 3.5 Lightning Free"),
        new("opencode/hy4-flash-free", "Hy4 Flash Free"),
        new("opencode/tidepool-alpha-free", "Tidepool Alpha Free"),
    ];

    public IReadOnlyList<UiOption> StatusFilters => StatusFiltersList;
    public IReadOnlyList<UiOption> SortFields => SortFieldsList;
    public ObservableCollection<UiOption> FreeModels { get; } = new(FreeModelsList);
    public ObservableCollection<AgentModelInfo> DiscoveredModels { get; } = [];

    public UiOption? SelectedAgentModel
    {
        get => FreeModels.FirstOrDefault(o => o.Value == AgentModel);
        set { if (value is not null) AgentModel = value.Value; }
    }

    public UiOption? SelectedStatusFilter
    {
        get => StatusFilters.FirstOrDefault(o => o.Value == StatusFilter);
        set { if (value is not null) StatusFilter = value.Value; }
    }

    public UiOption? SelectedSortField
    {
        get => SortFields.FirstOrDefault(o => o.Value == SortField);
        set { if (value is not null) SortField = value.Value; }
    }

    public ObservableCollection<GraphNode> Nodes => _nodes;
    public ObservableCollection<FilePlan> Files { get; } = [];
    public ObservableCollection<FilePlan> FilteredFiles { get; } = [];
    public ObservableCollection<string> AdditionalFolders { get; } = [];
    public string AdditionalFoldersText => AdditionalFolders.Count == 0
        ? "Доп. папки: — (можно перетащить в окно)"
        : "Доп. папки: " + string.Join("; ", AdditionalFolders);

    /// <summary>Добавляет папки/файлы, перетащенные в окно, в текущий набор источников.</summary>
    public void AddDroppedPaths(IEnumerable<string> paths)
    {
        var added = 0;
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) continue;
            var full = Path.GetFullPath(folder);
            if (string.Equals(full, FolderPath, StringComparison.OrdinalIgnoreCase) ||
                AdditionalFolders.Any(x => string.Equals(x, full, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (string.IsNullOrWhiteSpace(FolderPath)) FolderPath = full;
            else AdditionalFolders.Add(full);
            added++;
        }
        if (added == 0) return;
        OnPropertyChanged(nameof(AdditionalFoldersText));
        if (Files.Count > 0 || IsBusy) IsPlanStale = true;
        Status = $"Добавлено источников: {added}";
        _ = BuildPlanAsync();
    }

    [RelayCommand]
    private void ClearAdditionalFolders()
    {
        if (AdditionalFolders.Count == 0) return;
        AdditionalFolders.Clear();
        OnPropertyChanged(nameof(AdditionalFoldersText));
        if (Files.Count > 0 || IsBusy) IsPlanStale = true;
        _ = BuildPlanAsync();
    }
    public ObservableCollection<StructureNode> Structure { get; } = [];
    public ObservableCollection<NodeVm> NodeViewModels { get; } = [];
    public ObservableCollection<ConnectionVm> Connections { get; } = [];
    public PendingConnectionVm PendingConnection { get; } = new();

    public HierarchicalTreeDataGridSource<FileTreeRow>? FileSource { get; private set; }

    public GraphModel Graph
    {
        get => _graph;
        private set
        {
            if (!SetProperty(ref _graph, value)) return;
            SelectedNode = null;
            SyncNodes();
            RebuildGraphView();
            OnPropertyChanged(nameof(YamlText));
        }
    }

    public string YamlText
    {
        get => _yamlText;
        set
        {
            if (!SetProperty(ref _yamlText, value)) return;
            OnPropertyChanged(nameof(YamlCheckText));
            OnPropertyChanged(nameof(YamlIsValid));
        }
    }

    public GraphNode? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (!SetProperty(ref _selectedNode, value)) return;
            NotifyNodeFieldsChanged();
        }
    }

    /// <summary>Одно место обновления всех привязок, зависящих от типа узла и режима.</summary>
    private void NotifyNodeFieldsChanged()
    {
        OnPropertyChanged(nameof(NodeId));
        OnPropertyChanged(nameof(NodeName));
        OnPropertyChanged(nameof(NodeType));
        OnPropertyChanged(nameof(CaseModes));
        OnPropertyChanged(nameof(NodeFind));
        OnPropertyChanged(nameof(NodeReplace));
        OnPropertyChanged(nameof(NodeMode));
        OnPropertyChanged(nameof(NodeCase));
        OnPropertyChanged(nameof(NodeTemplate));
        OnPropertyChanged(nameof(NodeRoot));
        OnPropertyChanged(nameof(NodeRecursive));
        OnPropertyChanged(nameof(NodePattern));
        OnPropertyChanged(nameof(NodeCondition));
        OnPropertyChanged(nameof(NodeEnabled));
        OnPropertyChanged(nameof(NodeIsRegex));
        OnPropertyChanged(nameof(NodeIgnoreCase));
        OnPropertyChanged(nameof(NodeScope));
        OnPropertyChanged(nameof(NodeApplyToName));
        OnPropertyChanged(nameof(NodeApplyToExtension));
        OnPropertyChanged(nameof(NodeApplyToParent));
        OnPropertyChanged(nameof(NodeMappingFile));
        OnPropertyChanged(nameof(NodeMappingMode));
        OnPropertyChanged(nameof(SelectedNodeType));
        OnPropertyChanged(nameof(SelectedNodeMode));
        OnPropertyChanged(nameof(SelectedNodeCase));
        OnPropertyChanged(nameof(SelectedMappingMode));
        OnPropertyChanged(nameof(NodeTypeDescription));
        OnPropertyChanged(nameof(NodeModeDescription));
        OnPropertyChanged(nameof(HasMode));
        OnPropertyChanged(nameof(IsNameRule));
        OnPropertyChanged(nameof(IsContentRule));
        OnPropertyChanged(nameof(IsFolderSourceMode));
        OnPropertyChanged(nameof(IsFilterMode));
        OnPropertyChanged(nameof(IsConditionMode));
        OnPropertyChanged(nameof(IsPassiveNode));
        OnPropertyChanged(nameof(IsReplaceMode));
        OnPropertyChanged(nameof(IsReplaceTextMode));
        OnPropertyChanged(nameof(IsDeleteMode));
        OnPropertyChanged(nameof(IsMappingMode));
        OnPropertyChanged(nameof(IsCaseMode));
        OnPropertyChanged(nameof(IsTemplateMode));
        OnPropertyChanged(nameof(IsScopeMode));
        OnPropertyChanged(nameof(IsRegexOptionsMode));
        OnPropertyChanged(nameof(IsNameTargetMode));
        OnPropertyChanged(nameof(HasSelectedNode));
        OnPropertyChanged(nameof(StepPositionText));
        OnPropertyChanged(nameof(SelectedGraphNode));
    }

    public FilePlan? SelectedPlan
    {
        get => _selectedPlan;
        set
        {
            if (!SetProperty(ref _selectedPlan, value)) return;
            LoadStructure(value);
        }
    }

    public string StatusText => _status;
    public string PlanSummary => $"{Files.Count} файлов · {Files.Count(f => f.IsChanged)} изменений · " +
                                 $"{Files.Count(f => f.Status == PlanStatus.Conflict)} конфликтов · " +
                                 $"{Files.Count(f => f.Status == PlanStatus.Error)} ошибок";

    public string Description =>
        "Stepler переименовывает файлы и папки пачками и меняет текст внутри документов. " +
        "Сначала вы видите план «было → стало», и только после проверки нажимаете «Применить». " +
        "Любое применение можно отменить.";

    public IReadOnlyList<HelpSection> HelpSections =>
    [
        new("Шаг 1. Укажите папку",
            "Кнопка с путём вверху слева или «Выбрать папку» на стартовом экране. Можно перетащить папку в окно. " +
            "В меню той же кнопки — история папок. Папку по умолчанию задайте в «Настройки» → «Папки»."),
        new("Шаг 2. Создайте правило",
            "Режим «Шаги» в полосе слева → «Добавить шаг» → «Правило имени». Заполните «Найти» и «Заменить». " +
            "Пример внизу карточки сразу показывает, что станет с файлами. Порядок шагов меняется перетаскиванием.",
            "old_  →  new_"),
        new("Шаг 3. Проверьте план",
            "Кнопка «Предпросмотр» вверху. Снизу раскроется панель «Результат»: колонки «Было» и «Стало», статусы и структура документа."),
        new("Шаг 4. Примените",
            "Кнопка «Применить» вверху. До неё файлы не меняются. После работы откройте «Отчёт о работе» в панели «Результат»."),
        new("Все типы узлов",
            "• " + string.Join("\n• ", Enum.GetValues<NodeType>().Select(NodeTypeNames.Russian)) +
            "\nКаждый узел — один шаг цепочки; связь задаёт следующий шаг."),
        new("Режимы имени: замена и таблица",
            "• Замена — ищет «Найти» и ставит «Заменить»\n" +
            "• Таблица соответствий — пары из CSV/XLSX (точно или по подстроке)\n" +
            "• Без изменений — оставить имя как есть",
            "old_report.txt → new_report.txt"),
        new("Режимы имени: регистр",
            "• Регистр — выбираете вариант в поле «Регистр»\n" +
            "• Нижний, Верхний, Заглавные Слова\n" +
            "• snake_case, kebab-case — с разделителями"),
        new("Режимы имени: шаблон",
            "• Шаблон — собирает имя из меток\n" +
            "• {name} старое имя, {ext} расширение, {index} номер\n" +
            "• {date} дата, {parent} папка, {hash} хэш",
            "{name}_{index}{ext}"),
        new("Режимы содержимого",
            "• Замена — меняет текст в txt/docx/xlsx\n" +
            "• Удаление параграфа / строки — удаляет целиком абзац DOCX или строку текста\n" +
            "• Без изменений — содержимое не трогается",
            "mode: delete — найти «Удалить» и убрать весь абзац"),
        new("Статусы в таблице",
            "• Без изменений — файл не тронут\n" +
            "• Изменён — готов к применению\n" +
            "• Конфликт или Ошибка — применение заблокировано"),
        new("Regex",
            "Режим «Regex»: результат появляется сразу при вводе. «В правило» сохраняет шаблон в выбранный шаг."),
        new("Прогресс и отчёт",
            "Внизу окна — шкала с процентами и раскрывающийся отчёт: сколько файлов обработано, " +
            "сколько правок внесено и какая транзакция создана."),
        new("Откат",
            "«Отменить» вернёт последнюю пачку, «Повторить» — вернёт обратно. Работает после перезапуска."),
        new("Поля по типу узла",
            "Список режимов и поля зависят от типа узла: у источника — корень, у фильтра — шаблон, " +
            "у правил имени и содержимого — только параметры выбранного режима."),
        new("Полоса режимов",
            "Слева — «Шаги», «Граф», «Агент», «YAML» и «Regex»; внизу — «Настройки» и «Справка». " +
            "Панель «Результат» внизу окна раскрывается щелчком по заголовку, её высоту можно менять мышью. " +
            "Подписи в полосе отключаются в настройках."),
        new("Подключение агента",
            "Режим «Агент», панель «Подключение» справа, или «Настройки» → «Агент»: адрес, пользователь, пароль и модель. " +
            "Бесплатные модели помечены в списке. Агент только предлагает правила — применяете их вы."),
        new("Ограничения",
            "До 1000 файлов за запуск. PDF не поддерживается. Служебные папки пропускаются."),
    ];

    public int ThemeIndex
    {
        get => (int)_settings.Theme;
        set => SetTheme(((ThemeMode)value).ToString());
    }

    public ThemeMode Theme => _settings.Theme;
    public IEnumerable<ThemeMode> Themes => Enum.GetValues<ThemeMode>();
    public IReadOnlyList<UiOption> NodeTypes => NodeTypesList;

    /// <summary>Режимы зависят от типа узла: у фильтра и источника режима нет.</summary>
    public IReadOnlyList<UiOption> CaseModes => NodeType switch
    {
        NodeType.NameRule => NameModesList,
        NodeType.ContentRule => ContentModesList,
        _ => NoModesList,
    };

    public IReadOnlyList<UiOption> MappingModes => MappingModesList;

    /// <summary>Значения параметра «Регистр» для режима правила «Регистр».</summary>
    public IReadOnlyList<UiOption> CaseVariants => CaseVariantsList;

    public UiOption? SelectedNodeCase
    {
        get => CaseVariants.FirstOrDefault(o => o.Value == NodeCase);
        set { if (value is not null) NodeCase = value.Value; }
    }

    /// <summary>Что делает выбранный тип узла — показывается прямо под выпадающим списком.</summary>
    public string NodeTypeDescription => NodeType switch
    {
        NodeType.FolderSource => "Указывает, откуда брать файлы. Параметр root — путь папки, recursive — обходить вложенные папки.",
        NodeType.Filter => "Оставляет только подходящие файлы. Параметр pattern — шаблон имени, например *.txt.",
        NodeType.NameRule => "Меняет имя файла или папки. Что именно меняется — зависит от выбранного режима ниже.",
        NodeType.ContentRule => "Меняет содержимое файлов: заменяет текст или удаляет абзац/строку. Типы файлов задаёт поле «Область».",
        NodeType.Condition => "Пропускает файл дальше только при выполнении условия.",
        NodeType.Merge => "Объединяет результаты нескольких ветвей графа.",
        NodeType.Output => "Конечная точка графа: результат plan показывается в таблице «Было → Стало».",
        _ => "Выберите тип узла.",
    };

    /// <summary>Что делает выбранный режим правила — показывается прямо под выпадающим списком.</summary>
    public string NodeModeDescription => NodeMode switch
    {
        "replace" => "Заменяет «Найти» на «Заменить» в имени. Пример: old_report → new_report.",
        "mapping" => "Использует CSV/XLSX-таблицу: слева было, справа стало. Укажите файл в поле «Таблица».",
        "case" => "Меняет регистр и разделители имени. Выберите вариант в поле «Регистр» ниже.",
        "template" => "Собирает новое имя из шаблона. Доступные метки: {name}, {ext}, {index}, {date}, {parent}, {hash}.",
        "delete" => "Удаляет весь абзац DOCX или строку текста, если текст совпадает с шаблоном «Найти».",
        "none" => "Оставляет имя без изменений.",
        "lower" or "upper" or "title" or "snake" or "kebab" => "Применяет выбранное преобразование регистра к имени напрямую.",
        _ => "Выберите режим правила.",
    };

    public bool HasMode => NodeType is NodeType.NameRule or NodeType.ContentRule;
    public bool IsNameRule => NodeType == NodeType.NameRule;
    public bool IsContentRule => NodeType == NodeType.ContentRule;
    public bool IsFolderSourceMode => NodeType == NodeType.FolderSource;
    public bool IsFilterMode => NodeType == NodeType.Filter;
    public bool IsConditionMode => NodeType == NodeType.Condition;
    public bool IsPassiveNode => NodeType is NodeType.Merge or NodeType.Output;

    /// <summary>Показывать поле «Найти»: оно нужно только режимам замены и удаления.</summary>
    public bool IsReplaceMode => HasMode && NodeMode is "replace" or "delete";
    public bool IsReplaceTextMode => HasMode && NodeMode == "replace";
    public bool IsDeleteMode => HasMode && NodeMode == "delete";
    public bool IsMappingMode => IsNameRule && NodeMode == "mapping";
    public bool IsCaseMode => IsNameRule && NodeMode == "case";
    public bool IsTemplateMode => IsNameRule && NodeMode == "template";
    public bool IsScopeMode => IsContentRule && NodeMode is "replace" or "delete";
    public bool IsRegexOptionsMode => IsReplaceMode;
    public bool IsNameTargetMode => IsNameRule && NodeMode != "none";

    public UiOption? SelectedNodeType
    {
        get => NodeTypes.FirstOrDefault(o => o.Value == NodeType.ToString());
        set { if (value is not null && Enum.TryParse<NodeType>(value.Value, out var type)) NodeType = type; }
    }

    public UiOption? SelectedNodeMode
    {
        get => CaseModes.FirstOrDefault(o => o.Value == NodeMode);
        set { if (value is not null) NodeMode = value.Value; }
    }

    public UiOption? SelectedMappingMode
    {
        get => MappingModes.FirstOrDefault(o => o.Value == NodeMappingMode);
        set { if (value is not null) NodeMappingMode = value.Value; }
    }

    public string NodeId
    {
        get => SelectedNode?.Id ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Id = value; Refresh(); } }
    }

    public NodeType NodeType
    {
        get => SelectedNode?.Type ?? NodeType.NameRule;
        set
        {
            if (SelectedNode is not { } n) return;
            n.Type = value;
            if (value is NodeType.NameRule or NodeType.ContentRule)
            {
                var allowed = value == NodeType.ContentRule ? ContentModesList : NameModesList;
                if (!allowed.Any(o => o.Value == NodeMode))
                    n.Params["mode"] = "replace";
            }
            Refresh();
            NotifyNodeFieldsChanged();
        }
    }

    /// <summary>Имя узла, отображаемое в списке шагов и на графе.</summary>
    public string NodeName
    {
        get => SelectedNode?.Name ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Name = value; Refresh(); } }
    }

    /// <summary>Параметры, специфичные для типов узлов. Показываются только в подходящих секциях форм.</summary>
    public string NodeRoot
    {
        get => SelectedNode?.Param("root") ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Params["root"] = value; Refresh(); } }
    }

    public bool NodeRecursive
    {
        get => SelectedNode?.ParamBool("recursive", true) ?? true;
        set { if (SelectedNode is { } n) { n.Params["recursive"] = value; Refresh(); } }
    }

    public string NodePattern
    {
        get => SelectedNode?.Param("pattern") ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Params["pattern"] = value; Refresh(); } }
    }

    public string NodeCondition
    {
        get => SelectedNode?.Param("condition") ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Params["condition"] = value; Refresh(); } }
    }

    public bool NodeEnabled
    {
        get => SelectedNode?.Enabled ?? true;
        set { if (SelectedNode is { } n) { n.Enabled = value; Refresh(); } }
    }

    public string NodeFind
    {
        get => SelectedNode?.Param("find") ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Params["find"] = value; Refresh(); } }
    }

    public string NodeReplace
    {
        get => SelectedNode?.Param("replace") ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Params["replace"] = value; Refresh(); } }
    }

    public string NodeMode
    {
        get => SelectedNode?.Param("mode", "replace") ?? "replace";
        set
        {
            if (SelectedNode is not { } n) return;
            n.Params["mode"] = value;
            Refresh();
            NotifyNodeFieldsChanged();
        }
    }

    public string NodeCase
    {
        get => SelectedNode?.Param("case", "none") ?? "none";
        set { if (SelectedNode is { } n) { n.Params["case"] = value; Refresh(); OnPropertyChanged(nameof(SelectedNodeCase)); } }
    }

    public string NodeTemplate
    {
        get => SelectedNode?.Param("template", "{name}{ext}") ?? "{name}{ext}";
        set { if (SelectedNode is { } n) { n.Params["template"] = value; Refresh(); } }
    }

    public bool NodeIsRegex
    {
        get => SelectedNode?.ParamBool("regex") ?? false;
        set { if (SelectedNode is { } n) { n.Params["regex"] = value; Refresh(); } }
    }

    public bool NodeIgnoreCase
    {
        get => SelectedNode?.ParamBool("ignoreCase") ?? false;
        set { if (SelectedNode is { } n) { n.Params["ignoreCase"] = value; Refresh(); } }
    }

    public string NodeScope
    {
        get => string.Join(", ", SelectedNode?.Params.TryGetValue("scope", out var s) is true && s is IEnumerable<object?> list
            ? list.Select(x => Convert.ToString(x) ?? string.Empty)
            : (SelectedNode?.Param("scope") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries));
        set { if (SelectedNode is { } n) { n.Params["scope"] = value; Refresh(); } }
    }

    public bool NodeApplyToName
    {
        get => SelectedNode?.Params.GetValueOrDefault("applyToName") is not bool b || b;
        set { if (SelectedNode is { } n) { n.Params["applyToName"] = value; Refresh(); } }
    }

    public bool NodeApplyToExtension
    {
        get => SelectedNode?.Params.GetValueOrDefault("applyToExtension") is not bool b || b;
        set { if (SelectedNode is { } n) { n.Params["applyToExtension"] = value; Refresh(); } }
    }

    public bool NodeApplyToParent
    {
        get => SelectedNode?.Params.GetValueOrDefault("applyToParent") is bool b && b;
        set { if (SelectedNode is { } n) { n.Params["applyToParent"] = value; Refresh(); } }
    }

    public string NodeMappingFile
    {
        get => SelectedNode?.Param("mappingFile") ?? string.Empty;
        set { if (SelectedNode is { } n) { n.Params["mappingFile"] = value; Refresh(); } }
    }

    public string NodeMappingMode
    {
        get => SelectedNode?.Param("mappingMode", "exact") ?? "exact";
        set { if (SelectedNode is { } n) { n.Params["mappingMode"] = value; Refresh(); } }
    }

    /// <summary>
    /// Синхронизирует стабильную коллекцию ListBox с графом, не пересоздавая её.
    /// Пересоздание коллекции сбрасывало SelectedNode при каждом изменении параметра —
    /// из-за этого выбор узла прыгал и режимы «вылетали».
    /// </summary>
    private void SyncNodes()
    {
        if (Files.Count > 0 || IsBusy) IsPlanStale = true;
        var ids = _graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        for (var i = Nodes.Count - 1; i >= 0; i--)
            if (!ids.Contains(Nodes[i].Id))
                Nodes.RemoveAt(i);

        for (var i = 0; i < _graph.Nodes.Count; i++)
        {
            var node = _graph.Nodes[i];
            if (string.IsNullOrWhiteSpace(node.Name))
                node.Name = $"Узел №{i + 1}";
            node.Number = i + 1;
            if (i < Nodes.Count)
            {
                if (!ReferenceEquals(Nodes[i], node))
                    Nodes[i] = node;
            }
            else Nodes.Add(node);
        }
        OnPropertyChanged(nameof(StepPositionText));
    }

    private void Refresh()
    {
        SelectedNode?.NotifyParamsChanged();
        YamlText = _serializer.ToYaml(_graph);
        SyncNodes();
        RebuildGraphView();
    }

    private void RebuildGraphView()
    {
        NodeViewModels.Clear();
        Connections.Clear();
        var nodes = new Dictionary<string, NodeVm>(StringComparer.Ordinal);
        foreach (var node in _graph.Nodes)
        {
            var vm = new NodeVm(node, (model, x, y) =>
            {
                model.X = x;
                model.Y = y;
                YamlText = _serializer.ToYaml(_graph);
            });
            nodes[node.Id] = vm;
            NodeViewModels.Add(vm);
        }
        foreach (var vm in NodeViewModels)
        {
            vm.Inputs[0].IsConnected = false;
            vm.Outputs[0].IsConnected = false;
        }
        foreach (var edge in _graph.Edges)
        {
            if (!nodes.TryGetValue(edge.From, out var from) || !nodes.TryGetValue(edge.To, out var to)) continue;
            from.Outputs[0].IsConnected = true;
            to.Inputs[0].IsConnected = true;
            Connections.Add(new ConnectionVm(from.Outputs[0], to.Inputs[0]));
        }
        OnPropertyChanged(nameof(SelectedGraphNode));
    }

    partial void OnScanDepthChanged(int value)
    {
        _settings.ScanDepth = value;
        _settings.Save();
        RebuildPlanIfShown();
    }

    partial void OnExcludeGlobsChanged(string value)
    {
        _settings.ExcludeGlobs = value;
        _settings.Save();
        RebuildPlanIfShown();
    }

    public static readonly TimeSpan RescanDelay = TimeSpan.FromMilliseconds(400);
    private DispatcherTimer? _rescanTimer;

    private void RebuildPlanIfShown()
    {
        if (Files.Count > 0 || IsBusy) IsPlanStale = true;
        if (!_loaded || Files.Count == 0) return;
        // Пересчёт после паузы во вводе, а не на каждую букву «Исключить» или «Глубины».
        if (_rescanTimer is null)
        {
            _rescanTimer = new DispatcherTimer { Interval = RescanDelay };
            _rescanTimer.Tick += (_, _) =>
            {
                _rescanTimer.Stop();
                _ = BuildPlanAsync();
            };
        }
        _rescanTimer.Stop();
        _rescanTimer.Start();
    }

    partial void OnAgentCheckIntervalSecondsChanged(int value)
    {
        _settings.AgentCheckIntervalSeconds = value;
        _settings.Save();
        if (_agentTimer is not null)
        {
            var wasEnabled = _agentTimer.IsEnabled;
            _agentTimer.Stop();
            _agentTimer.Interval = TimeSpan.FromSeconds(Math.Max(1, value));
            if (wasEnabled) _agentTimer.Start();
        }
    }

    partial void OnKeepTransactionsChanged(int value)
    {
        if (value < 1)
        {
            KeepTransactions = 1;
            return;
        }
        _settings.KeepTransactions = value;
        _settings.Save();
        _transactions.SetKeepTransactions(value);
    }

    partial void OnAgentBaseUrlChanged(string value)
    {
        _settings.AgentBaseUrl = value;
        _settings.Save();
        ConfigureAgentConnection();
    }

    partial void OnAgentUsernameChanged(string value)
    {
        _settings.AgentUsername = value;
        _settings.Save();
        ConfigureAgentConnection();
    }

    partial void OnAgentPasswordChanged(string value)
    {
        _settings.AgentPassword = value;
        _settings.Save();
        ConfigureAgentConnection();
    }

    partial void OnAgentModelChanged(string value)
    {
        _settings.AgentModel = value;
        _settings.Save();
        ConfigureAgentConnection();
        OnPropertyChanged(nameof(SelectedAgentModel));
    }

    // Regex-предпросмотр пересчитывается автоматически при любом изменении ввода.
    partial void OnPatternChanged(string value) => PreviewRegex();
    partial void OnSampleChanged(string value) => PreviewRegex();
    partial void OnReplacementChanged(string value) => PreviewRegex();
    partial void OnRegexIgnoreCaseChanged(bool value) => PreviewRegex();
    partial void OnRegexMultilineChanged(bool value) => PreviewRegex();
    partial void OnRegexSinglelineChanged(bool value) => PreviewRegex();

    partial void OnFileSearchChanged(string value) => ApplyFileFilters();
    partial void OnStatusFilterChanged(string value)
    {
        OnPropertyChanged(nameof(SelectedStatusFilter));
        ApplyFileFilters();
    }

    partial void OnSortFieldChanged(string value)
    {
        OnPropertyChanged(nameof(SelectedSortField));
        ApplyFileFilters();
    }

    private void ApplyFileFilters()
    {
        var search = FileSearch.Trim();
        var filtered = Files.Where(p =>
        {
            if (StatusFilter == "changed" && !p.IsChanged) return false;
            if (StatusFilter == "conflict" && p.Status != PlanStatus.Conflict) return false;
            if (StatusFilter == "error" && p.Status != PlanStatus.Error) return false;
            return search.Length == 0 ||
                   p.PathBefore.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                   p.PathAfter.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                   p.MessageText.Contains(search, StringComparison.OrdinalIgnoreCase);
        });

        filtered = SortField switch
        {
            "status" or "статус" => filtered.OrderBy(p => p.StatusText, StringComparer.OrdinalIgnoreCase),
            "edits" or "правок" => filtered.OrderByDescending(p => p.EditCount),
            _ => filtered.OrderBy(p => p.PathBefore, StringComparer.OrdinalIgnoreCase),
        };

        FilteredFiles.Clear();
        foreach (var plan in filtered) FilteredFiles.Add(plan);
        RebuildFileSource();
    }

    private void RebuildFileSource()
    {
        var roots = new ObservableCollection<FileTreeRow>();
        var folders = new Dictionary<string, FileTreeRow>(StringComparer.OrdinalIgnoreCase);
        var basePath = TransactionRoot();

        foreach (var plan in FilteredFiles)
        {
            FileTreeRow? parentRow = null;
            if (FileTreeGroupByFolder)
            {
                var directory = Path.GetDirectoryName(plan.PathBefore) ?? string.Empty;
                var chain = new List<string>();
                var current = directory;
                while (!string.IsNullOrWhiteSpace(current) &&
                       !string.Equals(current.TrimEnd(Path.DirectorySeparatorChar), basePath.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                {
                    chain.Add(current);
                    var parent = Path.GetDirectoryName(current.TrimEnd(Path.DirectorySeparatorChar));
                    if (string.IsNullOrWhiteSpace(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                        break;
                    current = parent;
                }
                chain.Reverse();

                foreach (var folder in chain)
                {
                    if (!folders.TryGetValue(folder, out var row))
                    {
                        var label = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar));
                        row = new FileTreeRow
                        {
                            Name = string.IsNullOrWhiteSpace(label) ? folder : label,
                            IsFolder = true,
                        };
                        folders[folder] = row;
                        (parentRow?.Children ?? roots).Add(row);
                    }
                    parentRow = row;
                }
            }

            (parentRow?.Children ?? roots).Add(new FileTreeRow
            {
                Name = Path.GetFileName(plan.PathBefore),
                Plan = plan,
            });
        }

        var source = new HierarchicalTreeDataGridSource<FileTreeRow>(roots);
        source.Columns.Add(new HierarchicalExpanderColumn<FileTreeRow>(
            new TextColumn<FileTreeRow, string>("Было", x => FileTreeBeforeDisplay(x)),
            x => x.Children,
            x => x.HasChildren,
            x => x.IsExpanded));
        source.Columns.Add(new TextColumn<FileTreeRow, string>("Стало", x => FileTreeAfterDisplay(x)));
        if (FileTreeShowStatus) source.Columns.Add(new TextColumn<FileTreeRow, string>("Статус", x => x.StatusText));
        if (FileTreeShowEdits) source.Columns.Add(new TextColumn<FileTreeRow, string>("Правок", x => x.EditCountText));
        if (FileTreeShowReason) source.Columns.Add(new TextColumn<FileTreeRow, string>("Причина", x => x.MessageText));
        if (FileTreeExpandAll) source.ExpandAll();

        var selection = source.RowSelection!;
        selection.SingleSelect = true;
        selection.SelectionChanged += (_, _) => SelectedPlan = (selection.SelectedItem as FileTreeRow)?.Plan;
        FileSource = source;
        OnPropertyChanged(nameof(FileSource));
    }

    /// <summary>Значение колонки «Было» с учётом настройки полного пути.</summary>
    public string FileTreeBeforeDisplay(FileTreeRow row)
        => row.IsFolder || !FileTreeShowFullPath ? row.Name : row.PathBefore;

    /// <summary>Значение колонки «Стало» с учётом настройки полного пути.</summary>
    public string FileTreeAfterDisplay(FileTreeRow row)
        => row.IsFolder || string.IsNullOrEmpty(row.PathAfter)
            ? string.Empty
            : FileTreeShowFullPath ? row.PathAfter : Path.GetFileName(row.PathAfter);

    [RelayCommand]
    private void SetEditorMode(object? parameter)
    {
        if (!int.TryParse(parameter?.ToString(), out var mode)) return;
        EditorMode = mode;
    }

    [RelayCommand]
    private void AddNode(string typeName)
    {
        if (!Enum.TryParse<NodeType>(typeName, out var type))
            return;
        var number = _graph.Nodes.Count + 1;
        var node = new GraphNode
        {
            Id = $"n{number}",
            Name = $"Узел №{number}",
            Type = type,
            X = 40 + _graph.Nodes.Count * 40,
            Y = 40 + _graph.Nodes.Count * 20,
            Params = type switch
            {
                NodeType.FolderSource => new Dictionary<string, object?> { ["root"] = FolderPath, ["recursive"] = true },
                NodeType.Filter => new Dictionary<string, object?> { ["pattern"] = "*" },
                NodeType.ContentRule => new Dictionary<string, object?> { ["find"] = "old", ["replace"] = "new", ["scope"] = "txt,docx,xlsx" },
                _ => new Dictionary<string, object?> { ["find"] = "old_", ["replace"] = "new_" },
            },
        };
        _graph.Nodes.Add(node);
        SelectedNode = node;
        Refresh();
        Status = $"Добавлен узел: {NodeTypeNames.Russian(type)}";
    }

    [RelayCommand]
    private void ConnectionStarted(object? parameter)
    {
        if (parameter is not ConnectorVm source) return;
        PendingConnection.Source = source;
        PendingConnection.Target = null;
        PendingConnection.IsVisible = true;
    }

    [RelayCommand]
    private void ConnectionCompleted((object Source, object? Target) parameter)
    {
        var source = parameter.Source as ConnectorVm;
        var target = parameter.Target as ConnectorVm;
        if (source is null || target is null || source.OwnerId == target.OwnerId)
            return;
        if (_graph.Edges.Any(e => e.From == source.OwnerId && e.To == target.OwnerId))
            return;
        _graph.Edges.Add(new GraphEdge { From = source.OwnerId, To = target.OwnerId });
        source.IsConnected = true;
        target.IsConnected = true;
        PendingConnection.Target = target;
        PendingConnection.IsVisible = false;
        YamlText = _serializer.ToYaml(_graph);
        RebuildGraphView();
        Status = $"Связь добавлена: {source.OwnerId} → {target.OwnerId}";
    }

    [RelayCommand]
    private void RemoveConnection(object? parameter)
    {
        if (parameter is not ConnectionVm connection) return;
        _graph.Edges.RemoveAll(e => e.From == connection.Source.OwnerId && e.To == connection.Target.OwnerId);
        YamlText = _serializer.ToYaml(_graph);
        RebuildGraphView();
        Status = $"Связь удалена: {connection.Source.OwnerId} → {connection.Target.OwnerId}";
    }

    [RelayCommand]
    private void RemoveNode()
    {
        if (SelectedNode is null) return;
        _graph.Nodes.Remove(SelectedNode);
        _graph.Edges.RemoveAll(e => e.From == SelectedNode.Id || e.To == SelectedNode.Id);
        SelectedNode = null;
        Refresh();
    }

    /// <summary>
    /// Переставляет узел мышью: вызывается из ListBox после drop. Параметр after показывает,
    /// что узел отпущен в нижней половине строки-приёмника.
    /// </summary>
    public void ReorderNode(GraphNode source, GraphNode target, bool after)
    {
        if (ReferenceEquals(source, target)) return;
        var from = _graph.Nodes.IndexOf(source);
        if (from < 0) return;

        _graph.Nodes.RemoveAt(from);
        var to = _graph.Nodes.IndexOf(target);
        if (to < 0)
        {
            _graph.Nodes.Insert(from, source);
            return;
        }

        _graph.Nodes.Insert(after ? to + 1 : to, source);
        SelectedNode = source;
        Refresh();
        Status = $"Узел «{source.DisplayName}» перемещён";
    }

    [RelayCommand]
    private void ApplyYaml()
    {
        var issues = _serializer.Validate(YamlText);
        if (issues.Any(i => i.IsError))
        {
            Status = string.Join(" | ", issues.Select(i => i.Message));
            return;
        }
        Graph = _serializer.ParseYaml(YamlText);
        SelectedNode = null;
        RebuildGraphView();
        Status = "YAML применён к графу";
    }

    /// <summary>Автоматическая проверка OpenCode при открытии окна и каждые 10 секунд.</summary>
    public void StartAgentMonitoring()
    {
        if (_agentTimer is not null) return;
        _agentTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Math.Max(1, AgentCheckIntervalSeconds)),
        };
        _agentTimer.Tick += (_, _) => _ = RefreshAgentStatusAsync();
        _agentTimer.Start();
        _ = RefreshAgentStatusAsync();
    }

    public void StopAgentMonitoring()
    {
        _agentTimer?.Stop();
        _agentTimer = null;
    }

    /// <summary>Повторно применяет учётные данные после запуска локального сервиса OpenCode.</summary>
    public void ConfigureAgentConnection()
        => _agent.ConfigureConnection(AgentBaseUrl, AgentUsername, AgentPassword, AgentModel);

    [RelayCommand]
    public void SaveSettings()
    {
        _settings.ScanDepth = ScanDepth;
        _settings.ExcludeGlobs = ExcludeGlobs;
        _settings.AgentCheckIntervalSeconds = AgentCheckIntervalSeconds;
        _settings.KeepTransactions = KeepTransactions;
        _settings.AgentBaseUrl = AgentBaseUrl;
        _settings.AgentUsername = AgentUsername;
        _settings.AgentPassword = AgentPassword;
        _settings.AgentModel = AgentModel;
        _settings.FileTreeGroupByFolder = FileTreeGroupByFolder;
        _settings.FileTreeShowFullPath = FileTreeShowFullPath;
        _settings.FileTreeShowStatus = FileTreeShowStatus;
        _settings.FileTreeShowEdits = FileTreeShowEdits;
        _settings.FileTreeShowReason = FileTreeShowReason;
        _settings.FileTreeExpandAll = FileTreeExpandAll;
        _settings.Save();
        _transactions.SetKeepTransactions(KeepTransactions);
        ConfigureAgentConnection();
        Status = "Настройки сохранены";
    }

    [RelayCommand]
    private void ApplyFileTreeSettings()
    {
        _settings.FileTreeGroupByFolder = FileTreeGroupByFolder;
        _settings.FileTreeShowFullPath = FileTreeShowFullPath;
        _settings.FileTreeShowStatus = FileTreeShowStatus;
        _settings.FileTreeShowEdits = FileTreeShowEdits;
        _settings.FileTreeShowReason = FileTreeShowReason;
        _settings.FileTreeExpandAll = FileTreeExpandAll;
        _settings.Save();
        RebuildFileSource();
        Status = "Настройки отображения дерева применены";
    }

    [RelayCommand]
    private async Task RefreshAgentModelsAsync()
    {
        var models = await _agent.GetModelsAsync();
        DiscoveredModels.Clear();
        foreach (var model in models)
        {
            DiscoveredModels.Add(model);
            if (model.IsFree && FreeModels.All(o => o.Value != model.Value))
                FreeModels.Add(new UiOption(model.Value, model.Title + " (бесплатная)"));
        }
        OnPropertyChanged(nameof(SelectedAgentModel));
        Status = models.Count == 0
            ? "Сервис не вернул модели — доступен встроенный список бесплатных моделей"
            : $"Получено моделей: {models.Count} (бесплатных: {models.Count(m => m.IsFree)})";
    }

    [RelayCommand]
    private void SelectAgentModel(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) AgentModel = value;
    }

    [RelayCommand]
    private void OpenWebHelp() => StartHelpServer();

    /// <summary>Поднимает локальный сервер справки. Вызывается при открытии режима «Справка».</summary>
    public void StartHelpServer()
    {
        if (_helpServer is null)
        {
            _helpServer = new LocalHelpServer();
            _helpServer.Start();
        }
        HelpUrl = _helpServer.Url;
    }

    public void StopHelpServer()
    {
        _helpServer?.Dispose();
        _helpServer = null;
    }

    [RelayCommand]
    public async Task RefreshAgentStatusAsync()
    {
        AgentStatusText = "OpenCode: проверка…";
        var available = false;
        try
        {
            available = await _agent.IsAvailableAsync();
        }
        catch (Exception)
        {
            available = false;
        }
        AgentAvailable = available;
        AgentStatusText = available
            ? "OpenCode: подключён"
            : "OpenCode: не найден — автономный режим";
    }

    [RelayCommand]
    private async Task SendToAgentAsync()
    {
        if (string.IsNullOrWhiteSpace(AgentInput)) return;
        LastAgentRequest = AgentInput;
        AgentInput = string.Empty;
        IsBusy = true;
        try
        {
            AgentReply = (await _agent.Prompt(LastAgentRequest)).Text;
        }
        catch (Exception ex)
        {
            AgentReply = $"Ошибка обращения к агенту: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ApplyAgentSuggestion()
    {
        if (string.IsNullOrWhiteSpace(AgentReply)) return;
        var yaml = ExtractYaml(AgentReply);
        if (yaml is null)
        {
            Status = "В ответе агента нет блока ```yaml";
            return;
        }
        try
        {
            _agent.AcceptGraphSuggestion(yaml).GetAwaiter().GetResult();
            YamlText = yaml;
            ApplyYaml();
            Status = "Предложение агента принято пользователем";
        }
        catch (InvalidOperationException ex)
        {
            Status = ex.Message;
        }
    }

    [RelayCommand]
    private void PreviewRegex()
    {
        var flags = new RegexFlags
        {
            IgnoreCase = RegexIgnoreCase,
            Multiline = RegexMultiline,
            Singleline = RegexSingleline,
        };
        var result = _regex.Preview(Pattern, flags, Sample, Replacement);
        RegexError = result.Error ?? string.Empty;
        RegexResult = result.Success
            ? $"{Plural(result.Matches.Count, "совпадение", "совпадения", "совпадений")}\n{result.Replaced}\n\n" + string.Join("\n", result.Explanation)
            : string.Empty;
    }

    [RelayCommand]
    private void SaveRegexToRule()
    {
        if (SelectedNode is null) return;
        if (!string.IsNullOrWhiteSpace(RegexError))
        {
            Status = "Опасный или неверный паттерн не сохранён";
            return;
        }
        SelectedNode.Params["find"] = Pattern;
        SelectedNode.Params["replace"] = Replacement;
        SelectedNode.Params["regex"] = true;
        SelectedNode.Params["ignoreCase"] = RegexIgnoreCase;
        Refresh();
        Status = "Паттерн сохранён в выбранный узел";
    }

    [RelayCommand]
    private void SetMappingFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        NodeMappingFile = path;
        Status = $"Таблица соответствий: {path}";
    }

    [RelayCommand]
    private void UseSampleFromSelection()
    {
        if (SelectedPlan is not null)
            Sample = Path.GetFileName(SelectedPlan.PathBefore);
        else if (SelectedNode is not null)
            Sample = SelectedNode.Param("find");
    }

    private void StartProgress(string text)
    {
        ProgressPercent = 0;
        ProgressText = text;
        Status = text;
    }

    private void ReportProgress(int done, int total, string current)
    {
        ProgressPercent = total <= 0 ? 100 : Math.Clamp(100.0 * done / total, 0, 100);
        ProgressText = $"{current} · {done}/{total}";
        Status = ProgressText;
    }

    private void FinishProgress(string title, string details)
    {
        ProgressPercent = 100;
        ProgressText = "Готово";
        HasReport = true;
        ReportText = $"{DateTime.Now:HH:mm:ss} · {title}\n{details}";
        Status = title;
    }

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private async Task BuildPlanAsync()
    {
        if (_applying) return; // пока «Применить» пишет файлы, пересчёт начнётся после него
        _planCts?.Cancel();
        var cts = _planCts = new CancellationTokenSource();
        IsBusy = true;
        IsPlanStale = false; // правки во время расчёта снова поднимут флаг
        StartProgress("Построение плана…");
        try
        {
            var roots = new List<string>();
            if (!string.IsNullOrWhiteSpace(FolderPath)) roots.Add(FolderPath);
            roots.AddRange(AdditionalFolders.Where(d => !string.IsNullOrWhiteSpace(d)));
            var token = cts.Token;
            var depth = ScanDepth;
            var globs = ParsedGlobs;
            var files = await Task.Run(() => roots.SelectMany(r => _scanner.Scan(
                r, ct: token, maxDepth: depth, excludeGlobs: globs))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(), token);
            ProgressPercent = 40;
            ProgressText = $"Найдено файлов: {files.Count}. Расчёт плана…";
            var plans = await Task.Run(() => _executor.Execute(Graph, files, token), token);
            _bulkUpdatingFiles = true;
            try
            {
                Files.Clear();
                foreach (var plan in plans) Files.Add(plan);
            }
            finally
            {
                _bulkUpdatingFiles = false;
            }
            if (_settings.AutoOpenResults) IsResultOpen = true;
            NotifyPlanChanged();
            ApplyFileFilters();
            SelectedPlan = null;
            _settings.LastFolder = FolderPath;
            _settings.Save();
            FinishProgress("Предпросмотр готов — диск не изменён", PlanSummary);
        }
        catch (OperationCanceledException)
        {
            // Отменённый запуск, вытесненный новым, не трогает прогресс и IsBusy: ими владеет новый.
            if (!ReferenceEquals(_planCts, cts)) return;
            IsPlanStale = true;
            ProgressText = "Отменено";
            Status = "Пересчёт отменён";
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(_planCts, cts)) return;
            IsPlanStale = true;
            FinishProgress("Ошибка построения плана", ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_planCts, cts)) IsBusy = false;
        }
    }

    private string TransactionRoot()
    {
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(FolderPath)) roots.Add(FolderPath);
        roots.AddRange(AdditionalFolders.Where(d => !string.IsNullOrWhiteSpace(d)));
        if (roots.Count <= 1) return FolderPath;
        var parts = roots.Select(r => r.TrimEnd(Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar)).ToList();
        var common = new List<string>();
        for (var i = 0; i < parts[0].Length; i++)
        {
            if (!parts.All(p => p.Length > i && string.Equals(p[i], parts[0][i], StringComparison.OrdinalIgnoreCase)))
                break;
            common.Add(parts[0][i]);
        }
        return string.Join(Path.DirectorySeparatorChar, common);
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (!CanApply)
        {
            Status = IsPlanStale ? "Шаги или папка изменились — сначала обновите предпросмотр" : "Сначала постройте предпросмотр";
            return;
        }
        var blocked = Files.Count(f => f.Status is PlanStatus.Conflict or PlanStatus.Error);
        if (blocked > 0)
        {
            Status = $"Применение заблокировано: {blocked} файлов с конфликтами/ошибками";
            return;
        }
        if (!Files.Any(f => f.IsChanged))
        {
            Status = "Нет изменений для применения";
            return;
        }

        IsBusy = true;
        var changed = Files.Count(f => f.IsChanged);
        var edits = Files.Sum(f => f.EditCount);
        var renamed = Files.Count(f => !string.Equals(f.PathBefore, f.PathAfter, StringComparison.OrdinalIgnoreCase));
        StartProgress("Применение…");
        try
        {
            var progress = new Progress<ApplyProgress>(p => ReportProgress(p.Done, p.Total, p.Current));
            _lastTransaction = _transactions.Begin(Files.ToList(), TransactionRoot());
            _applying = true;
            try { await Task.Run(() => _transactions.Apply(_lastTransaction, progress), CancellationToken.None); }
            finally { _applying = false; }
            var report = $"Транзакция: {_lastTransaction}\n" +
                         $"Изменено файлов: {changed} (переименовано {renamed})\n" +
                         $"Правок содержимого: {edits}\n" +
                         $"Бэкапы: .stepler/backups/{_lastTransaction}";
            FinishProgress("Применено", report);
            await BuildPlanAsync();
            ReportText = $"{DateTime.Now:HH:mm:ss} · Применено\n{report}";
        }
        catch (Exception ex)
        {
            FinishProgress("Ошибка применения", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool _applying;

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private void Undo()
    {
        if (_lastTransaction is null)
        {
            Status = "Нет транзакции для отмены";
            return;
        }
        StartProgress("Отмена…");
        try
        {
            _transactions.Undo(_lastTransaction);
            IsPlanStale = true; // файлы на диске уже другие
            FinishProgress("Отмена выполнена", $"Транзакция: {_lastTransaction}\nФайлы восстановлены из бэкапа «до».");
            _ = BuildPlanAsync();
        }
        catch (Exception ex) { FinishProgress("Ошибка отмены", ex.Message); }
    }

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private void Redo()
    {
        if (_lastTransaction is null)
        {
            Status = "Нет транзакции для повтора";
            return;
        }
        StartProgress("Повтор…");
        try
        {
            _transactions.Redo(_lastTransaction);
            IsPlanStale = true; // файлы на диске уже другие
            FinishProgress("Повтор выполнен", $"Транзакция: {_lastTransaction}\nСостояние восстановлено из бэкапа «после».");
            _ = BuildPlanAsync();
        }
        catch (Exception ex) { FinishProgress("Ошибка повтора", ex.Message); }
    }

    [RelayCommand]
    private void SetTheme(string theme)
    {
        if (Enum.TryParse<ThemeMode>(theme, out var mode))
        {
            _settings.SetTheme(mode);
            OnPropertyChanged(nameof(Theme));
            OnPropertyChanged(nameof(ThemeIndex));
            OnPropertyChanged(nameof(SchemeTiles));
            Status = $"Тема: {mode switch { ThemeMode.System => "системная", ThemeMode.Light => "светлая", ThemeMode.Dark => "тёмная", _ => mode.ToString() }}";
        }
    }

    public void SaveGraph(string path)
    {
        try
        {
            File.WriteAllText(path, _serializer.ToYaml(_graph), Encoding.UTF8);
            Status = $"Граф сохранён: {path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Не удалось сохранить граф: {ex.Message}";
        }
    }

    public void OpenGraph(string path)
    {
        string yaml;
        try
        {
            yaml = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Не удалось открыть граф: {ex.Message}";
            return;
        }
        var issues = _serializer.Validate(yaml);
        if (issues.Any(i => i.IsError))
        {
            Status = string.Join(" | ", issues.Select(i => i.Message));
            return;
        }
        Graph = _serializer.ParseYaml(yaml);
        YamlText = yaml;
        RebuildGraphView();
        Status = $"Граф загружен: {path}";
    }

    private void LoadStructure(FilePlan? plan)
    {
        Structure.Clear();
        if (plan is null || !File.Exists(plan.PathBefore)) return;
        var handler = _handlers.Values.FirstOrDefault(h => h.CanHandle(Path.GetExtension(plan.PathBefore)));
        if (handler is null) return;
        try
        {
            var doc = handler.Parse(plan.PathBefore, CancellationToken.None);
            var byPath = plan.Edits.ToDictionary(e => e.NodePath, StringComparer.Ordinal);
            foreach (var root in doc.Roots) Structure.Add(Mark(root, byPath));
        }
        catch (Exception ex)
        {
            Status = $"Не удалось построить дерево документа: {ex.Message}";
        }
    }

    private static StructureNode Mark(StructureNode node, IReadOnlyDictionary<string, ContentEdit> edits)
    {
        if (edits.TryGetValue(node.Path, out var edit))
        {
            node.NewValue = edit.NewValue;
            node.Display = $"{node.OldValue} → {edit.NewValue}";
        }
        foreach (var child in node.Children) Mark(child, edits);
        return node;
    }

    private static GraphModel CreateStarterGraph() => new()
    {
        Version = 1,
        Nodes =
        [
            new GraphNode { Id = "n1", Name = "Узел №1", Type = NodeType.FolderSource, X = 40, Y = 80,
                Params = new Dictionary<string, object?> { ["root"] = "", ["recursive"] = true } },
            new GraphNode { Id = "n2", Name = "Узел №2", Type = NodeType.NameRule, X = 300, Y = 80,
                Params = new Dictionary<string, object?> { ["find"] = "old_", ["replace"] = "new_" } },
            new GraphNode { Id = "n3", Name = "Узел №3", Type = NodeType.ContentRule, X = 560, Y = 80,
                Params = new Dictionary<string, object?> { ["find"] = "old_", ["replace"] = "new_", ["scope"] = "txt,docx,xlsx" } },
            new GraphNode { Id = "n4", Name = "Узел №4", Type = NodeType.Output, X = 820, Y = 80, Params = [] },
        ],
        Edges =
        [
            new GraphEdge { From = "n1", To = "n2" },
            new GraphEdge { From = "n2", To = "n3" },
            new GraphEdge { From = "n3", To = "n4" },
        ],
    };

    private static string? ExtractYaml(string text)
    {
        var start = text.IndexOf("```yaml", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start = text.IndexOf('\n', start) + 1;
        var end = text.IndexOf("```", start, StringComparison.Ordinal);
        return end > start ? text[start..end].Trim() : null;
    }
}
