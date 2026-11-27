# Редизайн интерфейса Stepler — план реализации

> **Для исполнителя-агента:** обязательный навык — superpowers:subagent-driven-development (рекомендуется) или superpowers:executing-plans. Шаги отмечаются чекбоксами (`- [ ]`).

**Цель:** заменить раскладку Dock на фиксированный каркас (верхняя панель, полоса режимов, центр, выдвижной результат) и пересобрать все экраны по макету Penpot с 7 цветовыми схемами, плотностью и масштабом в настройках.

**Архитектура:** `MainWindowViewModel` и сервисы Core остаются; добавляются свойства вида и защита «Применить». Цвета и размеры живут в подменяемых `ResourceDictionary` (схема × тема, плотность), все кисти берутся через `DynamicResource`. Центр окна — `ContentControl`, выбирающий закешированный вид по `EditorMode`.

**Стек:** .NET 10, Avalonia 11.3.12 + FluentTheme, Inter, CommunityToolkit.Mvvm, Nodify.Avalonia 1.0.2, TreeDataGrid, AvaloniaEdit, xUnit + Avalonia.Headless.

**Спецификация:** `docs/superpowers/specs/2026-11-27-ui-redesign-design.md` — читать вместе с планом. Макеты: Penpot, файл «STEPLER», доски `00`, `00b`, `01`–`12`.

## Глобальные ограничения

- Avalonia 11.3 + FluentTheme, шрифт Inter (`WithInterFont` уже подключён), CommunityToolkit.Mvvm.
- `MainWindowViewModel` и сервисы Core остаются: новые свойства добавляются, существующие команды переиспользуются.
- Nodify, TreeDataGrid и AvaloniaEdit остаются. Dock.Avalonia (3 пакета) удаляется.
- Интерфейс только на русском.
- Все текущие тесты остаются зелёными; тесты раскладки Dock заменяются тестами каркаса.
- Ни одна подпись и ни одно поле не обрезается при ширине окна от 1280 px.
- Формат `graph.yaml` и логика обработки файлов не меняются.
- `dotnet build` без предупреждений.
- Проект не под git: шаг «Commit» = собрать и прогнать тесты; коммитить только по просьбе пользователя.

## Что проверить на ревью

1. **Смена схемы при открытом окне.** Ожидание: ни один элемент не остаётся в старых цветах. Тест в задаче 1 обходит визуальное дерево и ищет кисти со старыми значениями; плюс grep по `StaticResource` для кистей в задаче 11.
2. **«Применить» по устаревшему плану.** После предпросмотра пользователь меняет шаг или папку. Ожидание: «Применить» неактивна до нового предпросмотра (задача 3).
3. **Двойной «Предпросмотр».** Второй запуск отменяет первый, и `finally` первого снимает `IsBusy`, пока второй ещё идёт. Ожидание: `IsBusy` остаётся `true` до конца последнего запуска (задача 3).
4. **Нажатие на узел графа без предварительного движения** (тач, перо, первый клик после фокуса окна). Ожидание: нет `NullReferenceException`, узел тянется (задача 6).
5. **Битые значения в settings.json** (`"ColorScheme": "Розовая"`, `"UiScale": 3`, `"ResultPanelHeight": -5`, `RecentFolders` с 12 путями или несуществующими папками). Ожидание: значения по умолчанию, до 5 папок, без исключений (задача 1).

---

## Карта файлов

