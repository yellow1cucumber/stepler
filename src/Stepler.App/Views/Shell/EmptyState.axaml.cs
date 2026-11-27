using Avalonia.Controls;
using Avalonia.Interactivity;
using Stepler.App.ViewModels;

namespace Stepler.App.Views.Shell;

public partial class EmptyState : UserControl
{
    public EmptyState() => InitializeComponent();

    private async void PickFolderClick(object? sender, RoutedEventArgs e) => await Pickers.PickFolderAsync(this);

    private async void OpenGraphClick(object? sender, RoutedEventArgs e) => await Pickers.OpenGraphAsync(this);

    private void RecentFolderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string path } && DataContext is MainWindowViewModel vm)
            vm.OpenRecentFolderCommand.Execute(path);
    }
}
