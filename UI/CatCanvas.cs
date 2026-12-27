using System.Windows;
using System.Windows.Media;
using CatCursor.Engine;
using CatCursor.Models;
using CatCursor.Rendering;

namespace CatCursor.UI;

public sealed class CatCanvas : FrameworkElement
{
    public CatSimulation? Simulation { get; set; }
    public AppSettings? Settings { get; set; }

    public CatCanvas()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (Simulation == null || Settings == null) return;
        if (Settings.IsPaused) return;

        double dpiScale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        CatRenderer.RenderScene(drawingContext, Simulation, Settings, dpiScale);
    }
}