| Файл | Роль |
|---|---|
| `src/Stepler.App/Themes/Schemes/{Graphite,Cobalt,Ocean,Mint,Indigo,Plum,Terracotta}.axaml` | Новые. 20 токенов × Light/Dark |
| `src/Stepler.App/Themes/Density.{Compact,Normal,Comfortable}.axaml` | Новые. Размеры |
| `src/Stepler.App/Themes/Controls.axaml` | Новый. Стили: кнопки, поля, карточки, чипы, сегменты, плитки схем |
| `src/Stepler.App/Themes/Icons.axaml` | Новый. `StreamGeometry` иконок из `scratchpad/penpot/lib.js` |
| `src/Stepler.App/Services/AppearanceService.cs` | Новый. Подменяет словари и масштаб |
| `src/Stepler.App/App.axaml(.cs)` | Убрать старые ключи и Dock, подключить словари |
| `src/Stepler.App/Views/MainWindow.axaml(.cs)` | Каркас вместо Dock |
| `src/Stepler.App/Views/Shell/{TopBar,ActivityRail,ResultDrawer,EmptyState}.axaml` | Новые части каркаса |
| `src/Stepler.App/Views/{Forms,Graph,Agent,Yaml,Regex,Settings,Help,FileTree,Structure}View.axaml` | Пересборка по макету |
| `src/Stepler.Core/Services/SettingsService.cs` | Новые поля, удалить `PanelLayout`/`PanelSizes` |
| `src/Stepler.App/ViewModels/MainWindowViewModel.cs` | Свойства вида, `CanApply`/`CanPreview`, устаревание плана |
| `tests/Stepler.Tests/ShellTests.cs` | Новый, вместо `LayoutBehaviorTests.cs` |

---

### Задача 1: Токены, 7 схем, плотность, масштаб и настройки вида

**Файлы:**
- Создать: `Themes/Schemes/*.axaml` (7), `Themes/Density.*.axaml` (3), `Services/AppearanceService.cs`
- Изменить: `src/Stepler.Core/Services/SettingsService.cs`, `App.axaml`, `App.axaml.cs:108`
- Тесты: `tests/Stepler.Tests/SettingsTests.cs`, `tests/Stepler.Tests/ThemeTests.cs`

**Интерфейсы:**
- Производит в `SettingsService`:
  - `string ColorScheme` (по умолчанию `"Graphite"`, допустимы 7 имён файлов схем);
  - `string Density` (`"Compact" | "Normal" | "Comfortable"`, по умолчанию `"Normal"`);
  - `double UiScale` (`0.9 | 1.0 | 1.1 | 1.25`, по умолчанию `1.0`);
  - `bool ShowRailLabels = true`, `bool AutoOpenResults = true`;
  - `double ResultPanelHeight = 320`, ограничено диапазоном 160–800;
  - `IReadOnlyList<string> RecentFolders` и `void AddRecentFolder(string path)`: новая папка в начало, без дублей без учёта регистра, не больше 5.
  - Событие `event Action? AppearanceChanged` срабатывает при смене схемы, плотности или масштаба.
- Производит `AppearanceService`:
  - `static IReadOnlyList<string> Schemes` — 7 ключей в порядке Graphite, Cobalt, Ocean, Mint, Indigo, Plum, Terracotta;
  - `static string DisplayName(string key)` → Графит, Кобальт, Океан, Мята, Индиго, Слива, Терракота;
  - `void Apply(Application app, string scheme, string density)` — подменяет ровно один словарь схемы и один словарь плотности в `app.Resources.MergedDictionaries`.
- Ключи токенов: `Bg, Surface, Surface2, Hover, Border, BorderStrong, Text, Text2, Text3, Accent, AccentHover, AccentSoft, AccentText, OnAccent, Success, SuccessSoft, Warning, WarningSoft, Danger, DangerSoft`. Это `SolidColorBrush`, плюс `Color` с суффиксом `Color` для Fluent-переопределений (`SystemAccentColor` и т. п.).
- Ключи плотности: `double ControlHeight, ControlHeightSm, CardPadding (Thickness), GapS, GapM, GapL`, `CornerRadius RadiusS, RadiusM`.

- [ ] **Шаг 1: Падающие тесты**

```csharp
// SettingsTests
[Fact] public void Appearance_RoundTrips() // ColorScheme="Plum", Density="Compact", UiScale=1.25,
// ShowRailLabels=false, AutoOpenResults=false, ResultPanelHeight=420 → после Save и нового SettingsService те же значения
[Theory]
[InlineData("{\"ColorScheme\":\"Розовая\",\"Density\":\"Huge\",\"UiScale\":3,\"ResultPanelHeight\":-5}")]
public void Appearance_InvalidValues_FallBackToDefaults(string json)
// → "Graphite", "Normal", 1.0, 320
[Fact] public void RecentFolders_KeepsFiveNewestWithoutDuplicates()
// AddRecentFolder для a..g, потом "C" повторно в другом регистре → Count==5, [0]=="C", дублей нет
```

