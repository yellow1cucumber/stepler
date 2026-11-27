using CommunityToolkit.Mvvm.ComponentModel;

namespace Stepler.App.ViewModels;

/// <summary>Режимы «Агент» и YAML: пара «запрос — ответ» и проверка текста графа.</summary>
public partial class MainWindowViewModel
{
    /// <summary>Последний отправленный запрос — пузырь справа; ответ агента — в AgentReply.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasAgentRequest))]
    private string lastAgentRequest = string.Empty;

    public bool HasAgentRequest => !string.IsNullOrWhiteSpace(LastAgentRequest);
    public bool HasAgentReply => !string.IsNullOrWhiteSpace(AgentReply);

    partial void OnAgentReplyChanged(string value) => OnPropertyChanged(nameof(HasAgentReply));

    private IReadOnlyList<Core.Models.ValidationIssue> YamlIssues => _serializer.Validate(YamlText);

    public bool YamlIsValid => !YamlIssues.Any(i => i.IsError);

    public string YamlCheckText => YamlIssues.FirstOrDefault(i => i.IsError) is { } error
        ? "Ошибка: " + error.Message
        : "Проверено, ошибок нет";
}
