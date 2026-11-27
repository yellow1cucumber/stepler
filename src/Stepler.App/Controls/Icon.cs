using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Stepler.App.Controls;

/// <summary>Контурная иконка из <see cref="IconData"/>. Цвет наследуется от Foreground, как у текста.</summary>
public sealed class Icon : Viewbox
{
    public static readonly StyledProperty<string?> KindProperty =
        AvaloniaProperty.Register<Icon, string?>(nameof(Kind));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icon>();

    private static readonly Dictionary<string, Geometry> Cache = new(StringComparer.Ordinal);

    private readonly Path _path = new()
    {
        Width = 24,
        Height = 24,
        StrokeThickness = 1.75,
        StrokeLineCap = PenLineCap.Round,
        StrokeJoin = PenLineJoin.Round,
    };

    public Icon()
    {
        Child = _path; // размер по умолчанию 18 px задаёт стиль в Controls.axaml, чтобы его можно было переопределить стилем
        _path[!Shape.StrokeProperty] = this[!ForegroundProperty];
        IsHitTestVisible = false;
    }

    public string? Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty) _path.Data = Get(Kind);
    }

    public static Geometry? Get(string? kind)
    {
        if (kind is null || !IconData.Paths.TryGetValue(kind, out var data)) return null;
        if (!Cache.TryGetValue(kind, out var geometry)) Cache[kind] = geometry = Geometry.Parse(data);
        return geometry;
    }
}
