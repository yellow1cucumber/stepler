using Avalonia.Controls;
using Avalonia.Interactivity;
using Stepler.App.ViewModels;

namespace Stepler.App.Views.Shell;

public partial class TopBar : UserControl
{
    public TopBar() => InitializeComponent();

    private async void PickFolderClick(object? sender, RoutedEventArgs e)
    {
        FolderButton.Flyout?.Hide();
        await Pickers.PickFolderAsync(this);
    }

    private void RecentFolderClick(object? sender, RoutedEventArgs e)
    {
        var path = (sender as Control)?.Tag as string; // до Hide: закрытое меню отвязывает шаблон
        FolderButton.Flyout?.Hide();
        if (path is not null && DataContext is MainWindowViewModel vm) vm.OpenRecentFolderCommand.Execute(path);
    }
}
