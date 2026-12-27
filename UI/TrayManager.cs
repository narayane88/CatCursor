using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CatCursor.Engine;
using CatCursor.Models;
using CatCursor.Utilities;

namespace CatCursor.UI;

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly AppSettings _settings;
    private readonly CatSimulation _simulation;
    private readonly Action _openStudioAction;
    private readonly Action _settingsChangedAction;
    private readonly Action _dropToyAction;
    private readonly Action _checkUpdateAction;
    private readonly Func<string?> _getPendingUpdateTag;
    private readonly Action _exitAction;
    private Icon? _customIcon;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public TrayManager(
        AppSettings settings,
        CatSimulation simulation,
        Action openStudioAction,
        Action settingsChangedAction,
        Action dropToyAction,
        Action checkUpdateAction,
        Func<string?> getPendingUpdateTag,
        Action exitAction)
    {
        _settings = settings;
        _simulation = simulation;
        _openStudioAction = openStudioAction;
        _settingsChangedAction = settingsChangedAction;
        _dropToyAction = dropToyAction;
        _checkUpdateAction = checkUpdateAction;
        _getPendingUpdateTag = getPendingUpdateTag;
        _exitAction = exitAction;

        _customIcon = CreateCatTrayIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _customIcon,
            Text = "CatCursor — Desktop Companion",
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => _openStudioAction();
        RebuildMenu();
    }

    public void RebuildMenu()
    {
        var menu = new ContextMenuStrip();

        var openItem = new ToolStripMenuItem("Open CatCursor Studio...")
        {
            Font = new Font(menu.Font, FontStyle.Bold)
        };
        openItem.Click += (_, _) => _openStudioAction();
        menu.Items.Add(openItem);

        var pendingTag = _getPendingUpdateTag();
        var updateItem = new ToolStripMenuItem(pendingTag != null ? $"Install Update ({pendingTag}) Now!" : "Check for Updates...");
        if (pendingTag != null) updateItem.Font = new Font(menu.Font, FontStyle.Bold);
        updateItem.Click += (_, _) => _checkUpdateAction();
        menu.Items.Add(updateItem);

        menu.Items.Add(new ToolStripSeparator());

        // Quick Actions
        var petItem = new ToolStripMenuItem("Pet Cat (Purr!)");
        petItem.Click += (_, _) => _simulation.PetAll(_settings.Scale);
        menu.Items.Add(petItem);

        var ratItem = new ToolStripMenuItem("Spawn Tom & Jerry Rat!");
        ratItem.Click += (_, _) => _simulation.SpawnRat(_settings.Scale, manual: true);
        menu.Items.Add(ratItem);

        var tricksMenu = new ToolStripMenuItem("Do an Action");
        AddActionItem(tricksMenu, "Paw Slap!", CatActionState.SlapHand);
        AddActionItem(tricksMenu, "Rapid Bap-Bap!", CatActionState.RapidSlap);
        AddActionItem(tricksMenu, "Acrobatic Backflip", CatActionState.Backflip);
        AddActionItem(tricksMenu, "Startled Boing Jump", CatActionState.StartledJump);
        AddActionItem(tricksMenu, "Playful Roll Over", CatActionState.RollOver);
        AddActionItem(tricksMenu, "Meow~", CatActionState.Meow);
        AddActionItem(tricksMenu, "Big Stretch", CatActionState.Stretching);
        AddActionItem(tricksMenu, "Take a Nap", CatActionState.Sleeping);
        menu.Items.Add(tricksMenu);

        var toyItem = new ToolStripMenuItem(_simulation.ToyDot.IsDroppedToy ? "Recall Toy Dot to Cursor" : "Drop Bouncing Toy Dot");
        toyItem.Click += (_, _) =>
        {
            if (_simulation.ToyDot.IsDroppedToy)
                _simulation.RecallToy();
            else
                _dropToyAction();
            RebuildMenu();
        };
        menu.Items.Add(toyItem);

        menu.Items.Add(new ToolStripSeparator());

        // Companion Selector Submenu
        var styleMenu = new ToolStripMenuItem("Companion Style");
        foreach (var style in CompanionStyle.All)
        {
            var item = new ToolStripMenuItem(style.Name)
            {
                Checked = string.Equals(_settings.CompanionId, style.Id, StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) =>
            {
                _settings.CompanionId = style.Id;
                _settings.Save();
                _settingsChangedAction();
                RebuildMenu();
            };
            styleMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(styleMenu);

        // Behavior Mode Submenu
        var modeMenu = new ToolStripMenuItem("Behavior Mode");
        AddModeItem(modeMenu, "Follow Cursor", BehaviorMode.FollowCursor);
        AddModeItem(modeMenu, "Playful Zoomies", BehaviorMode.PlayfulZoomies);
        AddModeItem(modeMenu, "Free Roam Desktop", BehaviorMode.FreeRoam);
        AddModeItem(modeMenu, "Shy", BehaviorMode.AvoidCursor);
        AddModeItem(modeMenu, "Sit & Watch Cursor", BehaviorMode.SitAndWatch);
        menu.Items.Add(modeMenu);

        // Size Submenu
        var sizeMenu = new ToolStripMenuItem("Size");
        AddSizeItem(sizeMenu, "Small (75%)", 0.75);
        AddSizeItem(sizeMenu, "Medium (100%)", 1.0);
        AddSizeItem(sizeMenu, "Large (135%)", 1.35);
        AddSizeItem(sizeMenu, "Extra Large (170%)", 1.7);
        menu.Items.Add(sizeMenu);

        // Effects Submenu
        var effectsMenu = new ToolStripMenuItem("Extras");
        var dotToggle = new ToolStripMenuItem("Show Black Dot Cursor Buddy") { Checked = _settings.ShowCursorDot };
        dotToggle.Click += (_, _) => { _settings.ShowCursorDot = !_settings.ShowCursorDot; SaveAndRefresh(); };
        effectsMenu.DropDownItems.Add(dotToggle);

        var pawToggle = new ToolStripMenuItem("Show Paw Print Trail") { Checked = _settings.ShowPawPrints };
        pawToggle.Click += (_, _) => { _settings.ShowPawPrints = !_settings.ShowPawPrints; SaveAndRefresh(); };
        effectsMenu.DropDownItems.Add(pawToggle);

        var clickToggle = new ToolStripMenuItem("Left/Right Click Slap & Tricks") { Checked = _settings.ClickReactions };
        clickToggle.Click += (_, _) => { _settings.ClickReactions = !_settings.ClickReactions; SaveAndRefresh(); };
        effectsMenu.DropDownItems.Add(clickToggle);

        var dragToggle = new ToolStripMenuItem("Pull Dragged Windows Like a Kitten") { Checked = _settings.DragCarryBehavior };
        dragToggle.Click += (_, _) => { _settings.DragCarryBehavior = !_settings.DragCarryBehavior; SaveAndRefresh(); };
        effectsMenu.DropDownItems.Add(dragToggle);

        var ratToggle = new ToolStripMenuItem("Tom & Jerry Rat Chase When Idle") { Checked = _settings.EnableIdleRatChase };
        ratToggle.Click += (_, _) => { _settings.EnableIdleRatChase = !_settings.EnableIdleRatChase; SaveAndRefresh(); };
        effectsMenu.DropDownItems.Add(ratToggle);

        var effect3DToggle = new ToolStripMenuItem("3D Plush Shading & Glossy Eyes") { Checked = _settings.Enable3DEffect };
        effect3DToggle.Click += (_, _) => { _settings.Enable3DEffect = !_settings.Enable3DEffect; SaveAndRefresh(); };
        effectsMenu.DropDownItems.Add(effect3DToggle);

        var stickerToggle = new ToolStripMenuItem("White Sticker Outline") { Checked = _settings.EnableStickerOutline };
        stickerToggle.Click += (_, _) => { _settings.EnableStickerOutline = !_settings.EnableStickerOutline; SaveAndRefresh(); };
        effectsMenu.DropDownItems.Add(stickerToggle);

        menu.Items.Add(effectsMenu);

        menu.Items.Add(new ToolStripSeparator());

        var muteItem = new ToolStripMenuItem("Mute Cat Voice") { Checked = _settings.IsVoiceMuted };
        muteItem.Click += (_, _) =>
        {
            _settings.IsVoiceMuted = !_settings.IsVoiceMuted;
            SaveAndRefresh();
        };
        menu.Items.Add(muteItem);

        var startupItem = new ToolStripMenuItem("Start with Windows") { Checked = _settings.StartWithWindows };
        startupItem.Click += (_, _) =>
        {
            _settings.StartWithWindows = !_settings.StartWithWindows;
            StartupManager.SetEnabled(_settings.StartWithWindows);
            SaveAndRefresh();
        };
        menu.Items.Add(startupItem);

        var pauseItem = new ToolStripMenuItem(_settings.IsPaused ? "Resume Companion" : "Pause / Hide Companion");
        pauseItem.Click += (_, _) =>
        {
            _settings.IsPaused = !_settings.IsPaused;
            SaveAndRefresh();
        };
        menu.Items.Add(pauseItem);

        menu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem("Exit CatCursor");
        exitItem.Click += (_, _) => _exitAction();
        menu.Items.Add(exitItem);

        var old = _notifyIcon.ContextMenuStrip;
        _notifyIcon.ContextMenuStrip = menu;
        if (old != null)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    try { old.Dispose(); } catch { }
                }));
        }
    }

    private void AddActionItem(ToolStripMenuItem parent, string label, CatActionState state)
    {
        var item = new ToolStripMenuItem(label);
        item.Click += (_, _) => _simulation.TriggerAllState(state, _settings.Scale);
        parent.DropDownItems.Add(item);
    }

    private void AddModeItem(ToolStripMenuItem parent, string label, BehaviorMode mode)
    {
        var item = new ToolStripMenuItem(label) { Checked = _settings.BehaviorMode == mode };
        item.Click += (_, _) =>
        {
            _settings.BehaviorMode = mode;
            SaveAndRefresh();
        };
        parent.DropDownItems.Add(item);
    }

    private void AddSizeItem(ToolStripMenuItem parent, string label, double scale)
    {
        var item = new ToolStripMenuItem(label) { Checked = Math.Abs(_settings.Scale - scale) < 0.08 };
        item.Click += (_, _) =>
        {
            _settings.Scale = scale;
            SaveAndRefresh();
        };
        parent.DropDownItems.Add(item);
    }

    private void SaveAndRefresh()
    {
        _settings.Save();
        _settingsChangedAction();
        RebuildMenu();
    }

    private static Icon CreateCatTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var path = new GraphicsPath();
            // Cute black cat head with pointy ears
            path.AddPolygon([
                new PointF(6, 15),
                new PointF(7, 4),
                new PointF(14, 10),
                new PointF(18, 10),
                new PointF(25, 4),
                new PointF(26, 15),
                new PointF(25, 24),
                new PointF(16, 28),
                new PointF(7, 24)
            ]);

            using var whitePen = new Pen(Color.White, 4.5f) { LineJoin = LineJoin.Round };
            g.DrawPath(whitePen, path);
            using var blackBrush = new SolidBrush(Color.FromArgb(14, 14, 18));
            g.FillPath(blackBrush, path);

            // Iconic golden ring eyes!
            using var goldPen = new Pen(Color.FromArgb(236, 172, 38), 2.1f);
            g.DrawEllipse(goldPen, 9.5f, 15.0f, 5.2f, 5.8f);
            g.DrawEllipse(goldPen, 17.5f, 15.0f, 5.2f, 5.8f);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void ShowBalloon(string title, string message)
    {
        _notifyIcon.ShowBalloonTip(2500, title, message, ToolTipIcon.None);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _customIcon?.Dispose();
    }
}
