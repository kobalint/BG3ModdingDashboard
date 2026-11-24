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
        var innermost = e.Exception;
        while (innermost.InnerException is not null)
        {
            innermost = innermost.InnerException;
        }

        var details = ReferenceEquals(innermost, e.Exception)
            ? e.Exception.Message
            : $"{e.Exception.Message}\n\nRészletek: {innermost.Message}";

        MessageBox.Show(
            $"Váratlan alkalmazáshiba történt:\n{details}",
            "BG3 Modding Dashboard — Hiba",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;

        if (Current is not null && Current.Windows.Count == 0)
        {
            Current.Shutdown(1);
        }
    }
}
