using System.Windows;
using System.Windows.Threading;

namespace BG3ModdingDashboard;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Váratlan alkalmazáshiba történt:\n{e.Exception.Message}",
            "BG3 Modding Dashboard — Hiba",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
