using System.Windows;

namespace EqImpianto;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show("Si è verificato un errore imprevisto:\n\n" + args.Exception.Message,
                "EQ Impianto", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        base.OnStartup(e);
    }
}
