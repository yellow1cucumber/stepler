using System.Collections.ObjectModel;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using Stepler.Core.Models;

namespace Stepler.App.ViewModels;

/// <summary>Коннектор узла для Nodify. Anchor с уведомлением — линии следуют за узлом.</summary>
public sealed class ConnectorVm : ObservableObject
{
    private Point _anchor;
    private bool _isConnected = true;

    public ConnectorVm(string ownerId, string title, bool isOutput)
    {
        OwnerId = ownerId;
        Title = title;
        IsOutput = isOutput;
    }

    public string OwnerId { get; }
    public string Title { get; }
    public bool IsOutput { get; }

    public Point Anchor
    {
        get => _anchor;
        set => SetProperty(ref _anchor, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        set => SetProperty(ref _isConnected, value);
    }
}

public sealed class NodeVm : ObservableObject
{
    private Point _location;

    public NodeVm(GraphNode model, Action<GraphNode, double, double>? locationChanged = null)
    {
        Model = model;
        Title = $"{model.DisplayName} · {NodeTypeNames.Russian(model.Type)}";
        _location = new Point(model.X, model.Y);
        LocationChanged = locationChanged;
        Inputs.Add(new ConnectorVm(model.Id, "вход", false));
        Outputs.Add(new ConnectorVm(model.Id, "выход", true));
    }

    public GraphNode Model { get; }
    public string Title { get; }
    public string Subtitle => Model.Param("find", "—");
    public Action<GraphNode, double, double>? LocationChanged { get; }

    public Point Location
    {
        get => _location;
        set
        {
            if (!SetProperty(ref _location, value)) return;
            LocationChanged?.Invoke(Model, value.X, value.Y);
        }
    }

    public ObservableCollection<ConnectorVm> Inputs { get; } = [];
    public ObservableCollection<ConnectorVm> Outputs { get; } = [];
}

public sealed class PendingConnectionVm : ObservableObject
{
    private object? _source;
    private object? _target;
    private Point _targetAnchor;
    private bool _isVisible;

    public object? Source
    {
        get => _source;
        set => SetProperty(ref _source, value);
    }

    public object? Target
    {
        get => _target;
        set => SetProperty(ref _target, value);
    }

    public Point TargetAnchor
    {
        get => _targetAnchor;
        set => SetProperty(ref _targetAnchor, value);
    }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }
}

public sealed class ConnectionVm : ObservableObject
{
    public ConnectionVm(ConnectorVm source, ConnectorVm target)
    {
        Source = source;
        Target = target;
    }

    public ConnectorVm Source { get; }
    public ConnectorVm Target { get; }
}
