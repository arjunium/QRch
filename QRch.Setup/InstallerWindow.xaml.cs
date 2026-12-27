using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace QRch.Setup;

public partial class InstallerWindow : Window
{
    private string? _installedDir;
    private bool _busy;
    private CancellationTokenSource? _cts;

    public InstallerWindow()
    {
        InitializeComponent();
        PathBox.Text = Installer.DefaultInstallDir;
        _installedDir = Installer.GetInstalledDirectory();
        if (!string.IsNullOrWhiteSpace(_installedDir))
        {
            PathBox.Text = _installedDir;
            ExistingBanner.Visibility = Visibility.Visible;
            ExistingText.Text = $"QRch is already installed at {_installedDir}. Reinstall to update or repair it.";
            UninstallButton.Visibility = Visibility.Visible;
            InstallButton.Content = "Update";
        }
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new WinForms.FolderBrowserDialog
        {
            Description = "Choose where to install QRch",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (!string.IsNullOrWhiteSpace(PathBox.Text))
        {
            dialog.InitialDirectory = PathBox.Text;
        }

        if (dialog.ShowDialog() == WinForms.DialogResult.OK)
        {
            PathBox.Text = dialog.SelectedPath;
        }
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var target = PathBox.Text.Trim();
        if (target.Length == 0)
        {
            StatusText.Text = "Please choose an install location.";
            return;
        }

        try
        {
            target = Path.GetFullPath(target);
        }
        catch (Exception)
        {
            StatusText.Text = "That install path isn't valid. Please choose another folder.";
            return;
        }

        _busy = true;
        _cts = new CancellationTokenSource();
        SetControlsEnabled(false);
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.Value = 0;
        SuccessPanel.Visibility = Visibility.Collapsed;
        StatusText.Text = "Starting installation...";

        var progress = new Progress<(int Percent, string Message)>(p =>
        {
            ProgressBar.Value = p.Percent;
            StatusText.Text = p.Message;
        });

        var startMenuShortcut = StartMenuCheck.IsChecked == true;
        var desktopShortcut = DesktopCheck.IsChecked == true;

        try
        {
            await Task.Run(() => Installer.Install(target,
                startMenuShortcut,
                desktopShortcut,
                progress, _cts.Token));

            _installedDir = target;
            ExistingBanner.Visibility = Visibility.Visible;
            ExistingText.Text = $"QRch is installed at {target}.";
            UninstallButton.Visibility = Visibility.Visible;
            InstallButton.Content = "Update";
            SuccessPanel.Visibility = Visibility.Visible;
            StatusText.Text = "Done — QRch is installed and ready to use.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Installation failed: {ex.Message}";
            System.Windows.MessageBox.Show(this, $"Couldn't install QRch:\n{ex.Message}", "Setup failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            SetControlsEnabled(true);
        }
    }

    private void UninstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var result = System.Windows.MessageBox.Show(this, "Remove QRch from this computer?", "Uninstall QRch",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        try
        {
            Installer.Uninstall(Environment.ProcessPath ?? string.Empty);
            _installedDir = null;
            PathBox.Text = Installer.DefaultInstallDir;
            ExistingBanner.Visibility = Visibility.Collapsed;
            UninstallButton.Visibility = Visibility.Collapsed;
            InstallButton.Content = "Install";
            SuccessPanel.Visibility = Visibility.Collapsed;
            StatusText.Text = "QRch has been uninstalled.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Uninstall failed: {ex.Message}";
            System.Windows.MessageBox.Show(this, $"Couldn't uninstall QRch:\n{ex.Message}", "Uninstall failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        var exe = Path.Combine(_installedDir ?? PathBox.Text.Trim(), "QRch.exe");
        if (!File.Exists(exe))
        {
            System.Windows.MessageBox.Show(this, "QRch.exe wasn't found in the install folder.", "Launch failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Launch failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            _cts?.Cancel();
            return;
        }
        Close();
    }

    private void SetControlsEnabled(bool enabled)
    {
        PathBox.IsEnabled = enabled;
        BrowseButton.IsEnabled = enabled;
        StartMenuCheck.IsEnabled = enabled;
        DesktopCheck.IsEnabled = enabled;
        InstallButton.IsEnabled = enabled;
        UninstallButton.IsEnabled = enabled;
        CancelButton.Content = enabled ? "Close" : "Cancel";
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_busy)
        {
            e.Cancel = true;
            _cts?.Cancel();
        }
        base.OnClosing(e);
    }
}
