namespace Stepler.App.ViewModels;

/// <summary>Элемент выпадающего списка: внутреннее значение и русская подпись.</summary>
public sealed record UiOption(string Value, string Title)
{
    public override string ToString() => Title;
}

/// <summary>Раздел встроенной справки: короткое действие, пояснение и пример.</summary>
public sealed record HelpSection(string Title, string Body, string? Example = null);