```csharp
// ThemeTests
[AvaloniaFact] public void EveryScheme_DefinesAllTokens_InLightAndDark()
// для каждой из 7 схем × Light/Dark все 20 ключей находятся и это SolidColorBrush
[AvaloniaFact] public void SwitchingScheme_ChangesAccent_InOpenWindow()
// Graphite Light: Accent == #1F1F1F; Apply("Cobalt") → Accent отличается от #1F1F1F;
// Border у видимого элемента (корень TopBar) пересчитан, без закешированного старого значения
[AvaloniaFact] public void SwitchingDensity_ChangesControlHeight() // Normal 40 → Compact 32 → Comfortable 44
```

Старый тест `LightAndDarkThemes_ResolveDistinctTokens_AndWindowRenders` перевести с `AppBg` на `Bg`.

- [ ] **Шаг 2: Прогон** — `dotnet test tests/Stepler.Tests --filter "FullyQualifiedName~SettingsTests|FullyQualifiedName~ThemeTests"`. Ожидание: FAIL, свойств нет.
- [ ] **Шаг 3: Реализация.**
  - Значения Графита взять из таблицы спецификации, остальные шесть схем — из `scratchpad/penpot/palettes.js` и `palettes2.js`. Если scratchpad очищен, свести значения схем по доске `00b` в Penpot.
  - Плотность: Обычно 40/32, радиусы 8/12, отступ карточки 20; Компактно 32/28, отступы ×0,75; Просторно 44/36, отступы ×1,25.
  - Старые ключи (`AppBg`, `PanelBg`, `PanelAlt`, `TextPrimary`, `TextMuted`, `BorderBrush`, `AccentBrush`, `OkBrush`, `WarnBrush`, `ErrorBrush`) удалить. Все использования в views заменить на новые ключи через `DynamicResource`; это одна механическая замена, сами виды пересобираются в задачах 4–10.
  - `App` при старте и на `AppearanceChanged` вызывает `AppearanceService.Apply`.
  - Валидация — в `SettingsService.Load`, по белым спискам.
- [ ] **Шаг 4: Прогон** — та же команда и затем `dotnet test`. Ожидание: PASS, остальные тесты зелёные.

### Задача 2: Каркас окна без Dock

**Файлы:**
- Изменить: `Stepler.App.csproj` (удалить `Dock.Avalonia`, `Dock.Avalonia.Themes.Fluent`, `Dock.Model.Avalonia`), `App.axaml` (`DockFluentTheme`), `MainWindow.axaml(.cs)`
- Создать: `Views/Shell/TopBar.axaml`, `ActivityRail.axaml`, `ResultDrawer.axaml` (пока только свёрнутая полоса 48 px), `EmptyState.axaml`, `Themes/Controls.axaml`, `Themes/Icons.axaml`
- Удалить: `PanelLayout`/`PanelSizes` из VM, `SettingsService` и `SettingsTests`; `tests/Stepler.Tests/LayoutBehaviorTests.cs` → `ShellTests.cs`
- Тесты: `tests/Stepler.Tests/ShellTests.cs`

**Интерфейсы:**
- Потребляет: токены и плотность из задачи 1; `SetEditorModeCommand`, `EditorMode`.
- Производит:
  - номера режимов: `0 Шаги, 1 Граф, 2 Агент, 3 YAML, 4 Regex, 5 Настройки, 6 Справка`, константы `EditorModes.Steps` … `EditorModes.Help` в VM;
  - `bool HasFolder` (VM, обновляется в `OnFolderPathChanged`);
  - `bool ShowRailLabels` (VM, синхронизирована с настройкой; ширина полосы 80 px с подписями, 56 без них);
  - `bool IsResultOpen` (VM);
  - `double ResultPanelHeight` (VM ↔ настройка);
  - в `MainWindow`: `Control CurrentView` (закешированный вид для `EditorMode`), имена элементов `TopBar`, `Rail`, `Content`, `ResultDrawer`, `EmptyState`, `RailItem_<номер>`.
  - Обработчики `PickFolderClick`, `OpenGraphClick`, `SaveGraphClick`, `WindowDragOver`, `WindowDrop` переносятся без изменений.

