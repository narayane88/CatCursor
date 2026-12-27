using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CatCursor.Engine;
using CatCursor.Models;
using CatCursor.Utilities;
using Microsoft.Win32;

namespace CatCursor.UI;

public partial class OverlayWindow : Window
{
    private readonly CatSimulation _simulation;
    private readonly AppSettings _settings;
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _frameTimer;
    private double _lastFrameSeconds;
    private bool _running;
    private bool _wasPaused;

    public OverlayWindow(CatSimulation simulation, AppSettings settings)
    {
        InitializeComponent();
        _simulation = simulation;
        _settings = settings;

        CanvasHost.Simulation = _simulation;
        CanvasHost.Settings = _settings;

        // Background priority guarantees Windows mouse input, clicks, and window dragging ALWAYS run first!
        _frameTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(28) // Smooth ~35 FPS without starving DWM
        };
        _frameTimer.Tick += OnFrameTick;

        SourceInitialized += (_, _) => Win32Interop.MakeClickThroughOverlay(this);
        Loaded += OnLoaded;
        Closed += OnClosed;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(FitToVirtualScreen);
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        FitToVirtualScreen();

        var cursor = Win32Interop.GetCursorPositionInWindow(this);
        _simulation.Initialize(cursor.X, cursor.Y, _settings);

        _clock.Restart();
        _lastFrameSeconds = 0;
        _running = true;
        _frameTimer.Start();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _running = false;
        _frameTimer.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(FitToVirtualScreen);
    }

    private void FitToVirtualScreen()
    {
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    public void RefreshCompanions()
    {
        var cursor = Win32Interop.GetCursorPositionInWindow(this);
        _simulation.SyncCompanions(_settings, cursor.X, cursor.Y);
        CanvasHost.InvalidateVisual();
    }

    public void DropToyNearCursor()
    {
        var cursor = Win32Interop.GetCursorPositionInWindow(this);
        _simulation.DropToyAt(cursor.X, cursor.Y);
    }

    private void OnFrameTick(object? sender, EventArgs e)
    {
        if (!_running) return;

        if (_settings.IsPaused)
        {
            if (!_wasPaused)
            {
                _wasPaused = true;
                CanvasHost.InvalidateVisual();
            }
            return;
        }
        _wasPaused = false;

        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastFrameSeconds, 0.008, 0.05);
        _lastFrameSeconds = now;

        var cursor = Win32Interop.GetCursorPositionInWindow(this);
        bool leftDown = Win32Interop.IsLeftMouseDown();
        bool rightDown = Win32Interop.IsRightMouseDown();
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : Height;

        _simulation.Update(
            dt,
            cursor.X,
            cursor.Y,
            leftDown,
            rightDown,
            w,
            h,
            _settings);

        // Adaptive frame rate: crisp 60 FPS while running/chasing/carrying to eliminate motion blur,
        // relaxing cleanly to ~28 FPS when sitting or sleeping to keep CPU whisper-quiet!
        bool highMotion = _simulation.Rat.Active ||
                          _simulation.Hole.Active ||
                          _simulation.ToyDot.IsDroppedToy ||
                          _simulation.Agents.Any(a =>
                              Math.Abs(Math.Abs(a.FacingVisual) - 1.0) > 0.01 ||
                              a.State is CatActionState.Running
                              or CatActionState.Walking
                              or CatActionState.Pouncing
                              or CatActionState.Backflip
                              or CatActionState.StartledJump
                              or CatActionState.SlapHand
                              or CatActionState.RapidSlap
                              or CatActionState.CarryingDrag
                              or CatActionState.BonkDizzy
                              or CatActionState.CartoonSkid
                              or CatActionState.BeingDragged);

        var targetInterval = TimeSpan.FromMilliseconds(highMotion ? 16 : 35);
        if (_frameTimer.Interval != targetInterval)
        {
            _frameTimer.Interval = targetInterval;
        }

        CanvasHost.InvalidateVisual();
    }
}
