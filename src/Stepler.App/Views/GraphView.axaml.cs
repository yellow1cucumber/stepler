using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nodify.Avalonia;
using Stepler.App.ViewModels;

namespace Stepler.App.Views;

public partial class GraphView : UserControl
{
    public GraphView()
    {
        InitializeComponent();
        // Nodify берёт позицию нажатия из последнего PointerMoved; без движения (касание, перо,
        // первый щелчок после фокуса окна) он падает с NullReferenceException. Подставляем движение заранее.
        Editor.AddHandler(PointerPressedEvent, PrimePointer, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void PrimePointer(object? sender, PointerPressedEventArgs e)
    {
        if (this.GetVisualRoot() is not Visual root) return;
        Editor.RaiseEvent(new PointerEventArgs(PointerMovedEvent, Editor, e.Pointer, root, e.GetPosition(root),
            e.Timestamp, PointerPointProperties.None, e.KeyModifiers));
    }

    private void OpenInStepsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm) vm.EditorMode = EditorModes.Steps;
    }

    private void AddNodeClick(object? sender, RoutedEventArgs e)
    {
        var type = (sender as Control)?.Tag as string; // до Hide: закрытое меню отвязывает шаблон
        AddNodeButton.Flyout?.Hide();
        if (type is not null && DataContext is MainWindowViewModel vm) vm.AddNodeCommand.Execute(type);
    }

    private void ResetZoomClick(object? sender, RoutedEventArgs e)
    {
        Editor.ViewportZoom = 1;
        Editor.ViewportLocation = new Point(0, 0);
    }
}
