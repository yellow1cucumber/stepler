using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Stepler.App.ViewModels;
using Stepler.Core.Models;

namespace Stepler.App.Views;

public partial class FormsView : UserControl
{
    // Свой формат, а не Text: текстовые поля под курсором принимали бы id узла как вставку текста.
    internal static readonly DataFormat<string> NodeFormat = DataFormat.CreateStringApplicationFormat("stepler-node");

    private GraphNode? _pressedNode;
    private Point _pressedPoint;

    public FormsView()
    {
        InitializeComponent();
        // ListBoxItem помечает нажатие обработанным (выбор строки), поэтому обычная подписка его не видит.
        NodeList.AddHandler(PointerPressedEvent, NodeListPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        NodeList.AddHandler(PointerMovedEvent, NodeListPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    private async void OpenGraphClick(object? sender, RoutedEventArgs e) => await Shell.Pickers.OpenGraphAsync(this);

    private async void SaveGraphClick(object? sender, RoutedEventArgs e) => await Shell.Pickers.SaveGraphAsync(this);

    private void AddStepClick(object? sender, RoutedEventArgs e)
    {
        // Тег читается до Hide: закрытое меню отвязывает шаблон, и Tag становится пустым.
        var type = (sender as Control)?.Tag as string;
        AddStepButton.Flyout?.Hide();
        if (type is not null) Vm?.AddNodeCommand.Execute(type);
    }

    private void NodeListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(NodeList).Properties.IsLeftButtonPressed) return;
        var item = (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        // Перетаскивание начинается только после сдвига мыши — обычный щелчок по-прежнему выбирает узел.
        _pressedNode = item?.DataContext as GraphNode;
        _pressedPoint = e.GetPosition(NodeList);
    }

    private void NodeListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedNode is not { } node) return;
        if (!e.GetCurrentPoint(NodeList).Properties.IsLeftButtonPressed)
        {
            _pressedNode = null;
            return;
        }
        var delta = e.GetPosition(NodeList) - _pressedPoint;
        if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4) return;

        _pressedNode = null;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(NodeFormat, node.Id));
        _ = DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
    }

    private void NodeListDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(NodeFormat) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void NodeListDrop(object? sender, DragEventArgs e)
    {
        if (Vm is not { } vm) return;
        var id = e.DataTransfer.TryGetValue(NodeFormat);
        var dragged = vm.Nodes.FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.Ordinal));
        if (dragged is null) return;
        var hit = NodeAtPoint(e.GetPosition(NodeList));
        if (hit is not null && !ReferenceEquals(dragged, hit.Value.Node))
            vm.ReorderNode(dragged, hit.Value.Node, hit.Value.After);
        e.Handled = true;
    }

    private (GraphNode Node, bool After)? NodeAtPoint(Point point)
    {
        for (var i = 0; i < NodeList.ItemCount; i++)
        {
            if (NodeList.ContainerFromIndex(i) is not Control container || container.DataContext is not GraphNode node) continue;
            if (container.TranslatePoint(new Point(0, 0), NodeList) is not { } topLeft) continue;
            var bounds = new Rect(topLeft, container.Bounds.Size);
            if (bounds.Contains(point))
                return (node, point.Y > bounds.Top + bounds.Height / 2);
        }
        return null;
    }
}
