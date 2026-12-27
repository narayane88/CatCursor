using System.Windows;

namespace CatCursorSetup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool uninstallMode = e.Args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));
        bool silentInstall = e.Args.Any(a => string.Equals(a, "--silent-install", StringComparison.OrdinalIgnoreCase));

        if (silentInstall)
        {
            try
            {
                InstallerEngine.Install(
                    addToStartup: true,
                    createDesktopShortcut: true,
                    createStartMenuShortcut: true,
                    launchAfterInstall: true);
                Shutdown(0);
            }
            catch
            {
                Shutdown(1);
            }
            return;
        }

        var win = new MainWindow(uninstallMode);
        MainWindow = win;
        win.Show();
    }
}