- [ ] **Шаг 1: Падающие тесты в `ShellTests`.** Взять из `LayoutBehaviorTests` хелперы `CreateViewModel`, `Open`, `Close`, `FindVisual`, а также тесты `GraphNode_DragsWithMouse` и `NodeList_DropReordersNodes`, адаптировав поиск видов. Dock-тесты удалить.

```csharp
[AvaloniaFact] public void RailItem_SwitchesCentralView()
// клик RailItem_1 → vm.EditorMode==1 и CurrentView is GraphView; RailItem_0 → тот же экземпляр FormsView, что до переключения (кеш)
[AvaloniaFact] public void EmptyState_VisibleOnlyWithoutFolder()
// FolderPath="" → EmptyState.IsVisible && !Content.IsVisible; FolderPath=temp dir → наоборот
[AvaloniaFact] public void RailLabels_CanBeHidden() // ShowRailLabels=false → Rail.Bounds.Width==56
[AvaloniaFact] public void Shell_FitsAt1280() // Width=1280: у всех TextBlock в TopBar и Rail DesiredSize.Width <= Bounds.Width + 0.5
```

- [ ] **Шаг 2: Прогон** — `dotnet test --filter FullyQualifiedName~ShellTests`. Ожидание: FAIL.
- [ ] **Шаг 3: Реализация по спецификации, раздел «Каркас окна», и доске `02`.**
  - Сетка: строки 60 / `*` / `Auto`.
  - Верхняя панель:
    - логотип;
    - выбор папки с выпадающим меню: выбрать, недавние (`RecentFolders`), доп. папки, очистить;
    - чип с числом файлов;
    - Undo/Redo;
    - «Предпросмотр» и «Применить», `IsEnabled` — из задачи 3, пока без условия.
  - Корень окна — `LayoutTransformControl` с `ScaleTransform(UiScale)`.
  - Выбор папки вызывает `AddRecentFolder`.
- [ ] **Шаг 4: Прогон** — `dotnet build` без предупреждений и `dotnet test` целиком. Ожидание: PASS.

### Задача 3: Защита «Предпросмотра» и «Применить», гонка `IsBusy`

**Файлы:**
- Изменить: `MainWindowViewModel.cs` (`BuildPlanAsync` ~1319, `ApplyAsync` ~1390), `TopBar.axaml`
- Тесты: `tests/Stepler.Tests/UiBehaviorTests.cs`

**Интерфейсы:**
- Производит:
  - `bool IsPlanStale` — `true` после любой правки шага или связи, смены папки, доп. папок, `ScanDepth`, `ExcludeGlobs` и после Undo/Redo; `false` после успешного `BuildPlanAsync`.
  - `bool CanPreview => HasFolder && !IsBusy`.
  - `bool CanApply => HasFolder && !IsBusy && Files.Count > 0 && !IsPlanStale`.
  - Атрибуты команд: `[RelayCommand(CanExecute = nameof(CanApply))]` и `nameof(CanPreview)`; `NotifyCanExecuteChangedFor` на зависимых свойствах.
- Точка правки шагов: тот же путь, который сейчас пишет Undo-снимок. Ставить `IsPlanStale = true` там, а не в каждом обработчике поля.

- [ ] **Шаг 1: Падающие тесты**

```csharp
[AvaloniaFact] public void Apply_DisabledWithoutFolder() // ApplyCommand.CanExecute(null)==false
[AvaloniaFact] public async Task Apply_DisabledWhilePlanBuilds() // запустить BuildPlanCommand без await → CanExecute==false; после await → true
[AvaloniaFact] public async Task Apply_DisabledAfterEditingStep() // предпросмотр → изменить параметр узла → CanApply==false
[AvaloniaFact] public async Task SecondPreview_KeepsBusyUntilItFinishes()
// папка на 2000 файлов; старт A, сразу старт B; после завершения A, пока B идёт: IsBusy==true; после B: false
```

