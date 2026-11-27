using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Stepler.App.ViewModels;

namespace Stepler.App.Views;

public partial class HelpView : UserControl
{
    public HelpView() => InitializeComponent();

    private void OpenWebHelpClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        vm.StartHelpServer();
        if (string.IsNullOrWhiteSpace(vm.HelpUrl)) return;
        try
        {
            Process.Start(new ProcessStartInfo(vm.HelpUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Браузер может быть не настроен — адрес справки остаётся на экране.
        }
    }
}
