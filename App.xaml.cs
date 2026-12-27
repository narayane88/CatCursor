using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CatCursor.Audio;
using CatCursor.Engine;
using CatCursor.Models;
using CatCursor.Rendering;
using CatCursor.UI;
using CatCursor.Utilities;

namespace CatCursor;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private AppSettings _settings = null!;
    private CatSimulation _simulation = null!;
    private OverlayWindow? _overlayWindow;
    private SettingsWindow? _settingsWindow;
    private TrayManager? _trayManager;
    private DispatcherTimer? _periodicUpdateTimer;
    private UpdateInfo? _pendingUpdate;
    private bool _updateBusy;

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

        // Optional offline README showcase image generator: CatCursor.exe --render-readme-assets <outputDir>
        int readmeIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--render-readme-assets", StringComparison.OrdinalIgnoreCase));
        if (readmeIdx >= 0 && readmeIdx + 1 < e.Args.Length)
        {
            RenderReadmeAssets(e.Args[readmeIdx + 1]);
            Shutdown(0);
            return;
        }

        // Optional live GitHub latest-release check verification: CatCursor.exe --check-update-test <outputFile>
        int updTestIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--check-update-test", StringComparison.OrdinalIgnoreCase));
        if (updTestIdx >= 0 && updTestIdx + 1 < e.Args.Length)
        {
            var outPath = e.Args[updTestIdx + 1];
            var info = AutoUpdater.CheckForUpdateAsync().GetAwaiter().GetResult();
            string summary = info == null
                ? $"Current={AutoUpdater.GetCurrentVersionString()} Latest=Unavailable"
                : $"Current={info.CurrentVersion} Latest={info.LatestVersion} Tag={info.TagName} UpdateAvailable={info.IsUpdateAvailable} Asset={info.InstallerFileName}";
            File.WriteAllText(outPath, summary);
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
            onDropToy: () => _overlayWindow.DropToyNearCursor(),
            onCheckUpdate: () => _ = CheckForUpdatesAsync(userInitiated: true),
            onInstallUpdate: () => _ = InstallPendingUpdateAsync());

        _trayManager = new TrayManager(
            _settings,
            _simulation,
            openStudioAction: ShowStudioWindow,
            settingsChangedAction: OnSettingsChanged,
            dropToyAction: () => _overlayWindow.DropToyNearCursor(),
            checkUpdateAction: () =>
            {
                if (_pendingUpdate != null && _pendingUpdate.IsUpdateAvailable)
                    _ = InstallPendingUpdateAsync();
                else
                    _ = CheckForUpdatesAsync(userInitiated: true);
            },
            getPendingUpdateTag: () => _pendingUpdate?.IsUpdateAvailable == true ? _pendingUpdate.TagName : null,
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

        StartAutoUpdateScheduler();
    }

    private void StartAutoUpdateScheduler()
    {
        // Initial silent check 8 seconds after launch so startup stays instantaneous
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            await Dispatcher.InvokeAsync(() =>
            {
                if (_settings.AutoUpdateEnabled)
                {
                    _ = CheckForUpdatesAsync(userInitiated: false);
                }
            });
        });

        // Re-check periodically every 6 hours while running in the background
        _periodicUpdateTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromHours(6)
        };
        _periodicUpdateTimer.Tick += (_, _) =>
        {
            if (_settings.AutoUpdateEnabled)
            {
                _ = CheckForUpdatesAsync(userInitiated: false);
            }
        };
        _periodicUpdateTimer.Start();
    }

    private async Task CheckForUpdatesAsync(bool userInitiated)
    {
        if (_updateBusy) return;
        _updateBusy = true;

        try
        {
            _settingsWindow?.SetUpdateStatus("Checking GitHub Releases...", showProgress: false, progressPct: 0, availableUpdate: _pendingUpdate);

            var info = await AutoUpdater.CheckForUpdateAsync();
            if (info == null)
            {
                if (userInitiated)
                {
                    _settingsWindow?.SetUpdateStatus($"Could not reach GitHub (current v{AutoUpdater.GetCurrentVersionString()}).", false, 0, null);
                }
                else
                {
                    _settingsWindow?.SetUpdateStatus($"Up to date (v{AutoUpdater.GetCurrentVersionString()})", false, 0, null);
                }
                return;
            }

            if (!info.IsUpdateAvailable)
            {
                _pendingUpdate = null;
                _trayManager?.RebuildMenu();
                _settingsWindow?.SetUpdateStatus($"Up to date (v{AutoUpdater.GetCurrentVersionString()})", false, 0, null);
                if (userInitiated)
                {
                    _trayManager?.ShowBalloon("CatCursor is up to date", $"You are already running the latest version (v{AutoUpdater.GetCurrentVersionString()}).");
                }
                return;
            }

            _pendingUpdate = info;
            _trayManager?.RebuildMenu();
            _settingsWindow?.SetUpdateStatus($"New release {info.TagName} is available!", false, 0, info);

            if (!userInitiated && _settings.AutoUpdateEnabled)
            {
                // Auto-download & install seamlessly when AutoUpdateEnabled is on!
                _trayManager?.ShowBalloon("CatCursor Auto-Update", $"Downloading {info.TagName} from GitHub Releases...");
                _updateBusy = false;
                await InstallPendingUpdateAsync();
                return;
            }
            else if (userInitiated)
            {
                _trayManager?.ShowBalloon("Update Available!", $"CatCursor {info.TagName} is ready to install.");
            }
        }
        finally
        {
            _updateBusy = false;
        }
    }

    private async Task InstallPendingUpdateAsync()
    {
        if (_updateBusy || _pendingUpdate == null) return;
        _updateBusy = true;

        try
        {
            var target = _pendingUpdate;
            _settingsWindow?.SetUpdateStatus($"Downloading {target.TagName}...", showProgress: true, progressPct: 0, availableUpdate: target);

            bool started = await AutoUpdater.DownloadAndInstallUpdateAsync(
                target,
                pct => Dispatcher.BeginInvoke(() =>
                    _settingsWindow?.SetUpdateStatus($"Downloading {target.TagName}... {pct}%", showProgress: true, progressPct: pct, availableUpdate: target)));

            if (started)
            {
                _settingsWindow?.SetUpdateStatus($"Installing {target.TagName} and restarting...", showProgress: true, progressPct: 100, availableUpdate: target);
                await Task.Delay(350);
                ExitApplication();
            }
            else
            {
                _settingsWindow?.SetUpdateStatus($"Update download failed. Try again later.", showProgress: false, progressPct: 0, availableUpdate: target);
            }
        }
        finally
        {
            _updateBusy = false;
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
        _periodicUpdateTimer?.Stop();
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

    private static void RenderReadmeAssets(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        CatRenderer.Set3DEffect(true);

        var titleTf = new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var subTf = new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var lightBg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 241, 245));
        var headerBg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 22, 30));
        var goldBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(232, 168, 37));
        var whiteBrush = new SolidColorBrush(Colors.White);
        var mutedBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(168, 176, 194));
        var darkLabel = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 60, 74));

        // ---------------------------------------------------------------------
        // IMAGE 1: hero-companions.png — All 9 Companions in 3D Plush Mode
        // ---------------------------------------------------------------------
        SaveVisualPng(Path.Combine(outputDir, "hero-companions.png"), 1080, 410, dc =>
        {
            dc.DrawRoundedRectangle(lightBg, null, new Rect(0, 0, 1080, 410), 18, 18);
            dc.DrawRoundedRectangle(headerBg, null, new Rect(0, 0, 1080, 96), 18, 18);
            dc.DrawRectangle(headerBg, null, new Rect(0, 78, 1080, 18));

            DrawText(dc, "CatCursor v2.2 — 9 Interactive 3D & Sticker Companions", titleTf, 24, whiteBrush, 34, 22);
            DrawText(dc, "3D plush lighting, glossy glass-marble eyes, slim vinyl sticker outline, up to 3 independent cats on screen", subTf, 13.5, mutedBrush, 34, 58);

            var styles = CompanionStyle.All;
            double spacing = 1000.0 / Math.Max(1, styles.Count);
            for (int i = 0; i < styles.Count; i++)
            {
                double cx = 92 + i * spacing;
                double cy = 310;
                var agent = new CatAgent(i, styles[i], cx, cy) { IsPreviewMode = true };
                agent.SetFacingVisualImmediate(1.0);
                if (i % 2 == 1)
                {
                    agent.ForceState(CatActionState.Walking);
                    var ds = new AppSettings { Scale = 1.18, Enable3DEffect = true };
                    for (int s = 0; s < 12; s++)
                        agent.Update(0.04, cx - 40, cy, false, false, false, false, false, false, false, 0, 0, 1080, 410, ds, new ToyDot(), new CartoonRat(), null, true, []);
                }

                if (i == 0)
                {
                    var dot = new ToyDot { X = cx - 36, Y = cy + 4 };
                    CatRenderer.DrawToyDot(dc, dot, styles[i], 1.18, true);
                }

                CatRenderer.DrawAgent(dc, agent, 1.18, true);
                DrawCenteredText(dc, styles[i].Name, subTf, 12.5, darkLabel, cx, cy + 32);
            }
        });

        // ---------------------------------------------------------------------
        // IMAGE 2: actions-and-tom-jerry.png — Interactive Actions & Tom & Jerry
        // ---------------------------------------------------------------------
        SaveVisualPng(Path.Combine(outputDir, "actions-and-tom-jerry.png"), 1080, 390, dc =>
        {
            dc.DrawRoundedRectangle(lightBg, null, new Rect(0, 0, 1080, 390), 18, 18);
            dc.DrawRoundedRectangle(headerBg, null, new Rect(0, 0, 1080, 82), 18, 18);
            dc.DrawRectangle(headerBg, null, new Rect(0, 64, 1080, 18));

            DrawText(dc, "Interactive Actions, Kitten-Carry Drag & Tom & Jerry Chases", titleTf, 21, whiteBrush, 34, 18);
            DrawText(dc, "Left-click slap, right-click rapid bap, drag any window to carry, startled boings, dizzy bonks & fight clouds", subTf, 13, mutedBrush, 34, 49);

            var blackCat = CompanionStyle.GetById("black-cat");
            var cloudCat = CompanionStyle.GetById("cloud-3d");
            var cards = new (string Title, string Sub, CompanionStyle Style, CatActionState State, int Steps)[]
            {
                ("Left-Click Slap", "Swipe arc + toe beans", blackCat, CatActionState.SlapHand, 6),
                ("Kitten-Carry Pull", "Drags windows & files", blackCat, CatActionState.CarryingDrag, 8),
                ("Tom & Jerry Chase", "Rips screen + cheese!", blackCat, CatActionState.Running, 10),
                ("Bonk Dizzy!", "Orbiting stars + bump", blackCat, CatActionState.BonkDizzy, 12),
                ("Picked Up!", "Drag & drop any cat", cloudCat, CatActionState.BeingDragged, 5)
            };

            for (int i = 0; i < cards.Length; i++)
            {
                double cx = 114 + i * 212;
                double cy = 280;
                var sim = new CatSimulation();
                var agent = new CatAgent(0, cards[i].Style, cx, cy) { IsPreviewMode = true };
                agent.SetFacingVisualImmediate(1.0);
                agent.ForceState(cards[i].State, sim.Particles, 1.32);
                var ds = new AppSettings { Scale = 1.32, ShowCursorDot = false, EnableStickerOutline = true, Enable3DEffect = true };
                for (int step = 0; step < cards[i].Steps; step++)
                {
                    agent.Update(0.035, cx - 45, cy, false, false, false, false, false, false, false, 0, 0, 1080, 390, ds, sim.ToyDot, sim.Rat, null, true, sim.Particles);
                }

                if (i == 2)
                {
                    var rat = new CartoonRat
                    {
                        Active = true,
                        Phase = RatPhase.Chasing,
                        CarryingCheese = true,
                        X = cx - 56,
                        Y = cy + 6,
                        FacingLeft = true,
                        RunPhase = 1.2,
                        HopHeight = 3
                    };
                    CatRenderer.DrawCartoonRat(dc, rat, 1.25, true);
                    sim.Particles.Add(new Particle
                    {
                        Kind = ParticleKind.TussleCloud,
                        X = cx + 44,
                        Y = cy - 46,
                        Scale = 0.85,
                        Age = 0.35,
                        Lifetime = 1.0,
                        Color = blackCat.EyeRingColor,
                        Text = "POW!"
                    });
                }

                CatRenderer.DrawAgent(dc, agent, 1.32, true);
                if (sim.Particles.Count > 0)
                {
                    sim.Agents.Clear();
                    CatRenderer.RenderScene(dc, sim, ds, 1.0);
                }

                DrawCenteredText(dc, cards[i].Title, titleTf, 13.5, darkLabel, cx, cy + 34);
                DrawCenteredText(dc, cards[i].Sub, subTf, 11.5, new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 116, 134)), cx, cy + 54);
            }
        });

        // ---------------------------------------------------------------------
        // IMAGE 3: smooth-3d-rotation.png — Continuous 3D Sitting Rotation
        // ---------------------------------------------------------------------
        SaveVisualPng(Path.Combine(outputDir, "smooth-3d-rotation.png"), 1080, 330, dc =>
        {
            dc.DrawRoundedRectangle(lightBg, null, new Rect(0, 0, 1080, 330), 18, 18);
            dc.DrawRoundedRectangle(headerBg, null, new Rect(0, 0, 1080, 78), 18, 18);
            dc.DrawRectangle(headerBg, null, new Rect(0, 60, 1080, 18));

            DrawText(dc, "Smooth Continuous 3D Sitting Rotation & Retina Eye Tracking", titleTf, 20.5, whiteBrush, 34, 16);
            DrawText(dc, "Pivots naturally through a symmetrical front 3D view with steady face/mouth and cursor-tracking retinas", subTf, 13, mutedBrush, 34, 46);

            var cloud3D = CompanionStyle.GetById("cloud-3d");
            var steps = new (string Label, double Facing)[]
            {
                ("Left View (+1.0)", 1.0),
                ("Pivoting (+0.5)", 0.5),
                ("Front 3D (0.0)", 0.0),
                ("Pivoting (-0.5)", -0.5),
                ("Right View (-1.0)", -1.0)
            };

            for (int i = 0; i < steps.Length; i++)
            {
                double cx = 114 + i * 212;
                double cy = 248;
                var agent = new CatAgent(0, cloud3D, cx, cy) { IsPreviewMode = true };
                agent.SetFacingVisualImmediate(steps[i].Facing);
                CatRenderer.DrawAgent(dc, agent, 1.42, true);
                DrawCenteredText(dc, steps[i].Label, subTf, 13, darkLabel, cx, cy + 32);

                if (i < steps.Length - 1)
                {
                    DrawCenteredText(dc, "→", titleTf, 22, goldBrush, cx + 106, cy - 38);
                }
            }
        });
    }

    private static void SaveVisualPng(string path, int width, int height, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            draw(dc);
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);

        using var fs = File.Create(path);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        encoder.Save(fs);
    }

    private static void DrawText(DrawingContext dc, string text, Typeface tf, double size, System.Windows.Media.Brush brush, double x, double y)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight, tf, size, brush, 1.0);
        dc.DrawText(ft, new System.Windows.Point(x, y));
    }

    private static void DrawCenteredText(DrawingContext dc, string text, Typeface tf, double size, System.Windows.Media.Brush brush, double cx, double y)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight, tf, size, brush, 1.0);
        dc.DrawText(ft, new System.Windows.Point(cx - ft.Width / 2.0, y));
    }
}