- [ ] **Шаг 2: Прогон** — `dotnet test --filter FullyQualifiedName~UiBehaviorTests`. Ожидание: FAIL.
- [ ] **Шаг 3: Реализация.** В `BuildPlanAsync` запомнить локальный `cts`; в `finally` снимать `IsBusy` и прогресс только при `ReferenceEquals(_planCts, cts)`. `ApplyAsync` дополнительно проверяет `CanApply` в начале, на случай вызова горячей клавишей.
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS.

### Задача 4: Режим «Шаги» и пустое состояние

**Файлы:**
- Изменить: `Views/FormsView.axaml(.cs)` (перетаскивание `NodeFormat` "stepler-node" и `NodeListDrop` → `vm.ReorderNode` сохранить), `Views/Shell/EmptyState.axaml`
- Тесты: `ShellTests.cs`

**Интерфейсы:**
- Потребляет: `AddNodeCommand(string typeName)`, `RemoveNodeCommand`, `OpenGraphClick`, `SaveGraphClick`, `RecentFolders`, `PickFolderClick`.
- Производит:
  - `int SelectedNodeIndex` и `int NodeCount` в VM для заголовка «Шаг N из M»;
  - `IReadOnlyList<PlanFileRow> SelectedNodeExample` — до 3 строк плана «было → стало». Секция «Пример» пустая с подсказкой «Нажмите «Предпросмотр»», если плана нет или он устарел (`IsPlanStale`).
  - `FormsView` получает `bool Compact` (`StyledProperty`) для инспектора графа в задаче 6: без списка шагов и с одной колонкой полей.

- [ ] **Шаг 1: Падающие тесты**

```csharp
[AvaloniaFact] public void AddStepMenu_ListsEveryNodeType() // пунктов меню == Enum.GetValues<NodeType>().Length
[AvaloniaFact] public void StepHeader_ShowsPositionAndCount() // 3 узла, выбран второй → "Шаг 2 из 3"
[AvaloniaFact] public void Example_ShowsHintWithoutPlan()
[AvaloniaFact] public void EmptyState_ListsAtMostFiveRecentFolders()
[AvaloniaFact] public void StepsView_NoClippedText_At1280()
// у каждого TextBlock в FormsView: TextTrimming не срабатывает, т. е. DesiredSize.Width <= Bounds.Width + 0.5, либо TextWrapping=Wrap
```

- [ ] **Шаг 2: Прогон.** Ожидание: FAIL.
- [ ] **Шаг 3: Реализация по доскам `01`, `02` и `09`.**
  - Список шагов 320 px: нумерованные карточки, соединительная линия, меню «Добавить шаг», подвал «graph.yaml · Открыть · Сохранить».
  - Редактор шага шириной до 760 px:
    - шапка: «Шаг N из M», чип типа, переключатель «Включён», меню ⋯ с пунктами Имя, ID, Тип, Удалить;
    - секции-карточки с подписями над полями;
    - секция «Пример».
  - Пустое состояние: карточка 560 px.
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS.

### Задача 5: Панель результата

**Файлы:**
- Изменить: `Views/Shell/ResultDrawer.axaml(.cs)`, `Views/FileTreeView.axaml`, `Views/StructureView.axaml`, VM (`BuildPlanAsync`)
- Тесты: `ShellTests.cs`

**Интерфейсы:**
- Потребляет:
  - из задачи 2: `IsResultOpen`, `ResultPanelHeight`;
  - из VM: `StatusFilter` (`all` / `changed` / `conflict`; значения сверить со `StatusFiltersList` в VM и сохранить ровно их), `FileSearch`, `PlanSummary`, настройки колонок `FileTree*`.
- Производит: после успешного `BuildPlanAsync` выполняется `if (AutoOpenResults) IsResultOpen = true`.

- [ ] **Шаг 1: Падающие тесты**

