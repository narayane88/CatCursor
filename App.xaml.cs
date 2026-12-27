using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatCursor.Audio;
using CatCursor.Engine;
using CatCursor.Models;
using CatCursor.Rendering;
using CatCursor.UI;

namespace CatCursor;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private AppSettings _settings = null!;
    private CatSimulation _simulation = null!;
    private OverlayWindow? _overlayWindow;
    private SettingsWindow? _settingsWindow;
    private TrayManager? _trayManager;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) LogCrash(ex);
        };

        // Optional offline visual showcase export for verification: CatCursor.exe --render-preview <pngPath>
        int renderIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--render-preview", StringComparison.OrdinalIgnoreCase));
        if (renderIdx >= 0 && renderIdx + 1 < e.Args.Length)
        {
            RenderVisualShowcaseSheet(e.Args[renderIdx + 1]);
            Shutdown(0);
            return;
        }

        _singleInstanceMutex = new Mutex(true, @"Local\CatCursor_DesktopCompanion_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown(0);
            return;
        }

        _settings = AppSettings.Load();
        CatVoiceEngine.Configure(_settings.IsVoiceMuted, _settings.VoiceVolume);
        _simulation = new CatSimulation();

        _overlayWindow = new OverlayWindow(_simulation, _settings);
        _overlayWindow.Show();

        _settingsWindow = new SettingsWindow(
            _settings,
            _simulation,
            onSettingsChanged: OnSettingsChanged,
            onDropToy: () => _overlayWindow.DropToyNearCursor());

        _trayManager = new TrayManager(
            _settings,
            _simulation,
            openStudioAction: ShowStudioWindow,
            settingsChangedAction: OnSettingsChanged,
            dropToyAction: () => _overlayWindow.DropToyNearCursor(),
            exitAction: ExitApplication);

        bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized && _settings.ShowStudioOnStart)
        {
            ShowStudioWindow();
        }
        else
        {
            _trayManager.ShowBalloon("CatCursor is running!", "Right-click the cat icon in the system tray to customize.");
        }
    }

    private void ShowStudioWindow()
    {
        if (_settingsWindow == null) return;
        _settingsWindow.SyncUiFromSettings();
        if (!_settingsWindow.IsVisible)
        {
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized)
        {
            _settingsWindow.WindowState = WindowState.Normal;
        }
        _settingsWindow.Activate();
    }

    private void OnSettingsChanged()
    {
        CatVoiceEngine.Configure(_settings.IsVoiceMuted, _settings.VoiceVolume);
        _overlayWindow?.RefreshCompanions();
        _settingsWindow?.SyncUiFromSettings();
        _trayManager?.RebuildMenu();
    }

    private void ExitApplication()
    {
        _trayManager?.Dispose();
        _settingsWindow?.ForceClose();
        _overlayWindow?.Close();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown(0);
    }

    private static void LogCrash(Exception ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CatCursor");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), $"[{DateTime.Now:O}] {ex}\r\n\r\n");
        }
        catch
        {
            // Ignore logging failures.
        }
    }

    /// <summary>
    /// Renders a clean multi-pose & multi-companion showcase PNG using the exact live CatRenderer.
    /// </summary>
    private static void RenderVisualShowcaseSheet(string outputPath)
    {
        const int width = 960;
        const int height = 560;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            // Light neutral studio background matching the uploaded reference image
            dc.DrawRectangle(
                new SolidColorBrush(System.Windows.Media.Color.FromRgb(236, 237, 239)),
                null,
                new Rect(0, 0, width, height));

            var tf = new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var labelBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(70, 74, 86));

            // Enable 3D Plush Effect for showcase!
            CatRenderer.Set3DEffect(true);

            // Top Row: 5-Angle Smooth 3D Sitting Rotation Sequence (+1.0 Left -> +0.5 -> 0.0 Front 3D -> -0.5 -> -1.0 Right!)
            var cloud3D = CompanionStyle.GetById("cloud-3d");
            var turnAngles = new (string Label, double Facing)[]
            {
                ("Left (+1.0)", 1.0),
                ("Turning (+0.5)", 0.5),
                ("Front 3D (0.0)", 0.0),
                ("Turning (-0.5)", -0.5),
                ("Right (-1.0)", -1.0)
            };

            for (int i = 0; i < turnAngles.Length; i++)
            {
                double cx = 105 + i * 188;
                double cy = 205;
                var agent = new CatAgent(0, cloud3D, cx, cy) { IsPreviewMode = true };
                agent.SetFacingVisualImmediate(turnAngles[i].Facing);
                CatRenderer.DrawAgent(dc, agent, 1.4, true);

                var ft = new FormattedText(turnAngles[i].Label, System.Globalization.CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight, tf, 14, labelBrush, 1.0);
                dc.DrawText(ft, new System.Windows.Point(cx - ft.Width / 2, cy + 32));
            }

            // Bottom Row: All Companion Styles in 3D Plush Mode!
            var styles = CompanionStyle.All;
            double spacing = (width - 80.0) / Math.Max(1, styles.Count);
            for (int i = 0; i < styles.Count; i++)
            {
                double cx = 56 + i * spacing;
                double cy = 435;
                var agent = new CatAgent(i, styles[i], cx, cy) { IsPreviewMode = true, FacingLeft = true };
                if (i % 2 == 1)
                {
                    agent.ForceState(CatActionState.Walking);
                    var dummySettings = new AppSettings { Scale = 1.05, Enable3DEffect = true };
                    for (int s = 0; s < 12; s++)
                        agent.Update(0.04, cx - 40, cy, false, false, false, false, false, false, false, 0, 0, width, height, dummySettings, new ToyDot(), new CartoonRat(), null, true, []);
                }
                CatRenderer.DrawAgent(dc, agent, 1.04, true);

                var ft = new FormattedText(styles[i].Name, System.Globalization.CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight, tf, 11, labelBrush, 1.0);
                dc.DrawText(ft, new System.Windows.Point(cx - ft.Width / 2, cy + 26));
            }
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var fs = File.Create(outputPath);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        encoder.Save(fs);
    }
}
