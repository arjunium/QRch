using System.Windows;

namespace QRch.Setup;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) ||
                            a.Equals("-uninstall", StringComparison.OrdinalIgnoreCase) ||
                            a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                Installer.Uninstall(Environment.ProcessPath ?? string.Empty);
                System.Windows.MessageBox.Show("QRch has been uninstalled.", "QRch Uninstall",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Uninstall did not complete:\n{ex.Message}", "QRch Uninstall",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            Shutdown();
            return;
        }

        MainWindow = new InstallerWindow();
        MainWindow.Show();
    }
}
