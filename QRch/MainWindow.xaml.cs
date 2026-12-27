using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace QRch;

public partial class MainWindow : Window
{
    private const double WideBreakpoint = 760;
    private const int PreviewPixelsPerModule = 10;
    private const int ExportPixelsPerModule = 14;

    private readonly DispatcherTimer _debounceTimer;
    private byte[]? _currentPng;
    private string _currentNormalized = string.Empty;
    private bool _isCompact;

    public MainWindow()
    {
        InitializeComponent();

        _debounceTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(90), DispatcherPriority.Background,
            OnDebounceTick, Dispatcher);
        _debounceTimer.Stop();

        Loaded += (_, _) => ApplyResponsiveLayout();
        UpdatePreview(string.Empty);
    }

    private void UrlTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _debounceTimer.Stop();
        _debounceTimer.Start();
    }

    private void OnDebounceTick(object? sender, EventArgs e)
    {
        _debounceTimer.Stop();
        UpdatePreview(UrlTextBox.Text);
    }

    private void UpdatePreview(string raw)
    {
        var status = QrService.Validate(raw, out var normalized, out var message);
        var byteCount = System.Text.Encoding.UTF8.GetByteCount(normalized);
        ByteCountText.Text = $"{byteCount:N0} / {QrService.MaxPayloadBytes:N0} bytes";
        ByteCountText.Foreground = status == QrService.InputStatus.TooLong
            ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))
            : new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));

        if (status != QrService.InputStatus.Valid)
        {
            _currentPng = null;
            _currentNormalized = string.Empty;
            QrImage.Source = null;
            PlaceholderPanel.Visibility = Visibility.Visible;
            SaveButton.IsEnabled = false;
            CopyButton.IsEnabled = false;
            LiveDot.Fill = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B));
            LiveLabel.Text = status switch
            {
                QrService.InputStatus.Empty => "Waiting",
                QrService.InputStatus.TooLong => "Too long",
                _ => "Check link"
            };
            EncodedText.Text = string.IsNullOrEmpty(normalized) ? "—" : normalized;
            EncodedText.ToolTip = normalized;
            PlaceholderTitle.Text = status == QrService.InputStatus.TooLong
                ? "That link is too long"
                : status == QrService.InputStatus.Empty
                    ? "Your QR code will appear here"
                    : "Let's fix that link";
            PlaceholderHint.Text = status == QrService.InputStatus.TooLong
                ? "Shorten the link and the QR code will return."
                : message;
            SetStatus(message, status == QrService.InputStatus.Empty ? StatusKind.Info : StatusKind.Warning);
            return;
        }

        try
        {
            _currentPng = QrService.GeneratePng(normalized, PreviewPixelsPerModule);
            _currentNormalized = normalized;
            QrImage.Source = LoadBitmap(_currentPng);
            PlaceholderPanel.Visibility = Visibility.Collapsed;
            SaveButton.IsEnabled = true;
            CopyButton.IsEnabled = true;
            LiveDot.Fill = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
            LiveLabel.Text = "Live";
            EncodedText.Text = normalized;
            EncodedText.ToolTip = normalized;
            SetStatus(message, StatusKind.Success);
        }
        catch (QRCoder.Exceptions.DataTooLongException)
        {
            SetStatus("That link is too long for one QR code. Try a shorter link.", StatusKind.Warning);
        }
    }

    private enum StatusKind { Info, Success, Warning, Error }

    private void SetStatus(string message, StatusKind kind)
    {
        StatusText.Text = message;
        (StatusBanner.Background, StatusBanner.BorderBrush, StatusDot.Fill, StatusText.Foreground) = kind switch
        {
            StatusKind.Success => (
                (Brush)new SolidColorBrush(Color.FromRgb(0x0A, 0x2E, 0x28)),
                (Brush)new SolidColorBrush(Color.FromRgb(0x11, 0x5E, 0x59)),
                (Brush)new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)),
                (Brush)new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xB7))),
            StatusKind.Warning => (
                (Brush)new SolidColorBrush(Color.FromRgb(0x33, 0x24, 0x0F)),
                (Brush)new SolidColorBrush(Color.FromRgb(0x92, 0x40, 0x0E)),
                (Brush)new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)),
                (Brush)new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D))),
            StatusKind.Error => (
                (Brush)new SolidColorBrush(Color.FromRgb(0x35, 0x17, 0x1B)),
                (Brush)new SolidColorBrush(Color.FromRgb(0x99, 0x1B, 0x1B)),
                (Brush)new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)),
                (Brush)new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5))),
            _ => (
                (Brush)new SolidColorBrush(Color.FromRgb(0x16, 0x20, 0x33)),
                (Brush)new SolidColorBrush(Color.FromRgb(0x2B, 0x3A, 0x51)),
                (Brush)new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                (Brush)new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1)))
        };
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentNormalized.Length == 0)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save QR code as PNG",
            Filter = "PNG image (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = QrService.SuggestFileName(_currentNormalized),
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var png = QrService.GeneratePng(_currentNormalized, ExportPixelsPerModule);
            File.WriteAllBytes(dialog.FileName, png);
            SetStatus($"Saved to {dialog.FileName}", StatusKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus($"Couldn't save the file: {ex.Message}", StatusKind.Error);
            MessageBox.Show(this, $"Couldn't save the QR code:\n{ex.Message}", "Save failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentNormalized.Length == 0)
        {
            return;
        }

        try
        {
            var png = QrService.GeneratePng(_currentNormalized, ExportPixelsPerModule);
            var bitmap = LoadBitmap(png);
            var dataObject = new DataObject();
            dataObject.SetImage(bitmap);
            dataObject.SetData("PNG", new MemoryStream(png));

            var copied = false;
            for (var attempt = 0; attempt < 6 && !copied; attempt++)
            {
                try
                {
                    Clipboard.SetDataObject(dataObject, true);
                    copied = true;
                }
                catch (COMException) when (attempt < 5)
                {
                    System.Threading.Thread.Sleep(60);
                }
            }

            SetStatus("QR image copied to your clipboard — paste it anywhere.", StatusKind.Success);
        }
        catch (Exception ex)
        {
            SetStatus($"Couldn't copy to clipboard: {ex.Message}", StatusKind.Error);
            MessageBox.Show(this, $"Couldn't copy the QR code:\n{ex.Message}", "Copy failed",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (SaveButton.IsEnabled)
            {
                SaveButton_Click(sender, new RoutedEventArgs());
            }
        }
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout();
    }

    private void ApplyResponsiveLayout()
    {
        var shouldBeCompact = ActualWidth < WideBreakpoint;
        if (shouldBeCompact == _isCompact)
        {
            return;
        }

        _isCompact = shouldBeCompact;
        if (shouldBeCompact)
        {
            PreviewColumn.Width = new GridLength(0);
            TopRow.Height = GridLength.Auto;
            BottomRow.Height = new GridLength(1, GridUnitType.Star);

            Grid.SetRow(PreviewCard, 0);
            Grid.SetColumn(PreviewCard, 0);
            PreviewCard.Margin = new Thickness(0, 0, 0, 18);
            PreviewCard.Padding = new Thickness(20);
            QrImage.MaxWidth = 190;
            QrImage.MaxHeight = 190;

            Grid.SetRow(EditorCard, 1);
            Grid.SetColumn(EditorCard, 0);
            EditorCard.Margin = new Thickness(0);
            EditorCard.Padding = new Thickness(22);
        }
        else
        {
            EditorColumn.Width = new GridLength(1, GridUnitType.Star);
            PreviewColumn.Width = new GridLength(320);
            TopRow.Height = new GridLength(1, GridUnitType.Star);
            BottomRow.Height = new GridLength(0);

            Grid.SetRow(EditorCard, 0);
            Grid.SetColumn(EditorCard, 0);
            EditorCard.Margin = new Thickness(0, 0, 24, 0);
            EditorCard.Padding = new Thickness(28);

            Grid.SetRow(PreviewCard, 0);
            Grid.SetColumn(PreviewCard, 1);
            PreviewCard.Margin = new Thickness(0);
            PreviewCard.Padding = new Thickness(28);
            QrImage.MaxWidth = 260;
            QrImage.MaxHeight = 260;
        }
    }

    private static BitmapImage LoadBitmap(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
