using System.Windows;

namespace CatCursorSetup;

public partial class MainWindow : Window
{
    private bool _finished;

    public MainWindow(bool uninstallMode = false)
    {
        InitializeComponent();
        PathText.Text = InstallerEngine.InstallDir;
        Loaded += (_, _) => FitToScreen();

        if (InstallerEngine.IsAlreadyInstalled())
        {
            UninstallBtn.Visibility = Visibility.Visible;
            InstallBtn.Content = "Reinstall / Update";
            StatusText.Text = "CatCursor is already installed. You can update it or uninstall below.";
        }

        if (uninstallMode)
        {
            Loaded += async (_, _) => await RunUninstallAsync();
        }
    }

    private void FitToScreen()
    {
        var work = SystemParameters.WorkArea;
        if (work.Width <= 0 || work.Height <= 0) return;

        double maxW = Math.Max(340, work.Width - 28);
        double maxH = Math.Max(300, work.Height - 28);

        MinWidth = Math.Min(360, maxW);
        MinHeight = Math.Min(320, maxH);
        Width = Math.Min(470, maxW);
        Height = Math.Min(410, maxH);

        Left = work.Left + Math.Max(0, (work.Width - Width) / 2.0);
        Top = work.Top + Math.Max(0, (work.Height - Height) / 2.0);
    }

    private async void InstallBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_finished)
        {
            Close();
            return;
        }

        bool addStartup = StartupCheck.IsChecked == true;
        bool desktop = DesktopCheck.IsChecked == true;
        bool startMenu = StartMenuCheck.IsChecked == true;
        bool launch = LaunchCheck.IsChecked == true;

        SetBusy(true);
        try
        {
            await Task.Run(() =>
                InstallerEngine.Install(
                    addStartup,
                    desktop,
                    startMenu,
                    launch,
                    msg => Dispatcher.Invoke(() => StatusText.Text = msg)));

            _finished = true;
            InstallBtn.Content = "Done";
            CloseBtn.Visibility = Visibility.Collapsed;
            UninstallBtn.Visibility = Visibility.Collapsed;
            StatusText.Text = addStartup
                ? "Installed! Added to Windows Startup and launched on your desktop."
                : "Installed and ready on your desktop!";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Install error: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void UninstallBtn_Click(object sender, RoutedEventArgs e)
    {
        await RunUninstallAsync();
    }

    private async Task RunUninstallAsync()
    {
        SetBusy(true);
        try
        {
            await Task.Run(() =>
                InstallerEngine.Uninstall(msg => Dispatcher.Invoke(() => StatusText.Text = msg)));

            _finished = true;
            InstallBtn.Content = "Close";
            CloseBtn.Visibility = Visibility.Collapsed;
            UninstallBtn.Visibility = Visibility.Collapsed;
            StatusText.Text = "CatCursor was cleanly uninstalled and removed from Windows Startup.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Uninstall error: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        InstallBtn.IsEnabled = !busy;
        UninstallBtn.IsEnabled = !busy;
        CloseBtn.IsEnabled = !busy;
        StartupCheck.IsEnabled = !busy;
        DesktopCheck.IsEnabled = !busy;
        StartMenuCheck.IsEnabled = !busy;
        LaunchCheck.IsEnabled = !busy;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
