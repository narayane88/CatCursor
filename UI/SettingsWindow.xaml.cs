using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CatCursor.Audio;
using CatCursor.Engine;
using CatCursor.Models;
using CatCursor.Utilities;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;

namespace CatCursor.UI;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CatSimulation _desktopSimulation;
    private readonly Action _onSettingsChanged;
    private readonly Action _onDropToy;
    private readonly Action _onCheckUpdate;
    private readonly Action _onInstallUpdate;

    // Dedicated live preview simulation inside Studio window
    private readonly CatSimulation _previewSim = new();
    private readonly AppSettings _previewSettings = new();
    private readonly Stopwatch _previewClock = new();
    private readonly DispatcherTimer _previewTimer;
    private double _lastPreviewTime;
    private bool _isLoadingUi = true;
    private bool _allowClose;
    private bool? _lastCompactMode;

    private readonly Dictionary<string, WpfButton> _styleButtons = new(StringComparer.OrdinalIgnoreCase);

    public SettingsWindow(
        AppSettings settings,
        CatSimulation desktopSimulation,
        Action onSettingsChanged,
        Action onDropToy,
        Action onCheckUpdate,
        Action onInstallUpdate)
    {
        _settings = settings;
        _desktopSimulation = desktopSimulation;
        _onSettingsChanged = onSettingsChanged;
        _onDropToy = onDropToy;
        _onCheckUpdate = onCheckUpdate;
        _onInstallUpdate = onInstallUpdate;

        InitializeComponent();
        UpdateStatusText.Text = $"Version v{AutoUpdater.GetCurrentVersionString()} — Ready";

        BuildStylePickerButtons();
        SetupPreviewSimulation();
        SyncUiFromSettings();

        _previewTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(33) // 30 FPS only while Studio window is open
        };
        _previewTimer.Tick += OnPreviewTick;

        Loaded += (_, _) =>
        {
            FitWindowToWorkArea();
            UpdateResponsiveLayout();
            UpdatePreviewTimerState();
        };

        IsVisibleChanged += (_, _) => UpdatePreviewTimerState();
        StateChanged += (_, _) => UpdatePreviewTimerState();
        SizeChanged += (_, _) => UpdateResponsiveLayout();
        Closing += OnWindowClosing;
    }

    private void UpdatePreviewTimerState()
    {
        bool shouldRun = IsVisible && WindowState != WindowState.Minimized;
        if (shouldRun && !_previewTimer.IsEnabled)
        {
            _previewClock.Restart();
            _lastPreviewTime = 0;
            _previewTimer.Start();
        }
        else if (!shouldRun && _previewTimer.IsEnabled)
        {
            _previewTimer.Stop();
        }
    }

    private void FitWindowToWorkArea()
    {
        var work = SystemParameters.WorkArea;
        if (work.Width <= 0 || work.Height <= 0) return;

        double maxW = Math.Max(360, work.Width - 28);
        double maxH = Math.Max(300, work.Height - 28);

        MinWidth = Math.Min(420, maxW);
        MinHeight = Math.Min(340, maxH);

        Width = Math.Min(760, maxW);
        Height = Math.Min(580, maxH);

        // Re-center cleanly inside the visible desktop working area
        Left = work.Left + Math.Max(0, (work.Width - Width) / 2.0);
        Top = work.Top + Math.Max(0, (work.Height - Height) / 2.0);
    }

    private void UpdateResponsiveLayout()
    {
        if (ResponsiveGrid == null || LeftPanel == null || RightPanel == null) return;

        bool compact = ActualWidth < 640;
        if (_lastCompactMode == compact) return;
        _lastCompactMode = compact;

        if (compact)
        {
            LeftCol.Width = new GridLength(1, GridUnitType.Star);
            LeftCol.MinWidth = 0;
            SpacerCol.Width = new GridLength(0);
            RightCol.Width = new GridLength(0);

            Grid.SetRow(LeftPanel, 0);
            Grid.SetColumn(LeftPanel, 0);
            Grid.SetRow(RightPanel, 1);
            Grid.SetColumn(RightPanel, 0);
            PreviewStageBorder.Height = 140;
        }
        else
        {
            LeftCol.Width = new GridLength(0.43, GridUnitType.Star);
            LeftCol.MinWidth = 240;
            SpacerCol.Width = new GridLength(14);
            RightCol.Width = new GridLength(0.57, GridUnitType.Star);

            Grid.SetRow(LeftPanel, 0);
            Grid.SetColumn(LeftPanel, 0);
            Grid.SetRow(RightPanel, 0);
            Grid.SetColumn(RightPanel, 2);
            PreviewStageBorder.Height = 150;
        }
    }

    public void ForceClose()
    {
        _allowClose = true;
        _previewTimer.Stop();
        Close();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            _previewTimer.Stop();
            Hide();
        }
        else
        {
            _previewTimer.Stop();
        }
    }

    private void SetupPreviewSimulation()
    {
        var style = CompanionStyle.GetById(_settings.CompanionId);
        var agent = new CatAgent(0, style, 152, 134)
        {
            IsPreviewMode = true,
            FacingLeft = true
        };
        _previewSim.Agents.Clear();
        _previewSim.Agents.Add(agent);
        _previewSim.ToyDot.IsDroppedToy = false;
        _previewSim.ToyDot.X = 96;
        _previewSim.ToyDot.Y = 136;

        _previewSettings.Scale = 1.45;
        _previewSettings.ShowCursorDot = true;
        _previewSettings.EnableStickerOutline = _settings.EnableStickerOutline;
        _previewSettings.IsPaused = false;

        PreviewCanvas.Simulation = _previewSim;
        PreviewCanvas.Settings = _previewSettings;
    }

    private void OnPreviewTick(object? sender, EventArgs e)
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        double now = _previewClock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastPreviewTime, 0.012, 0.05);
        _lastPreviewTime = now;

        _previewSettings.ShowCursorDot = _settings.ShowCursorDot;
        _previewSettings.EnableStickerOutline = _settings.EnableStickerOutline;
        _previewSettings.Enable3DEffect = _settings.Enable3DEffect;

        // Dynamically center the preview cat inside whatever width/height the preview box has!
        double pw = PreviewCanvas.ActualWidth > 40 ? PreviewCanvas.ActualWidth : 280;
        double ph = PreviewCanvas.ActualHeight > 40 ? PreviewCanvas.ActualHeight : 155;
        double previewScale = Math.Clamp(Math.Min(pw / 210.0, ph / 118.0), 0.9, 1.42);
        _previewSettings.Scale = previewScale;

        var agent = _previewSim.Agents[0];
        agent.X = pw * 0.54;
        agent.Y = ph * 0.80;
        _previewSim.ToyDot.X = agent.X - 42 * previewScale;
        _previewSim.ToyDot.Y = agent.Y + 2 * previewScale;

        agent.Update(dt, _previewSim.ToyDot.X, _previewSim.ToyDot.Y, false, false, false, false, false, false, false, 0, 0, pw, ph, _previewSettings, _previewSim.ToyDot, _previewSim.Rat, null, true, _previewSim.Particles);

        // Update preview particles
        for (int i = _previewSim.Particles.Count - 1; i >= 0; i--)
        {
            var p = _previewSim.Particles[i];
            p.Age += dt;
            if (p.IsDead) _previewSim.Particles.RemoveAt(i);
            else
            {
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
            }
        }

        PreviewCanvas.InvalidateVisual();
    }

    private void BuildStylePickerButtons()
    {
        StyleButtonsPanel.Children.Clear();
        _styleButtons.Clear();

        foreach (var style in CompanionStyle.All)
        {
            var swatch = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(style.BodyColor),
                BorderBrush = new SolidColorBrush(style.EyeRingColor),
                BorderThickness = new Thickness(1.8),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var stack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            stack.Children.Add(swatch);
            stack.Children.Add(new TextBlock { Text = style.Name, VerticalAlignment = VerticalAlignment.Center });

            var btn = new WpfButton
            {
                Content = stack,
                Style = (Style)FindResource("PillButton"),
                Tag = style.Id
            };
            btn.Click += StyleButton_Click;

            _styleButtons[style.Id] = btn;
            StyleButtonsPanel.Children.Add(btn);
        }
    }

    public void SyncUiFromSettings()
    {
        _isLoadingUi = true;
        try
        {
            var currentStyle = CompanionStyle.GetById(_settings.CompanionId);
            PreviewStyleLabel.Text = currentStyle.Name;
            StyleTaglineText.Text = currentStyle.Tagline;
            if (_previewSim.Agents.Count > 0)
            {
                _previewSim.Agents[0].Style = currentStyle;
            }

            foreach (var kv in _styleButtons)
            {
                bool selected = string.Equals(kv.Key, currentStyle.Id, StringComparison.OrdinalIgnoreCase);
                kv.Value.BorderBrush = new SolidColorBrush(selected ? WpfColor.FromRgb(232, 168, 37) : WpfColor.FromRgb(52, 56, 73));
                kv.Value.Background = new SolidColorBrush(selected ? WpfColor.FromRgb(48, 43, 29) : WpfColor.FromRgb(37, 40, 52));
            }

            ModeFollow.IsChecked = _settings.BehaviorMode == BehaviorMode.FollowCursor;
            ModeZoomies.IsChecked = _settings.BehaviorMode == BehaviorMode.PlayfulZoomies;
            ModeRoam.IsChecked = _settings.BehaviorMode == BehaviorMode.FreeRoam;
            ModeAvoid.IsChecked = _settings.BehaviorMode == BehaviorMode.AvoidCursor;
            ModeSit.IsChecked = _settings.BehaviorMode == BehaviorMode.SitAndWatch;

            SizeSlider.Value = _settings.Scale;
            SizeValueLabel.Text = $"{Math.Round(_settings.Scale * 100)}%";

            SpeedSlider.Value = _settings.SpeedMultiplier;
            SpeedValueLabel.Text = $"{Math.Round(_settings.SpeedMultiplier * 100)}%";

            VoiceVolumeSlider.Value = _settings.VoiceVolume;
            VoiceVolumeLabel.Text = _settings.IsVoiceMuted ? "Muted" : $"{Math.Round(_settings.VoiceVolume * 100)}%";
            VoiceVolumeSlider.IsEnabled = !_settings.IsVoiceMuted;

            Count1.IsChecked = _settings.CompanionCount == 1;
            Count2.IsChecked = _settings.CompanionCount == 2;
            Count3.IsChecked = _settings.CompanionCount == 3;

            ShowDotCheck.IsChecked = _settings.ShowCursorDot;
            ShowPawsCheck.IsChecked = _settings.ShowPawPrints;
            ClickReactCheck.IsChecked = _settings.ClickReactions;
            DragCarryCheck.IsChecked = _settings.DragCarryBehavior;
            IdleRatChaseCheck.IsChecked = _settings.EnableIdleRatChase;
            Enable3DCheck.IsChecked = _settings.Enable3DEffect;
            MuteVoiceCheck.IsChecked = _settings.IsVoiceMuted;
            StickerOutlineCheck.IsChecked = _settings.EnableStickerOutline;
            StartupCheck.IsChecked = _settings.StartWithWindows;
            AutoUpdateCheck.IsChecked = _settings.AutoUpdateEnabled;

            MuteVoiceBtn.Content = _settings.IsVoiceMuted ? "Voice: Muted" : "Voice: ON";
            PauseToggleBtn.Content = _settings.IsPaused ? "Resume" : "Pause";
            ToyActionBtn.Content = _desktopSimulation.ToyDot.IsDroppedToy ? "Recall Toy Dot" : "Drop Toy Dot";
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void SaveAndNotify()
    {
        if (_isLoadingUi) return;
        _settings.Save();
        _onSettingsChanged();
        SyncUiFromSettings();
    }

    private void StyleButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is string id)
        {
            _settings.CompanionId = id;
            SaveAndNotify();
        }
    }

    private void PreviewStateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is string name && Enum.TryParse<CatActionState>(name, out var state))
        {
            _previewSim.Agents[0].ForceState(state, _previewSim.Particles, _previewSettings.Scale);
        }
    }

    private void DesktopActionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is string name && Enum.TryParse<CatActionState>(name, out var state))
        {
            _desktopSimulation.TriggerAllState(state, _settings.Scale);
            _previewSim.Agents[0].ForceState(state, _previewSim.Particles, _previewSettings.Scale);
        }
    }

    private void ModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        if (ModeFollow.IsChecked == true) _settings.BehaviorMode = BehaviorMode.FollowCursor;
        else if (ModeZoomies.IsChecked == true) _settings.BehaviorMode = BehaviorMode.PlayfulZoomies;
        else if (ModeRoam.IsChecked == true) _settings.BehaviorMode = BehaviorMode.FreeRoam;
        else if (ModeAvoid.IsChecked == true) _settings.BehaviorMode = BehaviorMode.AvoidCursor;
        else if (ModeSit.IsChecked == true) _settings.BehaviorMode = BehaviorMode.SitAndWatch;
        SaveAndNotify();
    }

    private void CountRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        if (Count1.IsChecked == true) _settings.CompanionCount = 1;
        else if (Count2.IsChecked == true) _settings.CompanionCount = 2;
        else if (Count3.IsChecked == true) _settings.CompanionCount = 3;
        SaveAndNotify();
    }

    private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingUi || _settings == null || SizeValueLabel == null) return;
        _settings.Scale = Math.Round(e.NewValue, 2);
        SizeValueLabel.Text = $"{Math.Round(_settings.Scale * 100)}%";
        _settings.Save();
        _onSettingsChanged();
    }

    private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingUi || _settings == null || SpeedValueLabel == null) return;
        _settings.SpeedMultiplier = Math.Round(e.NewValue, 2);
        SpeedValueLabel.Text = $"{Math.Round(_settings.SpeedMultiplier * 100)}%";
        _settings.Save();
        _onSettingsChanged();
    }

    private void VoiceVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoadingUi || _settings == null || VoiceVolumeLabel == null) return;
        _settings.VoiceVolume = Math.Round(e.NewValue, 2);
        VoiceVolumeLabel.Text = _settings.IsVoiceMuted ? "Muted" : $"{Math.Round(_settings.VoiceVolume * 100)}%";
        _settings.Save();
        _onSettingsChanged();
    }

    private void MuteVoiceBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.IsVoiceMuted = !_settings.IsVoiceMuted;
        SaveAndNotify();
        if (!_settings.IsVoiceMuted)
        {
            CatVoiceEngine.Play(CatVoiceKind.Meow, ignoreCooldown: true);
        }
    }

    private void OptionCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        _settings.ShowCursorDot = ShowDotCheck.IsChecked == true;
        _settings.ShowPawPrints = ShowPawsCheck.IsChecked == true;
        _settings.ClickReactions = ClickReactCheck.IsChecked == true;
        _settings.DragCarryBehavior = DragCarryCheck.IsChecked == true;
        _settings.EnableIdleRatChase = IdleRatChaseCheck.IsChecked == true;
        _settings.Enable3DEffect = Enable3DCheck.IsChecked == true;
        _settings.IsVoiceMuted = MuteVoiceCheck.IsChecked == true;
        _settings.EnableStickerOutline = StickerOutlineCheck.IsChecked == true;
        _settings.AutoUpdateEnabled = AutoUpdateCheck.IsChecked == true;
        SaveAndNotify();
    }

    public void SetUpdateStatus(string status, bool showProgress, int progressPct, UpdateInfo? availableUpdate)
    {
        UpdateStatusText.Text = status;
        if (availableUpdate != null && availableUpdate.IsUpdateAvailable)
        {
            UpdateBanner.Visibility = Visibility.Visible;
            UpdateBannerText.Text = showProgress
                ? status
                : $"CatCursor {availableUpdate.TagName} is available! (Current: v{availableUpdate.CurrentVersion})";
            UpdateProgressBar.Visibility = showProgress ? Visibility.Visible : Visibility.Collapsed;
            UpdateProgressBar.Value = Math.Clamp(progressPct, 0, 100);
            InstallUpdateBtn.IsEnabled = !showProgress;
            InstallUpdateBtn.Content = showProgress ? "Updating..." : $"Install {availableUpdate.TagName}";
        }
        else
        {
            UpdateBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void CheckUpdatesBtn_Click(object sender, RoutedEventArgs e) => _onCheckUpdate();

    private void InstallUpdateBtn_Click(object sender, RoutedEventArgs e) => _onInstallUpdate();

    private void StartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        _settings.StartWithWindows = StartupCheck.IsChecked == true;
        StartupManager.SetEnabled(_settings.StartWithWindows);
        SaveAndNotify();
    }

    private void PetNowBtn_Click(object sender, RoutedEventArgs e)
    {
        _desktopSimulation.PetAll(_settings.Scale);
        _previewSim.Agents[0].ForceState(CatActionState.Purring, _previewSim.Particles, _previewSettings.Scale);
    }

    private void SpawnRatBtn_Click(object sender, RoutedEventArgs e)
    {
        _desktopSimulation.SpawnRat(_settings.Scale, manual: true);
        _previewSim.Agents[0].ForceState(CatActionState.Running, _previewSim.Particles, _previewSettings.Scale);
    }

    private void ToyActionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_desktopSimulation.ToyDot.IsDroppedToy)
            _desktopSimulation.RecallToy();
        else
            _onDropToy();

        SyncUiFromSettings();
    }

    private void NapNowBtn_Click(object sender, RoutedEventArgs e)
    {
        _desktopSimulation.TriggerAllState(CatActionState.Sleeping, _settings.Scale);
        _previewSim.Agents[0].ForceState(CatActionState.Sleeping, _previewSim.Particles, _previewSettings.Scale);
    }

    private void StretchNowBtn_Click(object sender, RoutedEventArgs e)
    {
        _desktopSimulation.TriggerAllState(CatActionState.Stretching, _settings.Scale);
        _previewSim.Agents[0].ForceState(CatActionState.Stretching, _previewSim.Particles, _previewSettings.Scale);
    }

    private void PauseToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.IsPaused = !_settings.IsPaused;
        SaveAndNotify();
    }

    private void HideToTrayBtn_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }
}