```csharp
[AvaloniaFact] public async Task Preview_OpensDrawer_WhenSettingOn() // AutoOpenResults=true → IsResultOpen; false → остаётся закрытой
[AvaloniaFact] public void DrawerHeight_PersistsAfterSplitterDrag() // перетащить сплиттер на -100 px → settings.ResultPanelHeight == 420 (±1) после перезапуска
[AvaloniaFact] public void DrawerHeight_ClampedToWindow() // окно 1280×720, сохранено 800 → центр не меньше 200 px
```

- [ ] **Шаг 2: Прогон.** Ожидание: FAIL.
- [ ] **Шаг 3: Реализация по доскам `03` и `10`.**
  - Свёрнутая полоса 48 px.
  - Раскрытая панель:
    - чипы, сегменты «Все / Изменённые / Конфликты», поиск, меню колонок;
    - TreeDataGrid и «Структура» 400 px, между ними сплиттер.
  - Пустые состояния дерева и структуры.
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS.

### Задача 6: Граф, инспектор и падение Nodify при нажатии без движения

**Файлы:**
- Изменить: `Views/GraphView.axaml(.cs)`
- Тесты: `ShellTests.cs`

**Интерфейсы:**
- Потребляет: `FormsView` с `Compact=true` из задачи 4; команды связей `ConnectionStarted`, `ConnectionCompleted`, `RemoveConnection`.

- [ ] **Шаг 1: Падающий тест**

```csharp
[AvaloniaFact] public void GraphNode_DragsWithoutPriorMove()
// как GraphNode_DragsWithMouse, но без window.MouseMove перед MouseDown:
// нет исключения, node.X > x0 + 50 && node.Y > y0 + 30
```

- [ ] **Шаг 2: Прогон.** Ожидание: FAIL с `NullReferenceException` из `EditorState`.
- [ ] **Шаг 3: Исправление.** В `GraphView` повесить туннельный обработчик `PointerPressed` на `NodifyEditor` с `handledEventsToo: true`. Он до Nodify поднимает на редакторе синтетический `PointerMoved` с той же позицией, чтобы заполнить `CurrentPointerArgs`. Оставить однострочный комментарий о причине. Потом собрать вид по доскам `04` и `11`: холст на `Surface2`, плавающая панель инструментов, инспектор 340 px.
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS, включая старый `GraphNode_DragsWithMouse`.

### Задача 7: Агент

**Файлы:**
- Изменить: `Views/AgentView.axaml`
- Тесты: `ShellTests.cs`

**Интерфейсы:**
- Потребляет: `AgentInput`, `AgentReply`, `SendToAgentCommand`, `ApplyAgentSuggestionCommand`, `AgentStatusText`, `AgentStatusBrush`, `AgentBaseUrl`, `AgentUsername`, `AgentPassword`, `AgentModel`, `RefreshAgentModelsCommand`, `SelectAgentModelCommand`.
- Производит: `string LastAgentRequest` — копия `AgentInput` на момент отправки, для пузыря запроса.

- [ ] **Шаг 1: Тест**

```csharp
[AvaloniaFact] public void AgentView_ShowsRequestAndReplyBubbles()
// LastAgentRequest="x", AgentReply="y" → оба текста видимы; кнопка «Поставить в «Шаги»» привязана к ApplyAgentSuggestionCommand
```

- [ ] **Шаг 2: Прогон.** Ожидание: FAIL.
- [ ] **Шаг 3: Реализация по доске `05`.**
  - Колонка 820 px: пузыри запроса и ответа, кнопки «Поставить в «Шаги»» и «Показать YAML» (переключает `EditorMode` на 3), поле ввода.
  - Боковая панель 300 px с подключением.
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS.

### Задача 8: YAML и Regex

**Файлы:**
- Изменить: `Views/YamlView.axaml`, `Views/RegexView.axaml`
- Тесты: `ShellTests.cs`

- [ ] **Шаг 1: Тест**

```csharp
[AvaloniaFact] public void YamlAndRegex_NoClippedText_At1280() // та же проверка, что в задаче 4, для EditorMode 3 и 4
```

- [ ] **Шаг 2: Прогон.** Ожидание: FAIL на старой разметке или PASS. Если PASS, тест всё равно остаётся как защита от регрессий.
- [ ] **Шаг 3: Реализация по доскам `06` и `07`.**
  - YAML: рамка редактора с панелью инструментов («Применить YAML» → `ApplyYamlCommand`).
  - Regex: колонка 820 px с карточками: шаблон, флаги, пример, результат, ошибка, «Сохранить в правило».
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS.

### Задача 9: Настройки

**Файлы:**
- Изменить: `Views/SettingsView.axaml(.cs)`, VM (`SetTheme` ~1469, `ThemeIndex` ~457)
- Тесты: `ShellTests.cs`, `ThemeTests.cs`

**Интерфейсы:**
- Потребляет: `AppearanceService.Schemes` и `DisplayName`, поля `SettingsService` из задачи 1.
- Производит в VM:
  - `string ColorScheme`;
  - `int DensityIndex` (0 Компактно, 1 Обычно, 2 Просторно);
  - `double UiScale`;
  - `bool AutoOpenResults`.
  - Каждое свойство пишет в настройки и вызывает `SaveSettings()`.

- [ ] **Шаг 1: Тест**

```csharp
[AvaloniaFact] public void SchemeTile_Click_AppliesAndPersists()
// клик по плитке «Слива» → Accent сменился, settings.ColorScheme=="Plum" после перезапуска
[AvaloniaFact] public void SettingsNav_ShowsFiveSections() // Оформление, Обход файлов, История, Агент, Дерево файлов
```

- [ ] **Шаг 2: Прогон.** Ожидание: FAIL.
- [ ] **Шаг 3: Реализация по доске `08`.**
  - Левая навигация с пятью разделами.
  - «Оформление»:
    - Тема (сегменты);
    - Плотность;
    - Размер текста 90/100/110/125%;
    - Цветовая схема: 7 плиток с превью акцента и фона;
    - Подписи в полосе режимов;
    - Открывать результат после предпросмотра.
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS.

### Задача 10: Справка и тексты

**Файлы:**
- Изменить: `Views/HelpView.axaml` и веб-справку, которую отдаёт `StartHelpServer` (найти grep по «вкладк» и «перетащ»)
- Тесты: `LocalizationTests.cs`

- [ ] **Шаг 1: Тест**

```csharp
[Fact] public void Help_HasNoDockInstructions() // тексты справки не содержат «перетащите вкладку» и «сбросить раскладку»
```

- [ ] **Шаг 2: Прогон.** Ожидание: FAIL.
- [ ] **Шаг 3: Реализация.** Колонка 820 px; описать новый путь: папка → шаги → предпросмотр → применить, и полосу режимов.
- [ ] **Шаг 4: Прогон** — `dotnet test`. Ожидание: PASS.

### Задача 11: Снимки, финальная проверка, публикация

**Файлы:**
- Создать: `tests/Stepler.Tests/ScreenshotTests.cs`. Тест помечен `[Trait("Category","Screenshots")]` и пишет PNG в `artifacts/screens/`.

- [ ] **Шаг 1: Снимки.** Режимы 0–6 + пустое состояние + раскрытый результат, в светлой и тёмной теме, при 1280×800 и 1440×900, через `window.CaptureRenderedFrame()`. Запуск: `dotnet test --filter Category=Screenshots`.
- [ ] **Шаг 2: Проверка глазами против досок Penpot.** Ничего не обрезается и не наезжает, после смены схемы нет старых цветов. Найденное исправить в задаче-владельце.
- [ ] **Шаг 3: Grep-проверки.**
  - `grep -rn "StaticResource \(Bg\|Surface\|Text\|Accent\|Border\|Success\|Warning\|Danger\)" src/Stepler.App` → пусто.
  - `grep -rn "Dock" src tests --include=*.cs --include=*.axaml --include=*.csproj` → пусто, кроме `DockPanel`.
- [ ] **Шаг 4: Финал.** `dotnet build -warnaserror` → 0 предупреждений; `dotnet test` → всё зелёное. Затем `dotnet publish src/Stepler.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish`, сверить флаги с прошлой публикацией. Время записи `publish/Stepler.App.exe` — сегодняшнее.
