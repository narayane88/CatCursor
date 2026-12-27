using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CatCursor.Engine;
using CatCursor.Models;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;

namespace CatCursor.Rendering;

public static class CatRenderer
{
    private static readonly SolidColorBrush WhiteBrush = CreateUncachedBrush(Colors.White);
    private static readonly SolidColorBrush ShadowDarkBrush = CreateUncachedBrush(WpfColor.FromArgb(46, 0, 0, 0));
    private static readonly SolidColorBrush ShadowSoftBrush = CreateUncachedBrush(WpfColor.FromArgb(24, 0, 0, 0));
    private static readonly SolidColorBrush TearFlapShadowBrush = CreateUncachedBrush(WpfColor.FromArgb(72, 0, 0, 0));
    private static readonly RadialGradientBrush TearVoidBrush = CreateTearVoidBrush();
    private static readonly LinearGradientBrush TearLeftFlapBrush = CreateTearFlapBrush(leftSide: true);
    private static readonly LinearGradientBrush TearRightFlapBrush = CreateTearFlapBrush(leftSide: false);
    private static readonly Typeface ParticleTypeface = new(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    // Zero-allocation caches for brushes, pens, and ground shadows so 35fps rendering never triggers GC hitches!
    private static readonly Dictionary<uint, SolidColorBrush> BrushCache = new();
    private static readonly Dictionary<(uint ColorKey, int ThicknessTenths), WpfPen> PenCache = new();
    private static readonly Dictionary<byte, RadialGradientBrush> ShadowCache = new();
    private static readonly Dictionary<uint, RadialGradientBrush> Highlight3DCache = new();
    private static readonly Dictionary<uint, RadialGradientBrush> Iris3DCache = new();

    // Thread-safe flag synced per RenderScene call for 3D plush volumetric shading!
    private static bool _active3DEffect = true;

    public static void Set3DEffect(bool enabled) => _active3DEffect = enabled;

    private static RadialGradientBrush Get3DHighlightBrush(byte alpha, bool warmWhite = true)
    {
        uint key = ((uint)alpha << 1) | (warmWhite ? 1u : 0u);
        if (Highlight3DCache.TryGetValue(key, out var cached)) return cached;

        var c0 = warmWhite ? WpfColor.FromArgb(alpha, 255, 253, 248) : WpfColor.FromArgb(alpha, 12, 14, 24);
        var c1 = warmWhite ? WpfColor.FromArgb(0, 255, 253, 248) : WpfColor.FromArgb(0, 12, 14, 24);
        var b = new RadialGradientBrush(c0, c1);
        b.Freeze();
        Highlight3DCache[key] = b;
        return b;
    }

    private static RadialGradientBrush Get3DIrisBrush(WpfColor irisColor)
    {
        uint key = PackColor(irisColor);
        if (Iris3DCache.TryGetValue(key, out var cached)) return cached;

        var lighter = WpfColor.FromArgb(255,
            (byte)Math.Min(255, irisColor.R + 68),
            (byte)Math.Min(255, irisColor.G + 68),
            (byte)Math.Min(255, irisColor.B + 68));
        var darker = WpfColor.FromArgb(255,
            (byte)(irisColor.R * 0.56),
            (byte)(irisColor.G * 0.56),
            (byte)(irisColor.B * 0.56));

        var g = new RadialGradientBrush
        {
            GradientOrigin = new WpfPoint(0.42, 0.65),
            Center = new WpfPoint(0.5, 0.5),
            RadiusX = 0.55,
            RadiusY = 0.55
        };
        g.GradientStops.Add(new GradientStop(lighter, 0.0));
        g.GradientStops.Add(new GradientStop(irisColor, 0.58));
        g.GradientStops.Add(new GradientStop(darker, 1.0));
        g.Freeze();
        Iris3DCache[key] = g;
        return g;
    }

    private static SolidColorBrush CreateUncachedBrush(WpfColor color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private static RadialGradientBrush CreateTearVoidBrush()
    {
        var b = new RadialGradientBrush(
            WpfColor.FromRgb(10, 12, 22),
            WpfColor.FromRgb(26, 30, 48))
        {
            Center = new WpfPoint(0.5, 0.45),
            GradientOrigin = new WpfPoint(0.5, 0.45),
            RadiusX = 0.72,
            RadiusY = 0.72
        };
        b.Freeze();
        return b;
    }

    private static LinearGradientBrush CreateTearFlapBrush(bool leftSide)
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new WpfPoint(0, 0.5),
            EndPoint = new WpfPoint(1, 0.5)
        };
        if (leftSide)
        {
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(216, 222, 234), 0.0));
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(252, 253, 255), 0.42));
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(210, 217, 231), 0.84));
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(176, 185, 204), 1.0));
        }
        else
        {
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(176, 185, 204), 0.0));
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(210, 217, 231), 0.16));
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(252, 253, 255), 0.58));
            b.GradientStops.Add(new GradientStop(WpfColor.FromRgb(216, 222, 234), 1.0));
        }
        b.Freeze();
        return b;
    }

    private static uint PackColor(WpfColor c)
    {
        // Quantize alpha to steps of 8 for fading particles so cache stays tiny (< 200 entries forever)
        byte qa = c.A >= 248 ? (byte)255 : (byte)(c.A & 0xF8);
        return ((uint)qa << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
    }

    private static SolidColorBrush CreateFrozenBrush(WpfColor color)
    {
        uint key = PackColor(color);
        if (BrushCache.TryGetValue(key, out var cached)) return cached;

        if (BrushCache.Count > 512) BrushCache.Clear();
        byte qa = (byte)(key >> 24);
        var b = new SolidColorBrush(WpfColor.FromArgb(qa, color.R, color.G, color.B));
        b.Freeze();
        BrushCache[key] = b;
        return b;
    }

    private static WpfPen CreateFrozenPen(WpfColor color, double thickness)
    {
        uint cKey = PackColor(color);
        int tKey = (int)Math.Round(thickness * 10.0);
        var key = (cKey, tKey);
        if (PenCache.TryGetValue(key, out var cached)) return cached;

        if (PenCache.Count > 512) PenCache.Clear();
        var p = new WpfPen(CreateFrozenBrush(color), tKey / 10.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        PenCache[key] = p;
        return p;
    }

    private static RadialGradientBrush GetShadowBrush(byte alpha)
    {
        byte qa = (byte)(alpha & 0xF8);
        if (ShadowCache.TryGetValue(qa, out var cached)) return cached;

        var radial = new RadialGradientBrush(
            WpfColor.FromArgb(qa, 0, 0, 0),
            WpfColor.FromArgb(0, 0, 0, 0));
        radial.Freeze();
        ShadowCache[qa] = radial;
        return radial;
    }

    public static void RenderScene(
        DrawingContext dc,
        CatSimulation simulation,
        AppSettings settings,
        double dpiScale = 1.0)
    {
        _active3DEffect = settings.Enable3DEffect;

        // 1. Render background particles (paw prints & dust) beneath cats
        foreach (var p in simulation.Particles)
        {
            if (p.Kind == ParticleKind.PawPrint || p.Kind == ParticleKind.DustPuff)
            {
                DrawParticle(dc, p, settings.EnableStickerOutline, dpiScale);
            }
        }

        // 2. Render the signature Black Dot toy / cursor dot
        if (settings.ShowCursorDot || simulation.ToyDot.IsDroppedToy)
        {
            var primaryStyle = simulation.Agents.Count > 0
                ? simulation.Agents[0].Style
                : CompanionStyle.GetById(settings.CompanionId);
            DrawToyDot(dc, simulation.ToyDot, primaryStyle, settings.Scale, settings.EnableStickerOutline, dpiScale);
        }

        // 2.2 Render classic arched Tom & Jerry Mouse Hole when active!
        if (simulation.Hole.Active)
        {
            DrawMouseHole(dc, simulation.Hole, simulation.Rat, settings.Scale, settings.EnableStickerOutline, dpiScale);
        }

        // 2.5 Render cheeky Tom & Jerry cartoon rat when running outside the hole!
        if (simulation.Rat.Active && (simulation.Rat.Phase == RatPhase.Chasing || simulation.Rat.Phase == RatPhase.DashingToHole))
        {
            DrawCartoonRat(dc, simulation.Rat, settings.Scale, settings.EnableStickerOutline, dpiScale);
        }

        // 3. Render companions sorted by Y so lower ones overlap naturally
        var ordered = simulation.Agents.OrderBy(a => a.Y);
        foreach (var agent in ordered)
        {
            DrawAgent(dc, agent, settings.Scale, settings.EnableStickerOutline, dpiScale);
        }

        // 4. Render foreground particles (hearts, Zzz, sparkles, alert !)
        foreach (var p in simulation.Particles)
        {
            if (p.Kind != ParticleKind.PawPrint && p.Kind != ParticleKind.DustPuff)
            {
                DrawParticle(dc, p, settings.EnableStickerOutline, dpiScale);
            }
        }
    }

    private static double SnapPx(double dip, double dpiScale)
    {
        double s = dpiScale > 0.5 ? dpiScale : 1.0;
        return Math.Round(dip * s) / s;
    }

    /// <summary>
    /// Computes a clean, normal-thickness white sticker border (~2.4-2.8px on screen)
    /// that stays slim and balanced across all cat sizes instead of looking broad.
    /// </summary>
    private static double StickerMargin(double scale)
    {
        double s = Math.Max(0.45, scale);
        return Math.Clamp(2.55 / Math.Pow(s, 0.85), 1.35, 3.0);
    }

    private static double BodyOutlineWidth(double scale) => StickerMargin(scale) * 2.0;
    private static double StrokeOutlineWidth(double baseStroke, double scale) => baseStroke + StickerMargin(scale) * 2.0;

    public static void DrawToyDot(
        DrawingContext dc,
        ToyDot dot,
        CompanionStyle style,
        double scale,
        bool stickerOutline,
        double dpiScale = 1.0)
    {
        double squashX = 1.0 + dot.Squash * 0.45;
        double squashY = 1.0 - dot.Squash * 0.35;
        double pulse = dot.IsDroppedToy ? 1.0 + Math.Sin(dot.PulsePhase) * 0.05 : 1.0;

        // Cursor follower dot ALWAYS stays sleek and small so it never covers important UI or text!
        double innerR = dot.IsDroppedToy ? 5.2 * Math.Clamp(scale, 0.75, 1.35) * pulse : 3.2;
        double borderPx = stickerOutline ? (dot.IsDroppedToy ? 2.1 : 1.7) : 0.0;
        double outerR = innerR + borderPx;
        double sx = SnapPx(dot.X, dpiScale);
        double sy = SnapPx(dot.Y, dpiScale);

        // Subtle soft ground shadow
        dc.DrawEllipse(
            ShadowSoftBrush,
            null,
            new WpfPoint(sx + 0.6, sy + outerR * 0.75),
            outerR * 0.85 * squashX,
            outerR * 0.30);

        dc.PushTransform(new TranslateTransform(sx, sy));
        dc.PushTransform(new ScaleTransform(squashX, squashY));

        if (stickerOutline)
        {
            dc.DrawEllipse(WhiteBrush, null, new WpfPoint(0, 0), outerR, outerR);
        }

        dc.DrawEllipse(CreateFrozenBrush(style.DotColor), null, new WpfPoint(0, 0), innerR, innerR);

        // Tiny subtle sheen if dropped toy
        if (dot.IsDroppedToy)
        {
            dc.DrawEllipse(
                CreateFrozenBrush(WpfColor.FromArgb(90, 255, 255, 255)),
                null,
                new WpfPoint(-innerR * 0.32, -innerR * 0.32),
                innerR * 0.24,
                innerR * 0.18);
        }

        dc.Pop();
        dc.Pop();
    }

    // =========================================================================
    // ANIMATED SCREEN TEAR PORTAL (Jagged rip slit -> Curled torn flaps -> Rat!)
    // =========================================================================
    public static void DrawMouseHole(
        DrawingContext dc,
        MouseHole hole,
        CartoonRat rat,
        double scale,
        bool stickerOutline,
        double dpiScale = 1.0)
    {
        double slit = Math.Clamp(hole.SlitProgress, 0.0, 1.0);
        if (slit <= 0.01) return;

        double open = Math.Clamp(hole.OpenScale, 0.0, 1.15);
        double openUnit = Math.Min(1.0, open);
        double hx = SnapPx(hole.X, dpiScale);
        double hy = SnapPx(hole.Y, dpiScale);

        const int segs = 12;
        const double topY = -64.0;
        const double fullBottomY = 12.0;
        double activeBottomY = topY + (fullBottomY - topY) * slit;

        // Deterministic jagged rip vertices:
        // - At open ≈ 0: crisp narrow jagged crack slicing down the screen
        // - As open -> 1: smooth inner fold creases open the void, while the jagged torn teeth peel OUTWARD!
        Span<double> vy = stackalloc double[segs + 1];
        Span<double> seamX = stackalloc double[segs + 1];
        Span<double> foldL = stackalloc double[segs + 1];
        Span<double> foldR = stackalloc double[segs + 1];
        Span<double> outerL = stackalloc double[segs + 1];
        Span<double> outerR = stackalloc double[segs + 1];

        for (int i = 0; i <= segs; i++)
        {
            double t = (double)i / segs;
            vy[i] = topY + (activeBottomY - topY) * t;

            double h1 = Math.Sin(hole.Seed * 0.173 + i * 2.513);
            double h2 = Math.Cos(hole.Seed * 0.311 + i * 3.817);
            double zig = (i & 1) == 0 ? 1.0 : -1.0;

            bool isTip = i == 0 || i == segs;
            bool isCrackZone = i <= 1 || i >= segs - 1;

            // Unpeeled jagged crack centerline (stays visible at tips and when slit is closed)
            seamX[i] = isTip ? 0.0 : zig * (2.2 + Math.Abs(h1) * 2.8);

            // Smooth inner fold bell (zero at tips, subtle near crack zones, wide across middle)
            double rawSin = Math.Sin(t * Math.PI);
            double foldBell = isTip ? 0.0 : Math.Pow(Math.Max(0.0, rawSin), 0.78);
            double peelBell = isCrackZone ? 0.0 : Math.Pow(Math.Max(0.0, Math.Sin(((t - 0.08) / 0.84) * Math.PI)), 0.65);

            // Opening width along the smooth inner fold crease
            double slitHalfW = isTip ? 0.0 : (0.95 + 0.85 * Math.Abs(h2)) * foldBell;
            double openHalfW = 19.5 * open * foldBell;
            double halfW = slitHalfW + openHalfW;

            // Subtle organic flutter along peeled edges when open
            double flutter = Math.Sin(hole.AnimTime * 4.4 + i * 0.9) * 0.7 * openUnit * peelBell;

            // Inner fold crease stays clean & slightly organic (blends to jagged crack at tips & when closed)
            double seamBlend = isCrackZone ? 1.0 : (1.0 - openUnit * 0.82);
            double center = seamX[i] * seamBlend;
            double microOrganic = isTip ? 0.0 : h2 * 1.1 * openUnit * foldBell;

            foldL[i] = center - halfW + microOrganic;
            foldR[i] = center + halfW + microOrganic;

            // Curled-back jagged OUTER edge! Complementary teeth (like two halves of a real torn sheet!)
            double flapSpan = 17.5 * open * peelBell;
            double jaggedTooth = isCrackZone ? 0.0 : (zig * (4.2 + Math.Abs(h1) * 4.6) + h2 * 2.0) * openUnit;

            outerL[i] = foldL[i] - Math.Max(isCrackZone ? 0.0 : 3.0 * openUnit, flapSpan + jaggedTooth) + flutter;
            outerR[i] = foldR[i] + Math.Max(isCrackZone ? 0.0 : 3.0 * openUnit, flapSpan - jaggedTooth) - flutter;
        }

        // Build deep backstage void opening geometry
        var voidGeo = new StreamGeometry();
        using (var ctx = voidGeo.Open())
        {
            ctx.BeginFigure(new WpfPoint(foldL[0], vy[0]), true, true);
            for (int i = 1; i <= segs; i++)
                ctx.LineTo(new WpfPoint(foldL[i], vy[i]), true, false);
            for (int i = segs - 1; i >= 0; i--)
                ctx.LineTo(new WpfPoint(foldR[i], vy[i]), true, false);
        }
        voidGeo.Freeze();

        // Build physically accurate curled-back paper flaps:
        // smooth inner hinge crease (foldL/foldR) + dramatic jagged torn outer edge (outerL/outerR)!
        StreamGeometry? leftFlapGeo = null;
        StreamGeometry? rightFlapGeo = null;
        if (open > 0.06)
        {
            leftFlapGeo = new StreamGeometry();
            using (var ctx = leftFlapGeo.Open())
            {
                ctx.BeginFigure(new WpfPoint(foldL[1], vy[1]), true, true);
                for (int i = 2; i <= segs - 1; i++)
                    ctx.LineTo(new WpfPoint(foldL[i], vy[i]), true, true);
                for (int i = segs - 2; i >= 2; i--)
                    ctx.LineTo(new WpfPoint(outerL[i], vy[i]), true, false);
                ctx.LineTo(new WpfPoint(foldL[1], vy[1]), true, false);
            }
            leftFlapGeo.Freeze();

            rightFlapGeo = new StreamGeometry();
            using (var ctx = rightFlapGeo.Open())
            {
                ctx.BeginFigure(new WpfPoint(foldR[1], vy[1]), true, true);
                for (int i = 2; i <= segs - 1; i++)
                    ctx.LineTo(new WpfPoint(foldR[i], vy[i]), true, true);
                for (int i = segs - 2; i >= 2; i--)
                    ctx.LineTo(new WpfPoint(outerR[i], vy[i]), true, false);
                ctx.LineTo(new WpfPoint(foldR[1], vy[1]), true, false);
            }
            rightFlapGeo.Freeze();
        }

        dc.PushTransform(new TranslateTransform(hx, hy));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.PushTransform(new RotateTransform(hole.TiltDeg, 0, -26));

        // 1. Cast jagged 3D drop shadow underneath the curled-back screen flaps onto the desktop
        if (leftFlapGeo != null && rightFlapGeo != null)
        {
            dc.PushTransform(new TranslateTransform(-3.4 * openUnit, 3.0 * openUnit));
            dc.DrawGeometry(TearFlapShadowBrush, null, leftFlapGeo);
            dc.Pop();

            dc.PushTransform(new TranslateTransform(3.6 * openUnit, 3.0 * openUnit));
            dc.DrawGeometry(TearFlapShadowBrush, null, rightFlapGeo);
            dc.Pop();
        }

        // 2. Thin bright fiber glow along fresh narrow slit so Stage 1 crack reads vividly on dark desktops too!
        if (open < 0.25)
        {
            byte slitGlowAlpha = (byte)Math.Clamp((1.0 - open / 0.25) * 210, 0, 210);
            var slitHaloPen = CreateFrozenPen(WpfColor.FromArgb(slitGlowAlpha, 240, 245, 255), 3.0);
            dc.DrawGeometry(null, slitHaloPen, voidGeo);
        }

        // 3. Deep dark backstage void behind the torn desktop screen
        dc.DrawGeometry(TearVoidBrush, null, voidGeo);

        // Subtle behind-the-screen backstage grid lines + inner depth rim (clipped inside void!)
        dc.PushClip(voidGeo);
        if (open > 0.12)
        {
            var gridPen = CreateFrozenPen(WpfColor.FromArgb(36, 98, 128, 185), 0.85);
            for (double gx = -24; gx <= 24; gx += 8)
                dc.DrawLine(gridPen, new WpfPoint(gx, topY), new WpfPoint(gx, fullBottomY));
            for (double gy = topY; gy <= fullBottomY; gy += 8)
                dc.DrawLine(gridPen, new WpfPoint(-28, gy), new WpfPoint(28, gy));
        }

        // 4. Rat peeking out / giggling from behind the torn screen!
        if (rat.Active && open > 0.35 && (rat.Phase == RatPhase.PeekingOut || rat.Phase == RatPhase.GigglingInHole))
        {
            bool giggling = rat.Phase == RatPhase.GigglingInHole;
            double emerge = giggling ? 1.0 : Math.Clamp(rat.PhaseTimer / 0.34, 0.0, 1.0);
            double emergeEase = 1.0 - Math.Pow(1.0 - emerge, 3.0);
            double bounce = giggling ? Math.Abs(Math.Sin(rat.RunPhase)) * 3.2 : Math.Sin(rat.RunPhase) * 1.4;
            double peekY = -24.5 + (1.0 - emergeEase) * 28.0 - bounce;
            double headScale = 0.80 + 0.20 * emergeEase;

            dc.PushTransform(new TranslateTransform(0, peekY));
            dc.PushTransform(new ScaleTransform(headScale, headScale));

            var ratCoat = CreateFrozenBrush(WpfColor.FromRgb(126, 118, 138));
            var ratPink = CreateFrozenBrush(WpfColor.FromRgb(242, 154, 178));

            // Big cute round Jerry ears peeking through the torn screen
            dc.DrawEllipse(ratCoat, null, new WpfPoint(-8.8, -7.8), 5.8, 5.8);
            dc.DrawEllipse(ratPink, null, new WpfPoint(-8.8, -7.6), 3.4, 3.4);
            dc.DrawEllipse(ratCoat, null, new WpfPoint(8.8, -7.8), 5.8, 5.8);
            dc.DrawEllipse(ratPink, null, new WpfPoint(8.8, -7.6), 3.4, 3.4);

            // Round peeking Jerry head
            dc.DrawEllipse(ratCoat, null, new WpfPoint(0, 0), 9.8, 8.5);

            if (giggling)
            {
                // Mischievous giggling ^ ^ eyes!
                var gEye = CreateFrozenPen(WpfColor.FromRgb(250, 212, 72), 1.65);
                dc.DrawGeometry(null, gEye, BuildQuadraticCurve(new WpfPoint(-5.4, -0.5), new WpfPoint(-3.5, -3.3), new WpfPoint(-1.6, -0.5)));
                dc.DrawGeometry(null, gEye, BuildQuadraticCurve(new WpfPoint(1.6, -0.5), new WpfPoint(3.5, -3.3), new WpfPoint(5.4, -0.5)));
            }
            else
            {
                // Bright mischievous peeking eyes!
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(20, 20, 26)), null, new WpfPoint(-3.7, -1.5), 2.2, 2.5);
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(-4.2, -2.3), 0.9, 0.9);
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(20, 20, 26)), null, new WpfPoint(3.7, -1.5), 2.2, 2.5);
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(3.2, -2.3), 0.9, 0.9);
            }

            // Cute twitchy pink nose & tiny whiskers
            dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(240, 118, 148)), null, new WpfPoint(0, 2.9), 2.1, 1.55);
            var wPen = CreateFrozenPen(WpfColor.FromRgb(64, 60, 74), 0.85);
            dc.DrawLine(wPen, new WpfPoint(-5.5, 2.4), new WpfPoint(-11.5, 0.8));
            dc.DrawLine(wPen, new WpfPoint(-5.5, 3.5), new WpfPoint(-11.5, 4.4));
            dc.DrawLine(wPen, new WpfPoint(5.5, 2.4), new WpfPoint(11.5, 0.8));
            dc.DrawLine(wPen, new WpfPoint(5.5, 3.5), new WpfPoint(11.5, 4.4));

            // Tiny Swiss cheese held out front when teasing!
            if (rat.CarryingCheese && !giggling)
            {
                var cheese = BuildTriangle(new WpfPoint(-8.5, 10.5), new WpfPoint(-1.5, 4.2), new WpfPoint(3.8, 10.5));
                dc.DrawGeometry(CreateFrozenBrush(WpfColor.FromRgb(248, 202, 68)), CreateFrozenPen(WpfColor.FromRgb(208, 148, 24), 0.9), cheese);
            }

            dc.Pop();
            dc.Pop();
        }

        // Inner dark rim along torn opening for crisp sunken depth
        dc.DrawGeometry(null, CreateFrozenPen(WpfColor.FromArgb(165, 4, 5, 10), 3.4), voidGeo);
        dc.Pop(); // End voidGeo clip

        // 5. Curled-back 3D jagged torn screen flaps on left and right sides
        if (leftFlapGeo != null && rightFlapGeo != null)
        {
            if (stickerOutline)
            {
                var subtleRim = CreateFrozenPen(WpfColor.FromArgb(120, 255, 255, 255), 1.6);
                dc.DrawGeometry(null, subtleRim, leftFlapGeo);
                dc.DrawGeometry(null, subtleRim, rightFlapGeo);
            }

            var flapEdgePen = CreateFrozenPen(WpfColor.FromRgb(124, 132, 152), 1.1);
            dc.DrawGeometry(TearLeftFlapBrush, flapEdgePen, leftFlapGeo);
            dc.DrawGeometry(TearRightFlapBrush, flapEdgePen, rightFlapGeo);

            // Crisp bright paper-fold highlight curving just outside each fold crease
            var creaseHighlightPen = CreateFrozenPen(WpfColor.FromArgb(200, 255, 255, 255), 1.15);
            for (int i = 2; i < segs - 2; i++)
            {
                dc.DrawLine(creaseHighlightPen, new WpfPoint(foldL[i] - 2.2 * openUnit, vy[i]), new WpfPoint(foldL[i + 1] - 2.2 * openUnit, vy[i + 1]));
                dc.DrawLine(creaseHighlightPen, new WpfPoint(foldR[i] + 2.2 * openUnit, vy[i]), new WpfPoint(foldR[i + 1] + 2.2 * openUnit, vy[i + 1]));
            }

            // Crisp dark crack extensions at the very top & bottom rip ends
            var tipCrackPen = CreateFrozenPen(WpfColor.FromRgb(20, 22, 34), 1.6);
            dc.DrawLine(tipCrackPen, new WpfPoint(foldL[0], vy[0]), new WpfPoint(foldL[1], vy[1]));
            dc.DrawLine(tipCrackPen, new WpfPoint(foldL[segs - 1], vy[segs - 1]), new WpfPoint(foldL[segs], vy[segs]));
        }

        // 6. Active tearing-tip energy spark & stress fracture lines during Stage A slit rip!
        if (!hole.Closing && slit < 0.98)
        {
            double tipX = (foldL[segs] + foldR[segs]) * 0.5;
            double tipY = vy[segs];
            double sparkR = 5.5 + Math.Sin(hole.AnimTime * 35.0) * 1.8;

            dc.PushTransform(new TranslateTransform(tipX, tipY));
            dc.DrawGeometry(CreateFrozenBrush(WpfColor.FromArgb(235, 255, 252, 232)), null, BuildFourPointStar(sparkR));
            var crackPen = CreateFrozenPen(WpfColor.FromArgb(220, 255, 255, 255), 1.2);
            dc.DrawLine(crackPen, new WpfPoint(-2, 0), new WpfPoint(-7.5, 4.5));
            dc.DrawLine(crackPen, new WpfPoint(2, 0), new WpfPoint(7.0, 5.2));
            dc.Pop();
        }

        // 7. Cute tiny pink rat paws clutching & prying the torn screen fold edges!
        if (hole.RipPawsAlpha > 0.03)
        {
            byte pa = (byte)Math.Clamp(hole.RipPawsAlpha * 255, 0, 255);
            double tug = (rat.Phase == RatPhase.TearingOpen || hole.Closing)
                ? Math.Sin(hole.AnimTime * 24.0) * 1.0
                : Math.Sin(hole.AnimTime * 5.0) * 0.4;

            int gripIdx = segs / 2;
            double pawY = vy[gripIdx] + 2.0;
            DrawTearGripPaw(dc, foldL[gripIdx] - 0.8 - tug, pawY, isLeftEdge: true, pa);
            DrawTearGripPaw(dc, foldR[gripIdx] + 0.8 + tug, pawY, isLeftEdge: false, pa);
        }

        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private static void DrawTearGripPaw(DrawingContext dc, double x, double y, bool isLeftEdge, byte alpha)
    {
        double dir = isLeftEdge ? -1.0 : 1.0;
        var outlinePen = CreateFrozenPen(WpfColor.FromArgb(alpha, 96, 62, 76), 1.25);
        var pawBrush = CreateFrozenBrush(WpfColor.FromArgb(alpha, 244, 158, 182));
        var knuckleBrush = CreateFrozenBrush(WpfColor.FromArgb(alpha, 252, 184, 202));

        dc.PushTransform(new TranslateTransform(x, y));
        // Main little clutching paw palm wrapping over the torn edge
        dc.DrawEllipse(pawBrush, outlinePen, new WpfPoint(dir * 1.4, 0), 4.0, 3.0);
        // Three tiny pink finger tips gripping the curled screen edge!
        dc.DrawEllipse(knuckleBrush, outlinePen, new WpfPoint(dir * 3.6, -2.0), 1.6, 1.25);
        dc.DrawEllipse(knuckleBrush, outlinePen, new WpfPoint(dir * 4.2, 0.0), 1.7, 1.25);
        dc.DrawEllipse(knuckleBrush, outlinePen, new WpfPoint(dir * 3.5, 2.0), 1.6, 1.25);
        dc.Pop();
    }

    // =========================================================================
    // TOM & JERRY CARTOON RAT (Sticker-style cheeky mouse carrying Swiss cheese!)
    // =========================================================================
    public static void DrawCartoonRat(
        DrawingContext dc,
        CartoonRat rat,
        double scale,
        bool stickerOutline,
        double dpiScale = 1.0)
    {
        double dir = rat.FacingLeft ? 1.0 : -1.0;
        double ph = rat.RunPhase;
        double tailWave = Math.Sin(ph * 0.75) * 4.5;
        double rx = SnapPx(rat.X, dpiScale);
        double ry = SnapPx(rat.Y - rat.HopHeight, dpiScale);

        // Ground shadow
        double airFactor = Math.Clamp(1.0 - rat.HopHeight / (30.0 * Math.Max(0.5, scale)), 0.55, 1.0);
        dc.DrawEllipse(
            GetShadowBrush((byte)(42 * airFactor)),
            null,
            new WpfPoint(rx + 2 * dir * scale, SnapPx(rat.Y, dpiScale) + 2 * scale),
            18 * scale * airFactor,
            4.5 * scale * airFactor);

        dc.PushTransform(new TranslateTransform(rx, ry));
        dc.PushTransform(new ScaleTransform(scale * dir, scale));

        // Plump cartoon mouse body + pointed snout (facing left = -X)
        var bodyGeo = new StreamGeometry();
        using (var ctx = bodyGeo.Open())
        {
            ctx.BeginFigure(new WpfPoint(-21, -8), true, true);
            // Pointed snout rising over forehead to round mouse back
            ctx.BezierTo(new WpfPoint(-16, -15), new WpfPoint(-4, -22), new WpfPoint(8, -19), true, true);
            ctx.BezierTo(new WpfPoint(19, -16), new WpfPoint(20, -4), new WpfPoint(12, -1), true, true);
            ctx.BezierTo(new WpfPoint(2, 1), new WpfPoint(-14, -1), new WpfPoint(-21, -8), true, true);
        }
        bodyGeo.Freeze();

        // Long squiggly cartoon pink tail
        var tailGeo = new StreamGeometry();
        using (var ctx = tailGeo.Open())
        {
            ctx.BeginFigure(new WpfPoint(16, -6), false, false);
            ctx.BezierTo(
                new WpfPoint(25, -4 + tailWave),
                new WpfPoint(31, -13 - tailWave),
                new WpfPoint(40, -10 + tailWave * 0.8),
                true, true);
        }
        tailGeo.Freeze();

        // Fast forward-scurrying tiny pink feet!
        double f1x = -8 - Math.Sin(ph) * 5.5;
        double f1y = -1 - Math.Max(0, Math.Cos(ph)) * 3.5;
        double f2x = 8 - Math.Sin(ph + Math.PI) * 5.5;
        double f2y = -1 - Math.Max(0, Math.Cos(ph + Math.PI)) * 3.5;

        // Optional stolen Swiss cheese wedge right in front of snout!
        Geometry? cheeseGeo = rat.CarryingCheese
            ? BuildTriangle(new WpfPoint(-27, -4), new WpfPoint(-19, -12), new WpfPoint(-17, -3))
            : null;

        var farEarCenter = new WpfPoint(-8.5, -20.5);
        var nearEarCenter = new WpfPoint(-2.5, -21.0);

        // PASS 1: Unified crisp pure-white vinyl sticker border (scale-compensated!)
        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(2.8, scale)), tailGeo);
            dc.DrawEllipse(WhiteBrush, null, farEarCenter, 5.4 + bm * 0.85, 5.4 + bm * 0.85);
            dc.DrawEllipse(WhiteBrush, null, nearEarCenter, 6.0 + bm * 0.85, 6.0 + bm * 0.85);
            dc.DrawGeometry(WhiteBrush, CreateFrozenPen(Colors.White, bm * 1.85), bodyGeo);
            dc.DrawEllipse(WhiteBrush, null, new WpfPoint(f1x, f1y), 3.0 + bm * 0.72, 1.9 + bm * 0.65);
            dc.DrawEllipse(WhiteBrush, null, new WpfPoint(f2x, f2y), 3.0 + bm * 0.72, 1.9 + bm * 0.65);
            if (cheeseGeo != null)
            {
                dc.DrawGeometry(WhiteBrush, CreateFrozenPen(Colors.White, bm * 1.6), cheeseGeo);
            }
        }

        // PASS 2: Cute Jerry-inspired cartoon fills
        var ratCoat = CreateFrozenBrush(WpfColor.FromRgb(126, 118, 138));
        var ratCoatDark = CreateFrozenBrush(WpfColor.FromRgb(104, 96, 116));
        var ratPink = CreateFrozenBrush(WpfColor.FromRgb(242, 154, 178));
        var ratTailPen = CreateFrozenPen(WpfColor.FromRgb(236, 146, 172), 2.8);

        // Squiggly pink tail
        dc.DrawGeometry(null, ratTailPen, tailGeo);

        // Far big round ear
        dc.DrawEllipse(ratCoatDark, null, farEarCenter, 5.4, 5.4);
        dc.DrawEllipse(ratPink, null, new WpfPoint(farEarCenter.X - 0.5, farEarCenter.Y + 0.3), 3.0, 3.0);

        // Scurrying little pink feet
        dc.DrawEllipse(ratPink, null, new WpfPoint(f1x, f1y), 3.0, 1.9);
        dc.DrawEllipse(ratPink, null, new WpfPoint(f2x, f2y), 3.0, 1.9);

        // Main plump mouse body + soft lighter belly
        dc.DrawGeometry(ratCoat, null, bodyGeo);
        dc.PushClip(bodyGeo);
        dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(186, 180, 196)), null, new WpfPoint(-2, -1), 11, 5.5);
        dc.Pop();

        // Near big round Jerry ear
        dc.DrawEllipse(ratCoat, null, nearEarCenter, 6.0, 6.0);
        dc.DrawEllipse(ratPink, null, new WpfPoint(nearEarCenter.X - 0.4, nearEarCenter.Y + 0.4), 3.5, 3.5);

        // Bright mischievous cartoon eye + glint
        dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(20, 20, 26)), null, new WpfPoint(-11.5, -12.0), 2.5, 2.8);
        dc.DrawEllipse(WhiteBrush, null, new WpfPoint(-12.2, -13.0), 0.95, 0.95);

        // Cute twitchy pink nose + tiny whiskers
        dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(240, 118, 148)), null, new WpfPoint(-21.2, -8.2), 2.1, 1.7);
        var whiskerPen = CreateFrozenPen(WpfColor.FromRgb(48, 46, 56), 0.9);
        dc.DrawLine(whiskerPen, new WpfPoint(-18, -7.5), new WpfPoint(-24, -10.5));
        dc.DrawLine(whiskerPen, new WpfPoint(-18, -6.5), new WpfPoint(-24, -5.2));

        // Stolen yellow Swiss cheese wedge with holes!
        if (cheeseGeo != null)
        {
            dc.DrawGeometry(CreateFrozenBrush(WpfColor.FromRgb(248, 202, 68)), CreateFrozenPen(WpfColor.FromRgb(208, 148, 24), 1.0), cheeseGeo);
            var holeBrush = CreateFrozenBrush(WpfColor.FromRgb(218, 158, 28));
            dc.DrawEllipse(holeBrush, null, new WpfPoint(-21.2, -6.5), 1.3, 1.1);
            dc.DrawEllipse(holeBrush, null, new WpfPoint(-18.8, -5.0), 0.9, 0.8);
        }

        dc.Pop();
        dc.Pop();
    }

    public static void DrawAgent(
        DrawingContext dc,
        CatAgent agent,
        double scale,
        bool stickerOutline,
        double dpiScale = 1.0)
    {
        var style = agent.Style;
        double f = Math.Clamp(agent.FacingVisual, -1.0, 1.0);
        double dir = f >= 0 ? 1.0 : -1.0;
        double turnMid = 1.0 - Math.Abs(f); // 0 when fully left/right, 1 when passing through front-facing 3D center!

        // Check if this pose uses our continuous 3D rotational morph (smooth real-cat turn with zero snap/split!)
        bool usesContinuousSittingTurn = agent.State is CatActionState.Sitting
            or CatActionState.Purring
            or CatActionState.Meow
            or CatActionState.Alert
            or CatActionState.Batting
            or CatActionState.Grooming;

        // Breathing & squash-stretch transform (keep scale crisp while running!)
        double breath = agent.State == CatActionState.Running ? 0 : Math.Sin(agent.BreathPhase);
        double scaleX = (1.0 - agent.SquashStretch * 0.55) * (1.0 + breath * 0.012);
        double scaleY = (1.0 + agent.SquashStretch * 0.65) * (1.0 - breath * 0.012);

        // Cute gentle pivot weight-shift lift while rotating around!
        double turnLift = Math.Sin(turnMid * Math.PI * 0.5) * 2.8 * scale;

        // Ground shadow (always stays on the floor plane, shrinks slightly when jumping)
        double airFactor = Math.Clamp(1.0 - (agent.JumpHeight + turnLift) / (95.0 * Math.Max(0.5, scale)), 0.45, 1.0);
        DrawGroundShadow(dc, agent, scale, airFactor, f);

        // Snap cat origin to exact physical device pixels to prevent sub-pixel motion blur!
        double ax = SnapPx(agent.X, dpiScale);
        double ay = SnapPx(agent.Y - agent.JumpHeight - turnLift, dpiScale);

        // Transform into local cat coordinates (origin = floor under paws)
        dc.PushTransform(new TranslateTransform(ax, ay));

        if (usesContinuousSittingTurn)
        {
            // Un-mirrored world-oriented transform: Sitting pose continuously morphs 3D left <-> front <-> right!
            dc.PushTransform(new ScaleTransform(scale * scaleX, scale * scaleY));
            DrawSittingPose3DTurn(dc, agent, style, stickerOutline, scale, f);
            dc.Pop();
            dc.Pop();
            return;
        }

        // Smooth non-flat horizontal turn for walking/running/action poses (never collapses to 0px!)
        double smoothDirX = dir * (0.42 + 0.58 * Math.Abs(f));
        dc.PushTransform(new ScaleTransform(scale * smoothDirX * scaleX, scale * scaleY));
        bool hasSpin = Math.Abs(agent.BodyRotationDeg) > 0.1;
        if (hasSpin)
        {
            double pivotY = agent.State == CatActionState.BeingDragged ? -52.0 : -24.0;
            double rotDeg = agent.State == CatActionState.BeingDragged ? agent.BodyRotationDeg * dir : agent.BodyRotationDeg;
            dc.PushTransform(new RotateTransform(rotDeg, 0, pivotY));
        }

        // Build pose geometry & draw two-pass unified sticker illustration (with scale-compensated border!)
        switch (agent.State)
        {
            case CatActionState.Walking:
                DrawWalkingPose(dc, agent, style, stickerOutline, scale, isRunning: false);
                break;
            case CatActionState.Running:
                DrawWalkingPose(dc, agent, style, stickerOutline, scale, isRunning: true);
                break;
            case CatActionState.Pouncing:
            case CatActionState.Backflip:
                DrawPouncingPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.StartledJump:
                DrawStartledPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.RollOver:
                DrawRollOverPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.SlapHand:
                DrawSlapPose(dc, agent, style, stickerOutline, scale, rapidCombo: false);
                break;
            case CatActionState.RapidSlap:
                DrawSlapPose(dc, agent, style, stickerOutline, scale, rapidCombo: true);
                break;
            case CatActionState.CarryingDrag:
                DrawCarryingDragPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.BonkDizzy:
                DrawBonkDizzyPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.CartoonSkid:
                DrawCartoonSkidPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.BeingDragged:
                DrawBeingDraggedPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.Stretching:
                DrawStretchingPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.Sleeping:
                DrawSleepingPose(dc, agent, style, stickerOutline, scale);
                break;
            case CatActionState.Batting:
            case CatActionState.Grooming:
            case CatActionState.Purring:
            case CatActionState.Meow:
            case CatActionState.Alert:
            case CatActionState.Sitting:
            default:
                DrawSittingPose(dc, agent, style, stickerOutline, scale);
                break;
        }

        if (hasSpin)
        {
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }

    private static void DrawGroundShadow(
        DrawingContext dc,
        CatAgent agent,
        double scale,
        double airFactor,
        double dir)
    {
        double rx = agent.State switch
        {
            CatActionState.Sleeping => 26,
            CatActionState.Walking or CatActionState.Running => 28,
            CatActionState.Stretching => 32,
            _ => 29
        } * scale * airFactor;

        double ry = 6.2 * scale * airFactor;
        double offsetX = agent.State switch
        {
            CatActionState.Sitting or CatActionState.Batting or CatActionState.Grooming or CatActionState.Purring or CatActionState.Alert => 12 * dir * scale,
            CatActionState.Sleeping => 2 * dir * scale,
            _ => 2 * dir * scale
        };

        var radial = GetShadowBrush((byte)(48 * airFactor));
        dc.DrawEllipse(radial, null, new WpfPoint(agent.X + offsetX, agent.Y + 2.5 * scale), rx, ry);
    }

    // =========================================================================
    // CONTINUOUS 3D ROTATING SITTING POSE (Smooth Left <-> Front 3D <-> Right!)
    // Zero flip, zero split, zero flat squash — rotates smoothly like a real cat!
    // =========================================================================
    private static WpfPoint Morph3Turn(WpfPoint leftPt, WpfPoint frontPt, double f)
    {
        // f = +1 => leftPt, f = 0 => frontPt (symmetric), f = -1 => mirrored leftPt!
        // Smooth blend u in [0, 1] using cubic ease so transition into/out of front view is organic.
        double u = Math.Abs(f);
        double sgn = f >= 0 ? 1.0 : -1.0;
        // For right profile (f < 0), left-side points swap with right-side points externally;
        // this helper blends a single point with its symmetric front anchor.
        double x = frontPt.X + (sgn * leftPt.X - frontPt.X) * u;
        double y = frontPt.Y + (leftPt.Y - frontPt.Y) * u;
        return new WpfPoint(x, y);
    }

    private static WpfPoint Blend3Way(WpfPoint leftPt, WpfPoint frontPt, WpfPoint rightPt, double f)
    {
        // Continuous C1 blend across f in [-1, +1]:
        // f >= 0: blend frontPt -> leftPt by f
        // f <  0: blend frontPt -> rightPt by -f
        if (f >= 0)
        {
            double t = f;
            return new WpfPoint(frontPt.X + (leftPt.X - frontPt.X) * t, frontPt.Y + (leftPt.Y - frontPt.Y) * t);
        }
        else
        {
            double t = -f;
            return new WpfPoint(frontPt.X + (rightPt.X - frontPt.X) * t, frontPt.Y + (rightPt.Y - frontPt.Y) * t);
        }
    }

    private static void DrawSittingPose3DTurn(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale,
        double f)
    {
        double sway = Math.Sin(agent.TailPhase);
        double purrBob = agent.State == CatActionState.Purring ? Math.Sin(agent.AnimPhase) * 1.4 : 0;
        double headTilt = agent.State == CatActionState.Alert ? -4.0 * f
            : agent.State == CatActionState.Meow ? (-8.5 + Math.Sin(agent.AnimPhase) * 2.5) * (Math.Abs(f) < 0.2 ? 0.35 : f)
            : agent.State == CatActionState.Grooming ? (8.0 + Math.Sin(agent.AnimPhase) * 4.0) * f
            : agent.State == CatActionState.Purring ? Math.Sin(agent.AnimPhase * 0.5) * 4.5
            : 0;

        double u = Math.Abs(f);
        double sgn = f >= 0 ? 1.0 : -1.0;

        // Build continuous 3D rotated sitting silhouette (Left <-> Symmetrical Front <-> Right!)
        var bodyGeo = BuildSittingBody3DGeometry(style, agent.EarTwitch, purrBob, f);
        var tailGeo = BuildSittingTail3DGeometry(style, sway, f);

        // Optional lifted batting/grooming paw smoothly placed on the active front side
        Geometry? activePawGeo = null;
        if (agent.State == CatActionState.Batting)
        {
            double swipe = Math.Sin(agent.AnimPhase);
            double px = (-18 - Math.Max(0, swipe) * 10) * sgn;
            double py = -9 - Math.Max(0, swipe) * 6;
            activePawGeo = BuildRoundedSegment(new WpfPoint(-10 * sgn, -12), new WpfPoint(px, py));
        }
        else if (agent.State == CatActionState.Grooming)
        {
            double lick = Math.Sin(agent.AnimPhase);
            activePawGeo = BuildRoundedSegment(
                new WpfPoint(-10 * sgn, -13),
                new WpfPoint((-15 + lick * 2.2) * sgn, -26 + Math.Abs(lick) * 2.8));
        }

        // PASS 1: Unified crisp pure-white vinyl sticker outline (scale-compensated)
        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            var outlinePen = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            var tailOutlinePen = CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.4, scale));

            if (style.Species == CompanionSpecies.Bunny)
            {
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(24.5 * f, -9.5), 6.4 + bm, 5.8 + bm);
            }
            else if (u > 0.14)
            {
                dc.DrawGeometry(WhiteBrush, tailOutlinePen, tailGeo);
            }
            dc.DrawGeometry(WhiteBrush, outlinePen, bodyGeo);
            if (activePawGeo != null)
            {
                dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.2, scale)), activePawGeo);
            }
        }

        // PASS 2: Main coat fill
        var bodyBrush = CreateFrozenBrush(style.BodyColor);
        var tailPen = CreateFrozenPen(style.BodyColor, style.Species == CompanionSpecies.Bunny ? 8.2 : 5.4);

        if (style.Species == CompanionSpecies.Bunny)
        {
            if (u > 0.12)
                dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(24.5 * f, -9.5), 6.4, 5.8);
        }
        else if (u > 0.14)
        {
            dc.DrawGeometry(null, tailPen, tailGeo);
            Draw3DTailSheen(dc, style, tailGeo);
        }

        dc.DrawGeometry(bodyBrush, null, bodyGeo);

        if (activePawGeo != null)
        {
            dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 6.2), activePawGeo);
        }

        // PASS 2.5: Coat markings smoothly rotated with f!
        DrawSittingCoatMarkings3D(dc, style, bodyGeo, purrBob, f);

        // PASS 2.8: Volumetric 3D Plush Lighting & Depth Shading (follows smooth 3D rotation!)
        if (_active3DEffect)
        {
            Draw3DSittingShading3D(dc, style, bodyGeo, purrBob, f);
        }

        if (IsLightCoat(style.BodyColor))
        {
            dc.DrawGeometry(null, CreateFrozenPen(style.CreaseColor, 1.15), bodyGeo);
        }

        // PASS 3: Subtle charcoal crease curves (smoothly rotating with f)
        var creasePen = CreateFrozenPen(style.CreaseColor, 1.25);
        if (u > 0.25)
        {
            dc.DrawGeometry(null, creasePen, BuildQuadraticCurve(
                new WpfPoint(5.0 * f, -28.0 + purrBob),
                new WpfPoint(9.2 * f, -31.5 + purrBob),
                new WpfPoint(10.8 * f, -36.5 + purrBob)));
        }
        // Front paw divider fold (centered at front view f=0, shifts neatly at side profile!)
        double pawMidX = -6.8 * f;
        dc.DrawGeometry(null, creasePen, BuildQuadraticCurve(
            new WpfPoint(pawMidX - 1.8 * f, -0.8),
            new WpfPoint(pawMidX - 1.0 * f, -6.5),
            new WpfPoint(pawMidX + 2.2 * f, -10.0)));

        // PASS 4: Expressive 3D eyes & fixed face features rotating smoothly across f!
        double faceCx = -7.8 * f;
        double faceCy = -34.2 + purrBob;
        dc.PushTransform(new RotateTransform(headTilt, faceCx, faceCy));
        DrawFace3DTurn(
            dc,
            agent,
            style,
            faceCenterX: faceCx,
            faceCenterY: faceCy,
            f: f,
            showMeowMouth: agent.State == CatActionState.Meow);
        dc.Pop();
    }

    private static StreamGeometry BuildSittingBody3DGeometry(CompanionStyle style, double earTwitch, double bob, double f)
    {
        double earTop = style.Species == CompanionSpecies.Bunny ? -74.5
            : style.Species == CompanionSpecies.Shiba ? -57.8
            : -62.8;

        // Every landmark stays strictly CLOCKWISE across Left (f=+1), Front 3D (f=0), and Right (f=-1)!
        WpfPoint P(WpfPoint l, WpfPoint c, WpfPoint r) => Blend3Way(l, c, r, f);

        // Ear tips (with subtle twitch on outer ear)
        var leftEarTip = P(
            new WpfPoint(style.Species == CompanionSpecies.Bunny ? -19.0 : -16.8, earTop + bob),
            new WpfPoint(style.Species == CompanionSpecies.Bunny ? -13.5 : -12.4, earTop + bob),
            new WpfPoint(style.Species == CompanionSpecies.Bunny ? -2.5 : -1.5 - earTwitch * 2.0, earTop - 0.5 + bob));

        var rightEarTip = P(
            new WpfPoint(style.Species == CompanionSpecies.Bunny ? 2.5 + earTwitch * 2.2 : 1.5 + earTwitch * 2.2, earTop - 0.5 + bob),
            new WpfPoint(style.Species == CompanionSpecies.Bunny ? 13.5 : 12.4, earTop + bob),
            new WpfPoint(style.Species == CompanionSpecies.Bunny ? 19.0 : 16.8, earTop + bob));

        var g = new StreamGeometry();
        using var ctx = g.Open();

        // Start at bottom-left paw / rump corner
        var p0 = P(new WpfPoint(-15.5, -1.5), new WpfPoint(-16.2, -1.2), new WpfPoint(-24.2, -7.0));
        ctx.BeginFigure(p0, isFilled: true, isClosed: true);

        // 0 -> 1: Left side rising to left cheek/shoulder
        ctx.BezierTo(
            P(new WpfPoint(-17.8, -6.0), new WpfPoint(-19.5, -8.5), new WpfPoint(-24.5, -20.0)),
            P(new WpfPoint(-14.5, -14.0), new WpfPoint(-17.5, -17.5), new WpfPoint(-17.5, -30.0 + bob * 0.5)),
            P(new WpfPoint(-14.0, -24.5 + bob), new WpfPoint(-15.8, -26.5 + bob), new WpfPoint(-11.4, -36.5 + bob)),
            isStroked: true, isSmoothJoin: true);

        // 1 -> 2: Left cheek curving up into left ear tip
        ctx.BezierTo(
            P(new WpfPoint(-19.8, -30.5 + bob), new WpfPoint(-20.2, -35.0 + bob), new WpfPoint(-12.2, -46.5 + bob)),
            P(new WpfPoint(-20.2, -45.5 + bob), new WpfPoint(-19.0, -49.5 + bob), new WpfPoint(leftEarTip.X - 6.5, leftEarTip.Y + 3.0)),
            leftEarTip,
            isStroked: true, isSmoothJoin: true);

        // 2 -> 3: Left ear tip down into forehead valley
        ctx.BezierTo(
            P(new WpfPoint(leftEarTip.X + 4.8, leftEarTip.Y - 1.5), new WpfPoint(-7.2, earTop + 1.0 + bob), new WpfPoint(1.8, earTop + 2.0 + bob)),
            P(new WpfPoint(-9.5, -54.5 + bob), new WpfPoint(-3.5, -53.2 + bob), new WpfPoint(3.5, -52.5 + bob)),
            P(new WpfPoint(-6.5, -51.2 + bob), new WpfPoint(0.0, -51.5 + bob), new WpfPoint(6.5, -51.2 + bob)),
            isStroked: true, isSmoothJoin: true);

        // 3 -> 4: Forehead valley up to right ear tip
        ctx.BezierTo(
            P(new WpfPoint(-3.5, -52.5 + bob), new WpfPoint(3.5, -53.2 + bob), new WpfPoint(9.5, -54.5 + bob)),
            P(new WpfPoint(-1.8, earTop + 2.0 + bob), new WpfPoint(7.2, earTop + 1.0 + bob), new WpfPoint(rightEarTip.X - 4.8, rightEarTip.Y - 1.5)),
            rightEarTip,
            isStroked: true, isSmoothJoin: true);

        // 4 -> 5: Right ear tip curving down right cheek/shoulder
        ctx.BezierTo(
            P(new WpfPoint(rightEarTip.X + 6.5, rightEarTip.Y + 3.0), new WpfPoint(19.0, -49.5 + bob), new WpfPoint(20.2, -45.5 + bob)),
            P(new WpfPoint(12.2, -46.5 + bob), new WpfPoint(20.2, -35.0 + bob), new WpfPoint(19.8, -30.5 + bob)),
            P(new WpfPoint(11.4, -36.5 + bob), new WpfPoint(15.8, -26.5 + bob), new WpfPoint(14.0, -24.5 + bob)),
            isStroked: true, isSmoothJoin: true);

        // 5 -> 6: Right shoulder/back curving down to bottom-right haunch/paw
        ctx.BezierTo(
            P(new WpfPoint(17.5, -30.0 + bob * 0.5), new WpfPoint(17.5, -17.5), new WpfPoint(14.5, -14.0)),
            P(new WpfPoint(24.5, -20.0), new WpfPoint(19.5, -8.5), new WpfPoint(17.8, -6.0)),
            P(new WpfPoint(24.2, -7.0), new WpfPoint(16.2, -1.2), new WpfPoint(15.5, -1.5)),
            isStroked: true, isSmoothJoin: true);

        // 6 -> 7 -> 0: Plump seated bottom & paws back to p0
        ctx.BezierTo(
            P(new WpfPoint(24.0, -1.8), new WpfPoint(12.5, 2.2), new WpfPoint(11.5, 2.5)),
            P(new WpfPoint(16.5, -1.0), new WpfPoint(4.5, 2.5), new WpfPoint(-1.0, 2.2)),
            P(new WpfPoint(9.8, 0.2), new WpfPoint(0.0, 2.2), new WpfPoint(-9.8, 0.2)),
            isStroked: true, isSmoothJoin: true);

        ctx.BezierTo(
            P(new WpfPoint(1.0, 2.2), new WpfPoint(-4.5, 2.5), new WpfPoint(-16.5, -1.0)),
            P(new WpfPoint(-11.5, 2.5), new WpfPoint(-12.5, 2.2), new WpfPoint(-24.0, -1.8)),
            p0,
            isStroked: true, isSmoothJoin: true);

        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildSittingTail3DGeometry(CompanionStyle style, double sway, double f)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();

        if (style.Species == CompanionSpecies.Shiba)
        {
            ctx.BeginFigure(new WpfPoint(21 * f, -10), false, false);
            ctx.BezierTo(
                new WpfPoint(32 * f, -14 + sway * 2),
                new WpfPoint(33 * f, -29 + sway * 2),
                new WpfPoint(22 * f, -26 + sway * 1.5),
                true, true);
        }
        else
        {
            // Smoothly foreshortens and curls cleanly behind the rump as the cat rotates through f=0!
            ctx.BeginFigure(new WpfPoint(21.5 * f, -5.2), false, false);
            ctx.BezierTo(
                new WpfPoint(30.5 * f, -3.5 + sway * 1.6),
                new WpfPoint(38.5 * f, -3.8 - sway * 2.2),
                new WpfPoint(47.0 * f, -5.2 + sway * 3.0),
                true, true);
        }

        g.Freeze();
        return g;
    }

    private static void DrawSittingCoatMarkings3D(
        DrawingContext dc,
        CompanionStyle style,
        Geometry clipGeo,
        double bob,
        double f)
    {
        if (style.Pattern == CoatPattern.Solid && style.InnerEarColor == style.BodyColor)
            return;

        WpfPoint P(WpfPoint l, WpfPoint c, WpfPoint r) => Blend3Way(l, c, r, f);
        dc.PushClip(clipGeo);

        if (style.Id != "black-cat")
        {
            var earBrush = CreateFrozenBrush(style.InnerEarColor);
            dc.DrawGeometry(earBrush, null, BuildTriangle(
                P(new WpfPoint(-16.5, -47 + bob), new WpfPoint(-14.2, -46.5 + bob), new WpfPoint(-6.2, -46 + bob)),
                P(new WpfPoint(-15.2, -57 + bob), new WpfPoint(-11.8, -57.2 + bob), new WpfPoint(-1.5, -57.5 + bob)),
                P(new WpfPoint(-10.5, -49 + bob), new WpfPoint(-6.5, -48.5 + bob), new WpfPoint(2.0, -49 + bob))));
            dc.DrawGeometry(earBrush, null, BuildTriangle(
                P(new WpfPoint(-2.0, -49 + bob), new WpfPoint(6.5, -48.5 + bob), new WpfPoint(10.5, -49 + bob)),
                P(new WpfPoint(1.5, -57.5 + bob), new WpfPoint(11.8, -57.2 + bob), new WpfPoint(15.2, -57 + bob)),
                P(new WpfPoint(6.2, -46 + bob), new WpfPoint(14.2, -46.5 + bob), new WpfPoint(16.5, -47 + bob))));
        }

        double chestX = -9.5 * f;
        switch (style.Pattern)
        {
            case CoatPattern.Tuxedo:
                var white = CreateFrozenBrush(style.SecondaryColor);
                dc.DrawEllipse(white, null, new WpfPoint(chestX, -17 + bob * 0.4), 6.2 + (1.0 - Math.Abs(f)) * 2.5, 9.0);
                dc.DrawEllipse(white, null, new WpfPoint(-8.5 - 4.5 * f, -0.5), 4.4, 2.8);
                dc.DrawEllipse(white, null, new WpfPoint(8.5 - 12.5 * f, 0.0), 4.4, 2.8);
                break;

            case CoatPattern.Tabby:
                var stripePen = CreateFrozenPen(style.SecondaryColor, 2.5);
                double fx = -9.5 * f;
                dc.DrawLine(stripePen, new WpfPoint(fx, -51 + bob), new WpfPoint(fx, -45.5 + bob));
                dc.DrawLine(stripePen, new WpfPoint(fx + 3.2, -50.5 + bob), new WpfPoint(fx + 3.6, -45.5 + bob));
                dc.DrawLine(stripePen, new WpfPoint(fx - 3.2, -50.5 + bob), new WpfPoint(fx - 3.6, -45.5 + bob));
                dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(-10 * f, -16), 6.5, 8.2);
                break;

            case CoatPattern.Calico:
                dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(5 * f + 6 * (1 - Math.Abs(f)), -52 + bob), 10, 12);
                dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(18 * f, -14), 10, 11);
                dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(-15 * f - 8 * (1 - Math.Abs(f)), -53 + bob), 9, 10);
                break;

            case CoatPattern.ShibaCoat:
                var cream = CreateFrozenBrush(style.SecondaryColor);
                dc.DrawEllipse(cream, null, new WpfPoint(-10.5 * f, -28 + bob), 9.2, 6.4);
                dc.DrawEllipse(cream, null, new WpfPoint(-8.0 * f, -13), 8.8, 11.5);
                dc.DrawEllipse(cream, null, new WpfPoint(-7.8 * f - 5.2, -41.5 + bob), 1.9, 1.1);
                dc.DrawEllipse(cream, null, new WpfPoint(-7.8 * f + 5.2, -41.5 + bob), 1.9, 1.1);
                break;
        }

        dc.Pop();
    }

    private static void Draw3DSittingShading3D(
        DrawingContext dc,
        CompanionStyle style,
        Geometry clipGeo,
        double bob,
        double f)
    {
        bool isDarkCoat = IsDarkCoat(style.BodyColor);
        byte hiAlpha = (byte)(isDarkCoat ? 86 : 152);
        byte shAlpha = (byte)(isDarkCoat ? 115 : 94);
        double headCx = -7.8 * f;

        dc.PushClip(clipGeo);

        // 1. Spherical 3D fur key-light domes rotating naturally with the head & torso!
        dc.DrawEllipse(Get3DHighlightBrush(hiAlpha, warmWhite: true), null, new WpfPoint(headCx - 3.5, -47.0 + bob), 18.5, 16.0);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.85), warmWhite: true), null, new WpfPoint(-9.5 * f - 2.5, -13.0), 12.5, 13.0);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.72), warmWhite: true), null, new WpfPoint(10.5 * f, -22.0), 14.0, 12.0);

        // 2. Deep soft under-chin 3D ambient occlusion separating the fluffy 3D head over the chest!
        dc.DrawEllipse(Get3DHighlightBrush(shAlpha, warmWhite: false), null, new WpfPoint(headCx * 0.7, -21.8 + bob * 0.5), 16.5, 6.8);

        // 3. Lower core shadow for plump spherical 3D body volume
        dc.DrawEllipse(Get3DHighlightBrush((byte)(shAlpha * 0.9), warmWhite: false), null, new WpfPoint(17.5 * f + 6 * (1 - Math.Abs(f)), -6.5), 15.0, 13.0);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(shAlpha * 0.78), warmWhite: false), null, new WpfPoint(-2.0 * f, 2.5), 18.5, 6.0);

        // 4. Plump front-paw highlights & toe dimples (symmetrical when facing front, shifted at 3/4 view!)
        double leftPawX = -8.2 - 4.6 * f;
        double rightPawX = 8.2 - 12.0 * f;
        if (f < 0)
        {
            leftPawX = -8.2 - 12.0 * f;
            rightPawX = 8.2 - 4.6 * f;
        }
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.56), warmWhite: true), null, new WpfPoint(leftPawX, -2.2), 4.2, 2.8);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.56), warmWhite: true), null, new WpfPoint(rightPawX, -2.2), 4.2, 2.8);
        var toePen = CreateFrozenPen(WpfColor.FromArgb((byte)(isDarkCoat ? 115 : 96), 18, 20, 30), 1.05);
        dc.DrawLine(toePen, new WpfPoint(leftPawX - 1.4, -2.0), new WpfPoint(leftPawX - 1.4, 1.0));
        dc.DrawLine(toePen, new WpfPoint(leftPawX + 1.4, -1.8), new WpfPoint(leftPawX + 1.4, 1.1));
        dc.DrawLine(toePen, new WpfPoint(rightPawX - 1.4, -1.8), new WpfPoint(rightPawX - 1.4, 1.1));
        dc.DrawLine(toePen, new WpfPoint(rightPawX + 1.4, -2.0), new WpfPoint(rightPawX + 1.4, 1.0));

        dc.Pop();
    }

    /// <summary>
    /// Draws the sitting face in world-oriented coordinates as f glides smoothly from +1 (left) -> 0 (front) -> -1 (right).
    /// Eye sockets, nose, cheek puffs, mouth & whiskers rotate smoothly with the head; ONLY the retinas track the cursor!
    /// </summary>
    private static void DrawFace3DTurn(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        double faceCenterX,
        double faceCenterY,
        double f,
        bool showMeowMouth = false)
    {
        double u = Math.Abs(f);
        // Eye positions smoothly interpolate between 3/4 left, symmetrical front, and 3/4 right!
        double halfGap = 5.5 + (1.0 - u) * 0.85;
        double leftX = faceCenterX - halfGap;
        double rightX = faceCenterX + halfGap;
        double eyeY = faceCenterY;

        // World-space gaze direction (NO sudden sign flip during rotation!)
        double gx = Math.Clamp(agent.LookX, -1.0, 1.0);
        double gy = Math.Clamp(agent.LookY, -1.0, 1.0);

        bool happy = agent.State == CatActionState.Purring || agent.State == CatActionState.Grooming;
        bool wide = agent.State == CatActionState.Alert;

        // Perspective foreshortening smoothly swaps from left eye (f=+1) -> equal (f=0) -> right eye (f=-1)!
        double leftForeshorten = f >= 0 ? (1.0 - 0.28 * u) : 1.0;
        double rightForeshorten = f <= 0 ? (1.0 - 0.28 * u) : 1.0;
        double leftTiltDeg = f >= 0 ? -7.0 * u : 0.0;
        double rightTiltDeg = f <= 0 ? 7.0 * u : 0.0;

        if (happy)
        {
            var pen = CreateFrozenPen(style.EyeRingColor, 2.2);
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(leftX - 3.0, eyeY + 1.2), new WpfPoint(leftX, eyeY - 3.4), new WpfPoint(leftX + 3.0, eyeY + 1.2)));
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(rightX - 3.0, eyeY + 1.2), new WpfPoint(rightX, eyeY - 3.4), new WpfPoint(rightX + 3.0, eyeY + 1.2)));
        }
        else if (agent.BlinkAmount > 0.82)
        {
            var pen = CreateFrozenPen(style.EyeRingColor, 2.0);
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(leftX - 3.0, eyeY + 0.5), new WpfPoint(leftX, eyeY + 2.0), new WpfPoint(leftX + 3.0, eyeY + 0.5)));
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(rightX - 3.0, eyeY + 0.5), new WpfPoint(rightX, eyeY + 2.0), new WpfPoint(rightX + 3.0, eyeY + 0.5)));
        }
        else
        {
            double openScale = Math.Max(0.18, 1.0 - agent.BlinkAmount * 0.9);
            double wideBoost = wide ? 1.15 : 1.0;
            double baseRx = (_active3DEffect ? 4.3 : 4.05) * wideBoost;
            double baseRy = (_active3DEffect ? 4.55 : 4.45) * openScale * wideBoost;

            double irisL_Rx = baseRx * leftForeshorten;
            double irisR_Rx = baseRx * rightForeshorten;

            if (_active3DEffect)
            {
                double pupilL_Rx = Math.Max(1.3, irisL_Rx * 0.56);
                double pupilR_Rx = Math.Max(1.3, irisR_Rx * 0.56);
                double pupilRy = Math.Max(1.4, baseRy * 0.60);

                double pupilOffLX = gx * Math.Max(0.8, irisL_Rx - pupilL_Rx - 0.15);
                double pupilOffRX = gx * Math.Max(0.8, irisR_Rx - pupilR_Rx - 0.15);
                double pupilOffY = gy * Math.Max(0.8, baseRy - pupilRy - 0.15);

                var irisGrad = Get3DIrisBrush(style.EyeRingColor);
                var darkPupil = CreateFrozenBrush(WpfColor.FromRgb(10, 12, 18));
                var lidShadowPen = CreateFrozenPen(WpfColor.FromArgb(145, 18, 20, 30), 1.5);
                bool showSclera = !IsDarkCoat(style.BodyColor);

                // Left eye
                dc.PushTransform(new RotateTransform(leftTiltDeg, leftX, eyeY));
                if (showSclera)
                    dc.DrawEllipse(WhiteBrush, null, new WpfPoint(leftX - 0.3, eyeY), irisL_Rx + 0.85, baseRy + 0.55);
                dc.DrawEllipse(irisGrad, null, new WpfPoint(leftX, eyeY), irisL_Rx, baseRy);
                dc.DrawEllipse(darkPupil, null, new WpfPoint(leftX + pupilOffLX, eyeY + pupilOffY), pupilL_Rx, pupilRy);
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(leftX + pupilOffLX * 0.45 - 0.95, eyeY + pupilOffY * 0.45 - 1.35 * openScale), 1.15, 1.25 * openScale);
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromArgb(185, 255, 255, 255)), null, new WpfPoint(leftX + 1.05, eyeY + 1.6 * openScale), 0.52, 0.52 * openScale);
                dc.DrawGeometry(null, lidShadowPen, BuildQuadraticCurve(
                    new WpfPoint(leftX - irisL_Rx, eyeY - baseRy * 0.45),
                    new WpfPoint(leftX, eyeY - baseRy * 1.12),
                    new WpfPoint(leftX + irisL_Rx, eyeY - baseRy * 0.45)));
                dc.Pop();

                // Right eye
                dc.PushTransform(new RotateTransform(rightTiltDeg, rightX, eyeY));
                if (showSclera)
                    dc.DrawEllipse(WhiteBrush, null, new WpfPoint(rightX + 0.3, eyeY), irisR_Rx + 0.85, baseRy + 0.55);
                dc.DrawEllipse(irisGrad, null, new WpfPoint(rightX, eyeY), irisR_Rx, baseRy);
                dc.DrawEllipse(darkPupil, null, new WpfPoint(rightX + pupilOffRX, eyeY + pupilOffY), pupilR_Rx, pupilRy);
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(rightX + pupilOffRX * 0.45 - 1.05, eyeY + pupilOffY * 0.45 - 1.35 * openScale), 1.25, 1.32 * openScale);
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromArgb(185, 255, 255, 255)), null, new WpfPoint(rightX + 1.2, eyeY + 1.6 * openScale), 0.55, 0.55 * openScale);
                dc.DrawGeometry(null, lidShadowPen, BuildQuadraticCurve(
                    new WpfPoint(rightX - irisR_Rx, eyeY - baseRy * 0.45),
                    new WpfPoint(rightX, eyeY - baseRy * 1.12),
                    new WpfPoint(rightX + irisR_Rx, eyeY - baseRy * 0.45)));
                dc.Pop();
            }
            else if (style.HollowRingEyes)
            {
                var ringBrush = CreateFrozenBrush(style.EyeRingColor);
                var pupilBrush = CreateFrozenBrush(style.EyePupilColor);
                double ringW = 1.95;
                double pupilOffX = gx * 1.35;
                double pupilOffY = gy * 1.35 * openScale;

                dc.PushTransform(new RotateTransform(leftTiltDeg, leftX, eyeY));
                dc.DrawEllipse(ringBrush, null, new WpfPoint(leftX, eyeY), irisL_Rx + ringW * 0.5, baseRy + ringW * 0.5);
                dc.DrawEllipse(pupilBrush, null, new WpfPoint(leftX + pupilOffX * leftForeshorten, eyeY + pupilOffY * 0.85),
                    Math.Max(1.0, irisL_Rx - ringW * 0.55), Math.Max(1.0, baseRy - ringW * 0.55));
                dc.Pop();

                dc.PushTransform(new RotateTransform(rightTiltDeg, rightX, eyeY));
                dc.DrawEllipse(ringBrush, null, new WpfPoint(rightX, eyeY), irisR_Rx + ringW * 0.5, baseRy + ringW * 0.5);
                dc.DrawEllipse(pupilBrush, null, new WpfPoint(rightX + pupilOffX * rightForeshorten, eyeY + pupilOffY * 0.85),
                    Math.Max(1.0, irisR_Rx - ringW * 0.55), Math.Max(1.0, baseRy - ringW * 0.55));
                dc.Pop();
            }
            else
            {
                var eyeBrush = CreateFrozenBrush(style.EyeRingColor);
                var glintBrush = CreateFrozenBrush(style.EyePupilColor);
                dc.DrawEllipse(eyeBrush, null, new WpfPoint(leftX, eyeY), irisL_Rx, baseRy * 0.9);
                dc.DrawEllipse(eyeBrush, null, new WpfPoint(rightX, eyeY), irisR_Rx, baseRy * 0.9);
                double gxGlint = gx * 1.15 - 0.5;
                double gyGlint = gy * 1.1 - 0.9 * openScale;
                dc.DrawEllipse(glintBrush, null, new WpfPoint(leftX + gxGlint * 0.85, eyeY + gyGlint), 1.15, 1.15);
                dc.DrawEllipse(glintBrush, null, new WpfPoint(rightX + gxGlint, eyeY + gyGlint), 1.25, 1.25);
            }
        }

        // Fixed face muzzle/nose/mouth/whiskers rotating smoothly with faceCenterX (never drifting with cursor!)
        double midX = faceCenterX - 0.5 * f;
        double noseY = eyeY + 4.9;

        if (_active3DEffect && style.Id != "black-cat")
        {
            var puffBrush = CreateFrozenBrush(style.Id == "cloud-3d"
                ? WpfColor.FromArgb(235, 245, 247, 252)
                : WpfColor.FromArgb(145, 255, 252, 248));
            dc.DrawEllipse(puffBrush, null, new WpfPoint(midX - 2.4, noseY + 1.5), 3.1, 2.2);
            dc.DrawEllipse(puffBrush, null, new WpfPoint(midX + 2.4, noseY + 1.5), 3.1, 2.2);

            bool openSmile = showMeowMouth || style.Id == "cloud-3d" || agent.State == CatActionState.Purring;
            if (openSmile)
            {
                double openH = showMeowMouth ? 2.6 + Math.Abs(Math.Sin(agent.AnimPhase)) * 1.4 : 2.3;
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(118, 36, 48)), null, new WpfPoint(midX, noseY + 3.4), 2.8, openH);
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(238, 128, 146)), null, new WpfPoint(midX, noseY + 4.1), 1.9, openH * 0.62);
            }
            else
            {
                var smilePen = CreateFrozenPen(WpfColor.FromRgb(95, 78, 86), 1.0);
                dc.DrawGeometry(null, smilePen, BuildQuadraticCurve(new WpfPoint(midX - 2.6, noseY + 2.1), new WpfPoint(midX - 1.2, noseY + 3.4), new WpfPoint(midX, noseY + 2.1)));
                dc.DrawGeometry(null, smilePen, BuildQuadraticCurve(new WpfPoint(midX, noseY + 2.1), new WpfPoint(midX + 1.2, noseY + 3.4), new WpfPoint(midX + 2.6, noseY + 2.1)));
            }

            dc.DrawEllipse(CreateFrozenBrush(style.NoseColor), null, new WpfPoint(midX, noseY), 2.1, 1.45);
            dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromArgb(190, 255, 255, 255)), null, new WpfPoint(midX - 0.5, noseY - 0.45), 0.7, 0.45);

            var whiskerPen = CreateFrozenPen(WpfColor.FromArgb(155, 255, 255, 255), 0.75);
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX - 3.6, noseY + 1.2), new WpfPoint(midX - 9.0, noseY + 0.6), new WpfPoint(midX - 13.5, noseY + 2.4)));
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX - 3.4, noseY + 2.2), new WpfPoint(midX - 8.5, noseY + 2.6), new WpfPoint(midX - 12.2, noseY + 4.8)));
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX + 3.6, noseY + 1.2), new WpfPoint(midX + 9.2, noseY + 0.6), new WpfPoint(midX + 13.8, noseY + 2.4)));
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX + 3.4, noseY + 2.2), new WpfPoint(midX + 8.8, noseY + 2.6), new WpfPoint(midX + 12.6, noseY + 4.8)));
        }
        else
        {
            if (style.Id != "black-cat")
            {
                dc.DrawEllipse(CreateFrozenBrush(style.NoseColor), null, new WpfPoint(midX, noseY + 0.3), 1.7, 1.2);
            }
            if (showMeowMouth)
            {
                double openH = 2.4 + Math.Abs(Math.Sin(agent.AnimPhase)) * 1.4;
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(236, 128, 152)), null, new WpfPoint(midX, noseY + 1.9), 2.4, openH);
            }
        }
    }

    // =========================================================================
    // SITTING POSE (Matches the uploaded black sticker cat image!)
    // =========================================================================
    private static void DrawSittingPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double sway = Math.Sin(agent.TailPhase);
        double purrBob = agent.State == CatActionState.Purring ? Math.Sin(agent.AnimPhase) * 1.4 : 0;
        double headTilt = agent.State == CatActionState.Alert ? -4.0
            : agent.State == CatActionState.Meow ? -8.5 + Math.Sin(agent.AnimPhase) * 2.5
            : agent.State == CatActionState.Grooming ? 8.0 + Math.Sin(agent.AnimPhase) * 4.0
            : agent.State == CatActionState.Purring ? Math.Sin(agent.AnimPhase * 0.5) * 4.5
            : 0;

        // Build unified sitting body silhouette (head + ears + seated torso + rump + paws)
        var bodyGeo = BuildSittingBodyGeometry(style, agent.EarTwitch, purrBob);
        var tailGeo = BuildSittingTailGeometry(style, sway);

        // Optional lifted batting/grooming paw
        Geometry? activePawGeo = null;
        if (agent.State == CatActionState.Batting)
        {
            double swipe = Math.Sin(agent.AnimPhase);
            double px = -18 - Math.Max(0, swipe) * 10;
            double py = -9 - Math.Max(0, swipe) * 6;
            activePawGeo = BuildRoundedSegment(new WpfPoint(-11, -12), new WpfPoint(px, py));
        }
        else if (agent.State == CatActionState.Grooming)
        {
            double lick = Math.Sin(agent.AnimPhase);
            activePawGeo = BuildRoundedSegment(
                new WpfPoint(-11, -13),
                new WpfPoint(-16 + lick * 2.2, -26 + Math.Abs(lick) * 2.8));
        }

        // PASS 1: Unified crisp pure-white vinyl sticker outline (scale-compensated)
        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            var outlinePen = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            var tailOutlinePen = CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.4, scale));

            if (style.Species == CompanionSpecies.Bunny)
            {
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(24.5, -9.5), 6.4 + bm, 5.8 + bm);
            }
            else
            {
                dc.DrawGeometry(WhiteBrush, tailOutlinePen, tailGeo);
            }
            dc.DrawGeometry(WhiteBrush, outlinePen, bodyGeo);
            if (activePawGeo != null)
            {
                dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.2, scale)), activePawGeo);
            }
        }

        // PASS 2: Main coat fill
        var bodyBrush = CreateFrozenBrush(style.BodyColor);
        var tailPen = CreateFrozenPen(style.BodyColor, style.Species == CompanionSpecies.Bunny ? 8.2 : 5.4);

        if (style.Species == CompanionSpecies.Bunny)
        {
            // Fluffy pom-pom tail
            dc.DrawEllipse(
                CreateFrozenBrush(style.AccentPatchColor),
                null,
                new WpfPoint(24.5, -9.5),
                6.4,
                5.8);
        }
        else
        {
            dc.DrawGeometry(null, tailPen, tailGeo);
            Draw3DTailSheen(dc, style, tailGeo);
        }

        dc.DrawGeometry(bodyBrush, null, bodyGeo);

        if (activePawGeo != null)
        {
            dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 6.2), activePawGeo);
        }

        // PASS 2.5: Coat markings (Tabby stripes, Tuxedo bib, Calico patches, Shiba belly)
        DrawSittingCoatMarkings(dc, style, bodyGeo, purrBob);

        // PASS 2.8: Volumetric 3D Plush Lighting & Depth Shading (Pixar-style fuzzy highlight + under-chin shadow!)
        if (_active3DEffect)
        {
            Draw3DSittingShading(dc, style, bodyGeo, purrBob);
        }

        // Subtle crisp inner rim for very light coats (Mochi White, Calico) so they pop against the white sticker border
        if (IsLightCoat(style.BodyColor))
        {
            dc.DrawGeometry(null, CreateFrozenPen(style.CreaseColor, 1.15), bodyGeo);
        }

        // PASS 3: Subtle charcoal crease curves (exact artistic signature from the uploaded image!)
        var creasePen = CreateFrozenPen(style.CreaseColor, 1.25);
        // Right neck/cheek crease
        dc.DrawGeometry(null, creasePen, BuildQuadraticCurve(
            new WpfPoint(5.0, -28.0 + purrBob),
            new WpfPoint(9.2, -31.5 + purrBob),
            new WpfPoint(10.8, -36.5 + purrBob)));
        // Front paw/chest divider fold
        dc.DrawGeometry(null, creasePen, BuildQuadraticCurve(
            new WpfPoint(-9.5, -0.8),
            new WpfPoint(-8.8, -6.5),
            new WpfPoint(-4.0, -10.0)));

        // PASS 4: Expressive animated eyes & face details
        dc.PushTransform(new RotateTransform(headTilt, -7, -36 + purrBob));
        DrawFace(
            dc,
            agent,
            style,
            faceCenterX: -7.8,
            faceCenterY: -34.2 + purrBob,
            isThreeQuarterSitting: true,
            showMeowMouth: agent.State == CatActionState.Meow);
        dc.Pop();
    }

    private static StreamGeometry BuildSittingBodyGeometry(CompanionStyle style, double earTwitch, double bob)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();

        double leftEarTipX = style.Species == CompanionSpecies.Bunny ? -19.0 : -16.8;
        double leftEarTipY = style.Species == CompanionSpecies.Bunny ? -74.0 : -62.5;
        double rightEarTipX = style.Species == CompanionSpecies.Bunny ? 2.5 + earTwitch * 2.5 : 1.5 + earTwitch * 2.2;
        double rightEarTipY = style.Species == CompanionSpecies.Bunny ? -75.0 : -63.0 + earTwitch * 1.5;

        if (style.Species == CompanionSpecies.Shiba)
        {
            leftEarTipY = -57.5;
            rightEarTipY = -58.0;
        }

        // Start at bottom of front-left paw and trace clockwise around the entire unified cat silhouette!
        ctx.BeginFigure(new WpfPoint(-15.5, -1.5), isFilled: true, isClosed: true);

        // Left chest rising smoothly to left cheek
        ctx.BezierTo(
            new WpfPoint(-17.8, -6.0),
            new WpfPoint(-14.5, -14.0),
            new WpfPoint(-14.0, -24.5 + bob),
            isStroked: true, isSmoothJoin: true);

        // Left cheek curving up into left ear outer edge
        ctx.BezierTo(
            new WpfPoint(-19.8, -30.5 + bob),
            new WpfPoint(-20.2, -45.5 + bob),
            new WpfPoint(leftEarTipX, leftEarTipY + bob),
            isStroked: true, isSmoothJoin: true);

        // Rounded tip of left ear descending into forehead valley
        ctx.BezierTo(
            new WpfPoint(leftEarTipX + 4.8, leftEarTipY - 1.5 + bob),
            new WpfPoint(-9.5, -54.5 + bob),
            new WpfPoint(-6.5, -51.2 + bob),
            isStroked: true, isSmoothJoin: true);

        // Forehead valley rising to right ear tip
        ctx.BezierTo(
            new WpfPoint(-3.5, -52.5 + bob),
            new WpfPoint(-1.8, rightEarTipY + 2.0 + bob),
            new WpfPoint(rightEarTipX, rightEarTipY + bob),
            isStroked: true, isSmoothJoin: true);

        // Right ear tip curving down right temple/head
        ctx.BezierTo(
            new WpfPoint(rightEarTipX + 6.5, rightEarTipY + 3.0 + bob),
            new WpfPoint(12.2, -46.5 + bob),
            new WpfPoint(11.4, -36.5 + bob),
            isStroked: true, isSmoothJoin: true);

        // Back / shoulder smoothly sloping down into rounded sitting haunch
        ctx.BezierTo(
            new WpfPoint(17.5, -30.0 + bob * 0.5),
            new WpfPoint(24.5, -20.0),
            new WpfPoint(24.2, -7.0),
            isStroked: true, isSmoothJoin: true);

        // Lower rump curving smoothly toward seated bottom & front paws
        ctx.BezierTo(
            new WpfPoint(24.0, -1.8),
            new WpfPoint(16.5, -1.0),
            new WpfPoint(9.8, 0.2),
            isStroked: true, isSmoothJoin: true);

        // Bottom paw contour back to front-left toe
        ctx.BezierTo(
            new WpfPoint(1.0, 2.2),
            new WpfPoint(-11.5, 2.5),
            new WpfPoint(-15.5, -1.5),
            isStroked: true, isSmoothJoin: true);

        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildSittingTailGeometry(CompanionStyle style, double sway)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();

        if (style.Species == CompanionSpecies.Shiba)
        {
            // Curled Shiba tail over back!
            ctx.BeginFigure(new WpfPoint(21, -10), isFilled: false, isClosed: false);
            ctx.BezierTo(
                new WpfPoint(32, -14 + sway * 2),
                new WpfPoint(33, -29 + sway * 2),
                new WpfPoint(22, -26 + sway * 1.5),
                isStroked: true, isSmoothJoin: true);
        }
        else
        {
            // Iconic sleek long cat tail stretching gracefully right along the ground (just like the uploaded image!)
            ctx.BeginFigure(new WpfPoint(21.5, -5.2), isFilled: false, isClosed: false);
            ctx.BezierTo(
                new WpfPoint(30.5, -3.5 + sway * 1.6),
                new WpfPoint(38.5, -3.8 - sway * 2.2),
                new WpfPoint(47.0, -5.2 + sway * 3.0),
                isStroked: true, isSmoothJoin: true);
        }

        g.Freeze();
        return g;
    }

    private static void DrawSittingCoatMarkings(
        DrawingContext dc,
        CompanionStyle style,
        Geometry clipGeo,
        double bob)
    {
        if (style.Pattern == CoatPattern.Solid && style.InnerEarColor == style.BodyColor)
            return;

        dc.PushClip(clipGeo);

        // Soft inner ears for non-black cats
        if (style.Id != "black-cat")
        {
            var earBrush = CreateFrozenBrush(style.InnerEarColor);
            dc.DrawGeometry(earBrush, null, BuildTriangle(
                new WpfPoint(-16.5, -47 + bob),
                new WpfPoint(-15.2, -57 + bob),
                new WpfPoint(-10.5, -49 + bob)));
            dc.DrawGeometry(earBrush, null, BuildTriangle(
                new WpfPoint(-2.0, -49 + bob),
                new WpfPoint(1.5, -57.5 + bob),
                new WpfPoint(6.2, -46 + bob)));
        }

        switch (style.Pattern)
        {
            case CoatPattern.Tuxedo:
                var white = CreateFrozenBrush(style.SecondaryColor);
                // Crisp white chest bib
                dc.DrawEllipse(white, null, new WpfPoint(-9.5, -18 + bob * 0.4), 6.2, 8.8);
                // Cute white mittens on front paws
                dc.DrawEllipse(white, null, new WpfPoint(-13.2, -0.5), 4.2, 2.8);
                dc.DrawEllipse(white, null, new WpfPoint(-4.5, 0.2), 4.2, 2.8);
                break;

            case CoatPattern.Tabby:
                var stripePen = CreateFrozenPen(style.SecondaryColor, 2.6);
                // Forehead tabby stripes
                dc.DrawLine(stripePen, new WpfPoint(-9.5, -51 + bob), new WpfPoint(-9.5, -45.5 + bob));
                dc.DrawLine(stripePen, new WpfPoint(-6.2, -50.5 + bob), new WpfPoint(-5.5, -45.5 + bob));
                dc.DrawLine(stripePen, new WpfPoint(-12.5, -50 + bob), new WpfPoint(-13.0, -46 + bob));
                // Back stripes
                dc.DrawGeometry(null, stripePen, BuildQuadraticCurve(new WpfPoint(12, -26), new WpfPoint(17, -23), new WpfPoint(22, -21)));
                dc.DrawGeometry(null, stripePen, BuildQuadraticCurve(new WpfPoint(13, -18), new WpfPoint(19, -15), new WpfPoint(24, -13)));
                // Creamy chest puff
                dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(-11, -16), 5.5, 8.0);
                break;

            case CoatPattern.Calico:
                // Warm orange patch over right ear & back
                dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(4, -52 + bob), 10, 12);
                dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(18, -14), 10, 11);
                // Charcoal patch over left ear & shoulder
                dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(-17, -53 + bob), 9, 10);
                dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(10, -25), 7, 8);
                break;

            case CoatPattern.ShibaCoat:
                var cream = CreateFrozenBrush(style.SecondaryColor);
                // Cream cheeks/muzzle & chest/belly
                dc.DrawEllipse(cream, null, new WpfPoint(-11.5, -28 + bob), 8.5, 6.2);
                dc.DrawEllipse(cream, null, new WpfPoint(-8.5, -13), 8.2, 11.5);
                // Cute tiny Shiba eyebrows
                dc.DrawEllipse(cream, null, new WpfPoint(-13.5, -41.5 + bob), 1.8, 1.1);
                dc.DrawEllipse(cream, null, new WpfPoint(-4.2, -41.5 + bob), 2.1, 1.2);
                break;
        }

        dc.Pop();
    }

    private static void Draw3DSittingShading(
        DrawingContext dc,
        CompanionStyle style,
        Geometry clipGeo,
        double bob)
    {
        bool isDarkCoat = IsDarkCoat(style.BodyColor);
        byte hiAlpha = (byte)(isDarkCoat ? 86 : 152);
        byte rimAlpha = (byte)(isDarkCoat ? 68 : 128);
        byte shAlpha = (byte)(isDarkCoat ? 115 : 94);

        dc.PushClip(clipGeo);

        // 1. Rich Pixar-style 3D spherical fur key-light domes on forehead, cheeks, chest & rounded back!
        dc.DrawEllipse(Get3DHighlightBrush(hiAlpha, warmWhite: true), null, new WpfPoint(-10.5, -47.0 + bob), 18.5, 16.0);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.85), warmWhite: true), null, new WpfPoint(-12.0, -13.0), 12.0, 13.0);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.78), warmWhite: true), null, new WpfPoint(10.5, -22.0), 14.5, 12.5);
        // Sculpted 3D ear-ridge highlights
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.7), warmWhite: true), null, new WpfPoint(-15.5, -56.5 + bob), 5.5, 8.0);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.6), warmWhite: true), null, new WpfPoint(2.5, -56.5 + bob), 5.5, 8.0);

        // 2. Deep soft under-chin 3D ambient occlusion separating the fluffy 3D head over the chest!
        dc.DrawEllipse(Get3DHighlightBrush(shAlpha, warmWhite: false), null, new WpfPoint(-5.0, -22.0 + bob * 0.5), 16.0, 6.8);

        // 3. Lower-right core shadow along the rump & bottom paws for plump spherical 3D body volume
        dc.DrawEllipse(Get3DHighlightBrush((byte)(shAlpha * 0.92), warmWhite: false), null, new WpfPoint(18.5, -6.5), 15.5, 13.5);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(shAlpha * 0.78), warmWhite: false), null, new WpfPoint(-2.5, 2.5), 18.5, 6.0);
        // Inner leg separation ambient shadow
        dc.DrawEllipse(Get3DHighlightBrush((byte)(shAlpha * 0.55), warmWhite: false), null, new WpfPoint(-8.5, -5.5), 3.6, 8.5);

        // 4. Crisp backlit 3D fuzzy rim along top-left fur contour & shoulder curve
        var rimPen = CreateFrozenPen(WpfColor.FromArgb(rimAlpha, 255, 255, 255), 2.0);
        dc.DrawGeometry(null, rimPen, BuildQuadraticCurve(
            new WpfPoint(-18.5, -34 + bob),
            new WpfPoint(-19.5, -49 + bob),
            new WpfPoint(-16.2, -61 + bob)));
        dc.DrawGeometry(null, rimPen, BuildQuadraticCurve(
            new WpfPoint(11.0, -34 + bob * 0.5),
            new WpfPoint(19.5, -24),
            new WpfPoint(23.0, -11)));

        // 5. Cute 3D plush paw-toe crease dimples & puffy toe highlights on front paws!
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.58), warmWhite: true), null, new WpfPoint(-12.8, -2.5), 4.2, 2.8);
        dc.DrawEllipse(Get3DHighlightBrush((byte)(hiAlpha * 0.58), warmWhite: true), null, new WpfPoint(-3.8, -2.0), 4.2, 2.8);
        var toePen = CreateFrozenPen(WpfColor.FromArgb((byte)(isDarkCoat ? 115 : 96), 18, 20, 30), 1.1);
        dc.DrawLine(toePen, new WpfPoint(-14.2, -2.0), new WpfPoint(-14.2, 0.9));
        dc.DrawLine(toePen, new WpfPoint(-11.4, -1.8), new WpfPoint(-11.4, 1.1));
        dc.DrawLine(toePen, new WpfPoint(-5.2, -1.5), new WpfPoint(-5.2, 1.2));
        dc.DrawLine(toePen, new WpfPoint(-2.4, -1.5), new WpfPoint(-2.4, 1.1));

        dc.Pop();
    }

    private static void Draw3DWalkingShading(
        DrawingContext dc,
        CompanionStyle style,
        Geometry torsoGeo,
        Geometry headGeo,
        double hx,
        double hy,
        double torsoY,
        double torsoW,
        double torsoH)
    {
        bool isDarkCoat = IsDarkCoat(style.BodyColor);
        byte hiAlpha = (byte)(isDarkCoat ? 84 : 148);
        byte rimAlpha = (byte)(isDarkCoat ? 62 : 118);
        byte shAlpha = (byte)(isDarkCoat ? 110 : 88);

        // Volumetric 3D lighting on torso (plush top dome light + deep underbelly core shadow + back rim)
        dc.PushClip(torsoGeo);
        dc.DrawEllipse(Get3DHighlightBrush(hiAlpha, warmWhite: true), null, new WpfPoint(-3.5, torsoY - torsoH * 0.72), torsoW * 0.95, torsoH * 0.92);
        dc.DrawEllipse(Get3DHighlightBrush(shAlpha, warmWhite: false), null, new WpfPoint(2.5, torsoY + torsoH * 0.85), torsoW * 1.0, torsoH * 0.80);
        var backRim = CreateFrozenPen(WpfColor.FromArgb(rimAlpha, 255, 255, 255), 1.8);
        dc.DrawGeometry(null, backRim, BuildQuadraticCurve(
            new WpfPoint(-torsoW * 0.75, torsoY - torsoH * 0.75),
            new WpfPoint(0, torsoY - torsoH * 0.98),
            new WpfPoint(torsoW * 0.75, torsoY - torsoH * 0.65)));
        dc.Pop();

        // Volumetric 3D lighting on head (spherical crown highlight + soft jaw AO shadow)
        dc.PushClip(headGeo);
        dc.DrawEllipse(Get3DHighlightBrush(hiAlpha, warmWhite: true), null, new WpfPoint(hx - 3.0, hy - 8.0), 15.5, 14.0);
        dc.DrawEllipse(Get3DHighlightBrush(shAlpha, warmWhite: false), null, new WpfPoint(hx + 4.0, hy + 11.0), 15.0, 9.0);
        dc.Pop();
    }

    /// <summary>
    /// Generic spherical 3D plush volumetric lighting pass for any body/head geometry (sleep, stretch, pounce, roll, slap, etc.).
    /// </summary>
    private static void Draw3DGenericBodyShading(
        DrawingContext dc,
        CompanionStyle style,
        Geometry clipGeo,
        double cx,
        double cy,
        double rx,
        double ry)
    {
        if (!_active3DEffect) return;
        bool isDarkCoat = IsDarkCoat(style.BodyColor);
        byte hiAlpha = (byte)(isDarkCoat ? 82 : 145);
        byte shAlpha = (byte)(isDarkCoat ? 108 : 88);

        dc.PushClip(clipGeo);
        dc.DrawEllipse(Get3DHighlightBrush(hiAlpha, warmWhite: true), null, new WpfPoint(cx - rx * 0.28, cy - ry * 0.42), rx * 0.95, ry * 0.88);
        dc.DrawEllipse(Get3DHighlightBrush(shAlpha, warmWhite: false), null, new WpfPoint(cx + rx * 0.25, cy + ry * 0.52), rx * 0.98, ry * 0.78);
        dc.Pop();
    }

    private static void Draw3DTailSheen(DrawingContext dc, CompanionStyle style, Geometry tailGeo)
    {
        if (!_active3DEffect || style.Species == CompanionSpecies.Bunny) return;
        byte a = (byte)(IsDarkCoat(style.BodyColor) ? 54 : 112);
        dc.PushTransform(new TranslateTransform(-0.7, -1.1));
        dc.DrawGeometry(null, CreateFrozenPen(WpfColor.FromArgb(a, 255, 255, 255), 1.6), tailGeo);
        dc.Pop();
    }
    // =========================================================================
    private static void DrawWalkingPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale,
        bool isRunning)
    {
        double ph = agent.AnimPhase;
        double strideX = isRunning ? 13.5 : 9.2;
        double liftY = isRunning ? 7.8 : 5.2;
        double bodyBob = isRunning
            ? Math.Sin(ph) * 2.4
            : -Math.Abs(Math.Sin(ph)) * 2.0;
        double bodyPitch = isRunning ? Math.Cos(ph) * 3.5 : Math.Sin(ph * 2) * 1.4;

        // 4 legs: far-front, far-back, near-front, near-back
        double flPhase = ph;
        double brPhase = isRunning ? ph + Math.PI * 0.92 : ph + 0.35;
        double frPhase = isRunning ? ph + 0.35 : ph + Math.PI;
        double blPhase = isRunning ? ph + Math.PI * 1.25 : ph + Math.PI + 0.35;

        double torsoY = -20.5 + bodyBob;
        double torsoW = isRunning ? 22.5 : 19.5;
        double torsoH = isRunning ? 10.2 : 11.2;

        double headX = isRunning ? -24.5 : -21.0;
        double headY = isRunning ? -28.0 + bodyBob * 0.8 : -31.5 + bodyBob * 0.7;

        // Forward catwalk gait: lifted paw (cos > 0) swings FORWARD (-X), planted paw pushes BACKWARD (+X)!
        var farFrontLeg = BuildLegGeometry(-13, torsoY + 4, -14 - Math.Sin(flPhase) * strideX, -1 - Math.Max(0, Math.Cos(flPhase)) * liftY);
        var farBackLeg = BuildLegGeometry(12, torsoY + 4, 13 - Math.Sin(brPhase) * strideX, -1 - Math.Max(0, Math.Cos(brPhase)) * liftY);
        var nearFrontLeg = BuildLegGeometry(-10, torsoY + 5, -10 - Math.Sin(frPhase) * strideX, 0 - Math.Max(0, Math.Cos(frPhase)) * liftY);
        var nearBackLeg = BuildLegGeometry(15, torsoY + 5, 16 - Math.Sin(blPhase) * strideX, 0 - Math.Max(0, Math.Cos(blPhase)) * liftY);

        var headGeo = BuildWalkHeadGeometry(style, headX, headY, agent.EarTwitch, isRunning);
        var tailGeo = BuildWalkTailGeometry(style, agent.TailPhase, torsoY, isRunning);
        var torsoGeo = BuildWalkTorsoGeometry(torsoY, torsoW, torsoH, isRunning);

        dc.PushTransform(new RotateTransform(bodyPitch, 0, torsoY));

        // PASS 1: Unified crisp pure-white vinyl sticker border (scale-compensated)
        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            var legOutlinePen = CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.6, scale));
            var bodyOutlinePen = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            var tailOutlinePen = CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale));

            dc.DrawGeometry(null, legOutlinePen, farFrontLeg);
            dc.DrawGeometry(null, legOutlinePen, farBackLeg);
            if (style.Species == CompanionSpecies.Bunny)
            {
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(22, torsoY - 1), 6.2 + bm, 5.8 + bm);
            }
            else
            {
                dc.DrawGeometry(null, tailOutlinePen, tailGeo);
            }
            dc.DrawGeometry(WhiteBrush, bodyOutlinePen, torsoGeo);
            dc.DrawGeometry(null, legOutlinePen, nearFrontLeg);
            dc.DrawGeometry(null, legOutlinePen, nearBackLeg);
            dc.DrawGeometry(WhiteBrush, bodyOutlinePen, headGeo);
        }

        // PASS 2: Cat body silhouette
        var bodyBrush = CreateFrozenBrush(style.BodyColor);
        var farLegColor = DarkenSlightly(style.BodyColor, 0.08);
        var farLegPen = CreateFrozenPen(farLegColor, 6.2);
        var nearLegPen = CreateFrozenPen(style.BodyColor, 6.6);
        var tailPen = CreateFrozenPen(style.BodyColor, 5.2);

        dc.DrawGeometry(null, farLegPen, farFrontLeg);
        dc.DrawGeometry(null, farLegPen, farBackLeg);

        if (style.Species == CompanionSpecies.Bunny)
        {
            dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(22, torsoY - 1), 6.2, 5.8);
        }
        else
        {
            dc.DrawGeometry(null, tailPen, tailGeo);
            Draw3DTailSheen(dc, style, tailGeo);
        }

        dc.DrawGeometry(bodyBrush, null, torsoGeo);
        dc.DrawGeometry(null, nearLegPen, nearFrontLeg);
        dc.DrawGeometry(null, nearLegPen, nearBackLeg);
        dc.DrawGeometry(bodyBrush, null, headGeo);

        // PASS 2.5: Coat markings on walking torso & head
        DrawWalkingCoatMarkings(dc, style, torsoGeo, headGeo, headX, headY, torsoY);
        if (_active3DEffect) Draw3DWalkingShading(dc, style, torsoGeo, headGeo, headX, headY, torsoY, 19.5, 11.2);

        // PASS 2.8: Volumetric 3D Plush Lighting on walking torso & head!
        if (_active3DEffect)
        {
            Draw3DWalkingShading(dc, style, torsoGeo, headGeo, headX, headY, torsoY, torsoW, torsoH);
        }

        if (IsLightCoat(style.BodyColor))
        {
            var rimPen = CreateFrozenPen(style.CreaseColor, 1.05);
            dc.DrawGeometry(null, rimPen, torsoGeo);
            dc.DrawGeometry(null, rimPen, headGeo);
        }

        // PASS 3: Subtle charcoal crease line on neck/shoulder
        var creasePen = CreateFrozenPen(style.CreaseColor, 1.2);
        dc.DrawGeometry(null, creasePen, BuildQuadraticCurve(
            new WpfPoint(headX + 11.5, headY + 4.5),
            new WpfPoint(headX + 14.5, headY + 1.0),
            new WpfPoint(headX + 15.0, headY - 3.5)));

        // PASS 4: Expressive golden eyes
        DrawFace(
            dc,
            agent,
            style,
            faceCenterX: headX - 1.2,
            faceCenterY: headY + 1.8,
            isThreeQuarterSitting: false);

        dc.Pop();
    }

    private static StreamGeometry BuildWalkTorsoGeometry(double torsoY, double torsoW, double torsoH, bool isRunning)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();

        // Sleek organic cat torso bean
        ctx.BeginFigure(new WpfPoint(-torsoW, torsoY), isFilled: true, isClosed: true);
        ctx.BezierTo(
            new WpfPoint(-torsoW, torsoY - torsoH * (isRunning ? 1.05 : 1.18)),
            new WpfPoint(torsoW * 0.5, torsoY - torsoH * (isRunning ? 0.92 : 1.12)),
            new WpfPoint(torsoW, torsoY - torsoH * 0.25),
            isStroked: true, isSmoothJoin: true);
        ctx.BezierTo(
            new WpfPoint(torsoW + 2.5, torsoY + torsoH * 0.85),
            new WpfPoint(torsoW * 0.3, torsoY + torsoH * 0.98),
            new WpfPoint(-torsoW * 0.3, torsoY + torsoH * 0.95),
            isStroked: true, isSmoothJoin: true);
        ctx.BezierTo(
            new WpfPoint(-torsoW * 0.85, torsoY + torsoH * 0.88),
            new WpfPoint(-torsoW, torsoY + torsoH * 0.4),
            new WpfPoint(-torsoW, torsoY),
            isStroked: true, isSmoothJoin: true);

        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildWalkHeadGeometry(
        CompanionStyle style,
        double hx,
        double hy,
        double earTwitch,
        bool isRunning)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();

        double earBackShift = isRunning ? 3.5 : 0;
        double earH = style.Species == CompanionSpecies.Bunny ? 35.0
            : style.Species == CompanionSpecies.Shiba ? 21.0
            : 25.0;

        ctx.BeginFigure(new WpfPoint(hx - 12.5, hy + 2.5), isFilled: true, isClosed: true);

        // Left cheek -> left ear tip
        ctx.BezierTo(
            new WpfPoint(hx - 14.5, hy - 5.0),
            new WpfPoint(hx - 12.5 + earBackShift * 0.6, hy - earH * 0.68),
            new WpfPoint(hx - 9.0 + earBackShift, hy - earH),
            isStroked: true, isSmoothJoin: true);

        // Left ear tip -> valley
        ctx.BezierTo(
            new WpfPoint(hx - 4.2 + earBackShift, hy - earH - 0.8),
            new WpfPoint(hx - 2.2, hy - 16.0),
            new WpfPoint(hx + 0.5, hy - 14.2),
            isStroked: true, isSmoothJoin: true);

        // Valley -> right ear tip
        ctx.BezierTo(
            new WpfPoint(hx + 3.2, hy - 15.5),
            new WpfPoint(hx + 5.0 + earBackShift, hy - earH + 1.5),
            new WpfPoint(hx + 8.5 + earBackShift + earTwitch * 2.0, hy - earH + 0.5),
            isStroked: true, isSmoothJoin: true);

        // Right ear tip -> right temple & jaw
        ctx.BezierTo(
            new WpfPoint(hx + 14.5 + earBackShift * 0.5, hy - earH * 0.55),
            new WpfPoint(hx + 16.2, hy - 2.0),
            new WpfPoint(hx + 12.0, hy + 9.5),
            isStroked: true, isSmoothJoin: true);

        // Rounded chin back to left cheek
        ctx.BezierTo(
            new WpfPoint(hx + 4.0, hy + 15.0),
            new WpfPoint(hx - 10.0, hy + 13.5),
            new WpfPoint(hx - 12.5, hy + 2.5),
            isStroked: true, isSmoothJoin: true);

        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildWalkTailGeometry(
        CompanionStyle style,
        double tailPhase,
        double torsoY,
        bool isRunning)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        double sway = Math.Sin(tailPhase);

        if (style.Species == CompanionSpecies.Shiba)
        {
            ctx.BeginFigure(new WpfPoint(18, torsoY - 3), isFilled: false, isClosed: false);
            ctx.BezierTo(
                new WpfPoint(29, torsoY - 8 + sway * 2),
                new WpfPoint(29, torsoY - 22 + sway * 2),
                new WpfPoint(18, torsoY - 19 + sway * 1.5),
                isStroked: true, isSmoothJoin: true);
        }
        else if (isRunning)
        {
            // Streaming fast zoomies tail!
            ctx.BeginFigure(new WpfPoint(20, torsoY - 2), isFilled: false, isClosed: false);
            ctx.BezierTo(
                new WpfPoint(31, torsoY - 5 + sway * 3.5),
                new WpfPoint(40, torsoY - 3 - sway * 4.0),
                new WpfPoint(49, torsoY - 6 + sway * 5.0),
                isStroked: true, isSmoothJoin: true);
        }
        else
        {
            // Happy upright questioning-mark S-curve walking tail!
            ctx.BeginFigure(new WpfPoint(17.5, torsoY - 3), isFilled: false, isClosed: false);
            ctx.BezierTo(
                new WpfPoint(27.5, torsoY - 10 + sway * 2.5),
                new WpfPoint(29.0 + sway * 3.5, torsoY - 26),
                new WpfPoint(36.0 + sway * 4.5, torsoY - 30),
                isStroked: true, isSmoothJoin: true);
        }

        g.Freeze();
        return g;
    }

    private static void DrawWalkingCoatMarkings(
        DrawingContext dc,
        CompanionStyle style,
        Geometry torsoGeo,
        Geometry headGeo,
        double hx,
        double hy,
        double torsoY)
    {
        if (style.Pattern == CoatPattern.Solid && style.Id == "black-cat")
            return;

        if (style.Pattern == CoatPattern.Tabby)
        {
            dc.PushClip(torsoGeo);
            var pen = CreateFrozenPen(style.SecondaryColor, 2.7);
            dc.DrawLine(pen, new WpfPoint(-4, torsoY - 11), new WpfPoint(-2, torsoY + 2));
            dc.DrawLine(pen, new WpfPoint(4, torsoY - 11), new WpfPoint(6, torsoY + 2));
            dc.DrawLine(pen, new WpfPoint(12, torsoY - 10), new WpfPoint(13, torsoY + 1));
            dc.Pop();
        }
        else if (style.Pattern == CoatPattern.Tuxedo || style.Pattern == CoatPattern.ShibaCoat)
        {
            dc.PushClip(torsoGeo);
            dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(-3, torsoY + 9), 15, 7);
            dc.Pop();
        }
        else if (style.Pattern == CoatPattern.Calico)
        {
            dc.PushClip(torsoGeo);
            dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(8, torsoY - 4), 10, 8);
            dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(-6, torsoY - 6), 8, 7);
            dc.Pop();
        }

        if (style.Id != "black-cat")
        {
            dc.PushClip(headGeo);
            var earBrush = CreateFrozenBrush(style.InnerEarColor);
            dc.DrawGeometry(earBrush, null, BuildTriangle(
                new WpfPoint(hx - 10, hy - 12),
                new WpfPoint(hx - 8, hy - 20),
                new WpfPoint(hx - 4, hy - 13)));
            dc.DrawGeometry(earBrush, null, BuildTriangle(
                new WpfPoint(hx + 3, hy - 13),
                new WpfPoint(hx + 8, hy - 20),
                new WpfPoint(hx + 11, hy - 11)));
            dc.Pop();
        }
    }

    // =========================================================================
    // POUNCING POSE (Cute butt-wiggle crouch -> energetic flying leap!)
    // =========================================================================
    private static void DrawPouncingPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        bool airborne = agent.JumpHeight > 2.5;
        if (!airborne)
        {
            // Wiggle crouch before leap!
            double wiggle = Math.Sin(agent.AnimPhase) * 2.6;
            var body = BuildCrouchGeometry(wiggle);
            var head = BuildWalkHeadGeometry(style, -19, -22, agent.EarTwitch, isRunning: true);
            var tail = BuildWalkTailGeometry(style, agent.TailPhase, -18 + wiggle * 0.4, isRunning: true);

            if (stickerOutline)
            {
                var bodyOut = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
                dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale)), tail);
                dc.DrawGeometry(WhiteBrush, bodyOut, body);
                dc.DrawGeometry(WhiteBrush, bodyOut, head);
            }

            var fill = CreateFrozenBrush(style.BodyColor);
            dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.2), tail);
            Draw3DTailSheen(dc, style, tail);
            dc.DrawGeometry(fill, null, body);
            Draw3DGenericBodyShading(dc, style, body, 2, -12, 24, 14);
            dc.DrawGeometry(fill, null, head);
            Draw3DGenericBodyShading(dc, style, head, -19, -22, 16, 16);
            DrawFace(dc, agent, style, -22, -20.5, isThreeQuarterSitting: false, forceWideEyes: true);
            return;
        }

        // Airborne superhero leap!
        double torsoY = -22;
        var frontPaws = BuildLegGeometry(-13, torsoY + 2, -28, torsoY - 5);
        var backPaws = BuildLegGeometry(14, torsoY + 3, 29, torsoY + 12);
        var torso = BuildWalkTorsoGeometry(torsoY, 22, 9.8, isRunning: true);
        var headLeap = BuildWalkHeadGeometry(style, -22, -29, 0, isRunning: true);
        var tailLeap = BuildWalkTailGeometry(style, agent.TailPhase, torsoY, isRunning: true);

        dc.PushTransform(new RotateTransform(-12, 0, torsoY));

        if (stickerOutline)
        {
            var legOut = CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.5, scale));
            var bodyOut = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            dc.DrawGeometry(null, legOut, frontPaws);
            dc.DrawGeometry(null, legOut, backPaws);
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale)), tailLeap);
            dc.DrawGeometry(WhiteBrush, bodyOut, torso);
            dc.DrawGeometry(WhiteBrush, bodyOut, headLeap);
        }

        var brush = CreateFrozenBrush(style.BodyColor);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 6.5), frontPaws);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 6.5), backPaws);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.2), tailLeap);
        Draw3DTailSheen(dc, style, tailLeap);
        dc.DrawGeometry(brush, null, torso);
        dc.DrawGeometry(brush, null, headLeap);
        if (_active3DEffect) Draw3DWalkingShading(dc, style, torso, headLeap, -22, -29, torsoY, 22, 9.8);
        DrawFace(dc, agent, style, -25, -27.5, isThreeQuarterSitting: false, forceWideEyes: true);

        dc.Pop();
    }

    private static StreamGeometry BuildCrouchGeometry(double wiggle)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new WpfPoint(-22, -1), isFilled: true, isClosed: true);
        ctx.BezierTo(new WpfPoint(-20, -14), new WpfPoint(2, -18), new WpfPoint(16, -24 + wiggle), true, true);
        ctx.BezierTo(new WpfPoint(26, -24 + wiggle), new WpfPoint(26, -2), new WpfPoint(18, 0), true, true);
        ctx.BezierTo(new WpfPoint(6, 2), new WpfPoint(-14, 2), new WpfPoint(-22, -1), true, true);
        g.Freeze();
        return g;
    }

    // =========================================================================
    // STRETCHING POSE (Adorable cat bow-stretch!)
    // =========================================================================
    private static void DrawStretchingPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double stretchAmt = Math.Sin(Math.Clamp(agent.StateTime / 2.2, 0, 1) * Math.PI);
        double frontReach = 24 + stretchAmt * 9;

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new WpfPoint(-frontReach, -1), isFilled: true, isClosed: true);
            // Extended low front paws -> chest -> swooping arched back up to high rump!
            ctx.BezierTo(new WpfPoint(-frontReach + 2, -8), new WpfPoint(-10, -10), new WpfPoint(-4, -17 - stretchAmt * 3), true, true);
            ctx.BezierTo(new WpfPoint(4, -28 - stretchAmt * 5), new WpfPoint(18, -32 - stretchAmt * 4), new WpfPoint(21, -22), true, true);
            // Back legs down to ground
            ctx.BezierTo(new WpfPoint(23, -12), new WpfPoint(22, -2), new WpfPoint(16, 0), true, true);
            ctx.BezierTo(new WpfPoint(11, 0), new WpfPoint(11, -13), new WpfPoint(5, -14), true, true);
            ctx.BezierTo(new WpfPoint(-4, -9), new WpfPoint(-12, 1), new WpfPoint(-frontReach, -1), true, true);
        }
        g.Freeze();

        var head = BuildWalkHeadGeometry(style, -18 - stretchAmt * 3, -18 + stretchAmt * 3, 0, isRunning: false);
        var tail = new StreamGeometry();
        using (var ctx = tail.Open())
        {
            double sway = Math.Sin(agent.TailPhase) * 3;
            ctx.BeginFigure(new WpfPoint(19, -27 - stretchAmt * 3), false, false);
            ctx.BezierTo(
                new WpfPoint(24 + sway, -40),
                new WpfPoint(22 - sway, -50),
                new WpfPoint(28 + sway, -54),
                true, true);
        }
        tail.Freeze();

        if (stickerOutline)
        {
            var bodyOut = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale)), tail);
            dc.DrawGeometry(WhiteBrush, bodyOut, g);
            dc.DrawGeometry(WhiteBrush, bodyOut, head);
        }

        var fill = CreateFrozenBrush(style.BodyColor);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.2), tail);
        Draw3DTailSheen(dc, style, tail);
        dc.DrawGeometry(fill, null, g);
        Draw3DGenericBodyShading(dc, style, g, 2, -16, 26, 16);
        dc.DrawGeometry(fill, null, head);
        Draw3DGenericBodyShading(dc, style, head, -18 - stretchAmt * 3, -18 + stretchAmt * 3, 16, 16);

        // Relaxed happy eyes while stretching!
        DrawFace(dc, agent, style, -19.2 - stretchAmt * 3, -16.8 + stretchAmt * 3, isThreeQuarterSitting: false, forceHappyEyes: true);
    }

    // =========================================================================
    // SLEEPING POSE (Curled cozy loaf with wrapped tail & closed golden arcs!)
    // =========================================================================
    private static void DrawSleepingPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double breath = Math.Sin(agent.BreathPhase) * 1.1;

        var sleepBody = new StreamGeometry();
        using (var ctx = sleepBody.Open())
        {
            ctx.BeginFigure(new WpfPoint(-24, -4), isFilled: true, isClosed: true);
            // Curled head + ears tucked down-left
            ctx.BezierTo(new WpfPoint(-26, -15), new WpfPoint(-23, -25), new WpfPoint(-19, -31), true, true);
            ctx.BezierTo(new WpfPoint(-15, -31), new WpfPoint(-13, -24), new WpfPoint(-10, -23), true, true);
            ctx.BezierTo(new WpfPoint(-8, -28), new WpfPoint(-4, -31), new WpfPoint(-2, -25), true, true);
            // Cozy round sleeping back mound
            ctx.BezierTo(new WpfPoint(10, -29 - breath), new WpfPoint(25, -22 - breath), new WpfPoint(25, -7), true, true);
            // Snug bottom curled into tucked tail
            ctx.BezierTo(new WpfPoint(25, 2), new WpfPoint(-18, 3), new WpfPoint(-24, -4), true, true);
        }
        sleepBody.Freeze();

        var tailWrap = BuildQuadraticCurve(
            new WpfPoint(21, -3),
            new WpfPoint(8, 3.5),
            new WpfPoint(-8, -0.5));

        if (stickerOutline)
        {
            dc.DrawGeometry(WhiteBrush, CreateFrozenPen(Colors.White, BodyOutlineWidth(scale)), sleepBody);
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale)), tailWrap);
        }

        var fill = CreateFrozenBrush(style.BodyColor);
        dc.DrawGeometry(fill, null, sleepBody);
        Draw3DGenericBodyShading(dc, style, sleepBody, 1, -14, 25, 16);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.2), tailWrap);
        Draw3DTailSheen(dc, style, tailWrap);

        // Subtle inner curl crease
        var creasePen = CreateFrozenPen(style.CreaseColor, 1.25);
        dc.DrawGeometry(null, creasePen, BuildQuadraticCurve(
            new WpfPoint(-2, -8),
            new WpfPoint(8, -14),
            new WpfPoint(16, -9)));
        dc.DrawGeometry(null, creasePen, BuildQuadraticCurve(
            new WpfPoint(18, -2),
            new WpfPoint(7, 1.5),
            new WpfPoint(-5, -1.5)));

        // Peaceful closed golden-amber curved eyelids!
        var eyePen = CreateFrozenPen(style.EyeRingColor, 2.0);
        dc.DrawGeometry(null, eyePen, BuildQuadraticCurve(new WpfPoint(-21.5, -14.0), new WpfPoint(-18.5, -11.2), new WpfPoint(-15.5, -13.8)));
        dc.DrawGeometry(null, eyePen, BuildQuadraticCurve(new WpfPoint(-12.5, -13.8), new WpfPoint(-9.2, -11.0), new WpfPoint(-6.2, -13.6)));
    }

    // =========================================================================
    // SLAP HAND (Left-Click) & RAPID DOUBLE-SLAP COMBO (Right-Click)
    // =========================================================================
    private static void DrawSlapPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale,
        bool rapidCombo)
    {
        double sway = Math.Sin(agent.TailPhase);
        double leanDeg;
        WpfPoint paw1Start = new(-11, -15);
        WpfPoint paw1End;
        WpfPoint? paw2Start = null;
        WpfPoint? paw2End = null;
        bool showPawBeans = false;

        if (!rapidCombo)
        {
            // Single dramatic slap: wind-up (0..0.14s) -> whip forward (0.14..0.34s) -> follow-through
            double t = agent.StateTime;
            if (t < 0.14)
            {
                double k = t / 0.14;
                leanDeg = 8.0 * k;
                paw1End = new WpfPoint(-17 - k * 4, -20 - k * 19);
            }
            else if (t < 0.34)
            {
                double k = (t - 0.14) / 0.20;
                double ease = 1.0 - Math.Pow(1.0 - k, 3);
                leanDeg = 8.0 - 18.0 * ease;
                paw1End = new WpfPoint(-21 - ease * 15, -39 + ease * 27);
                showPawBeans = true;
            }
            else
            {
                double k = Math.Clamp((t - 0.34) / 0.20, 0, 1);
                leanDeg = -10.0 * (1.0 - k);
                paw1End = new WpfPoint(-36 + k * 22, -12 + k * 8);
            }
        }
        else
        {
            // Rapid alternating twin-paw "Bap-Bap-Bap!" flurry!
            double s = Math.Sin(agent.AnimPhase);
            double c = -s;
            leanDeg = -7.0 + s * 3.5;

            paw1End = new WpfPoint(-24 - Math.Max(0, s) * 14, -18 - s * 10);
            paw2Start = new WpfPoint(-5, -15);
            paw2End = new WpfPoint(-21 - Math.Max(0, c) * 14, -16 - c * 10);
            showPawBeans = true;
        }

        var bodyGeo = BuildSittingBodyGeometry(style, agent.EarTwitch, 0);
        var tailGeo = BuildSittingTailGeometry(style, sway * 1.4);
        var paw1Geo = BuildQuadraticCurve(paw1Start, new WpfPoint((paw1Start.X + paw1End.X) * 0.5, Math.Min(paw1Start.Y, paw1End.Y) - 4), paw1End);
        Geometry? paw2Geo = paw2Start.HasValue && paw2End.HasValue
            ? BuildQuadraticCurve(paw2Start.Value, new WpfPoint((paw2Start.Value.X + paw2End.Value.X) * 0.5, Math.Min(paw2Start.Value.Y, paw2End.Value.Y) - 4), paw2End.Value)
            : null;

        dc.PushTransform(new RotateTransform(leanDeg, 4, -4));

        // PASS 1: Unified white sticker border (scale-compensated)
        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            var outlinePen = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            if (style.Species == CompanionSpecies.Bunny)
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(24.5, -9.5), 6.4 + bm, 5.8 + bm);
            else
                dc.DrawGeometry(WhiteBrush, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.4, scale)), tailGeo);

            dc.DrawGeometry(WhiteBrush, outlinePen, bodyGeo);
            if (paw2Geo != null)
            {
                dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.8, scale)), paw2Geo);
                dc.DrawEllipse(WhiteBrush, null, paw2End!.Value, 5.2 + bm, 4.6 + bm);
            }
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(7.2, scale)), paw1Geo);
            dc.DrawEllipse(WhiteBrush, null, paw1End, 5.6 + bm, 5.0 + bm);
        }

        // PASS 2: Coat fill
        var fill = CreateFrozenBrush(style.BodyColor);
        if (style.Species == CompanionSpecies.Bunny)
            dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(24.5, -9.5), 6.4, 5.8);
        else
            dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.4), tailGeo);

        dc.DrawGeometry(fill, null, bodyGeo);
        DrawSittingCoatMarkings(dc, style, bodyGeo, 0);
        if (_active3DEffect) Draw3DSittingShading(dc, style, bodyGeo, 0);

        // Slapping paws with slightly bigger cute expressive paw-pad hand!
        if (paw2Geo != null && paw2End.HasValue)
        {
            dc.DrawGeometry(null, CreateFrozenPen(DarkenSlightly(style.BodyColor, 0.08), 6.8), paw2Geo);
            dc.DrawEllipse(CreateFrozenBrush(DarkenSlightly(style.BodyColor, 0.08)), null, paw2End.Value, 5.2, 4.6);
        }
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 7.2), paw1Geo);
        dc.DrawEllipse(fill, null, paw1End, 5.6, 5.0);

        // Cute flashing toe beans on the slapping hand!
        if (showPawBeans)
        {
            var beanColor = style.Id == "black-cat" ? WpfColor.FromRgb(236, 152, 174) : style.InnerEarColor;
            var beanBrush = CreateFrozenBrush(beanColor);
            dc.DrawEllipse(beanBrush, null, new WpfPoint(paw1End.X - 0.8, paw1End.Y + 0.6), 2.1, 1.7);
            dc.DrawEllipse(beanBrush, null, new WpfPoint(paw1End.X - 2.6, paw1End.Y - 1.5), 1.0, 1.0);
            dc.DrawEllipse(beanBrush, null, new WpfPoint(paw1End.X - 0.5, paw1End.Y - 2.2), 1.0, 1.0);
            dc.DrawEllipse(beanBrush, null, new WpfPoint(paw1End.X + 1.4, paw1End.Y - 1.3), 1.0, 1.0);
        }

        // Expressive intense/excited eyes!
        DrawFace(dc, agent, style, -7.8, -34.2, isThreeQuarterSitting: true, forceWideEyes: true);

        dc.Pop();
    }

    // =========================================================================
    // STARTLED JUMP (Arched Halloween-Cat Back Boing!)
    // =========================================================================
    private static void DrawStartledPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        // High dramatic arched back!
        var archBody = new StreamGeometry();
        using (var ctx = archBody.Open())
        {
            ctx.BeginFigure(new WpfPoint(-20, -14), true, true);
            ctx.BezierTo(new WpfPoint(-16, -42), new WpfPoint(16, -44), new WpfPoint(20, -14), true, true);
            ctx.BezierTo(new WpfPoint(14, -18), new WpfPoint(10, -26), new WpfPoint(0, -26), true, true);
            ctx.BezierTo(new WpfPoint(-10, -26), new WpfPoint(-14, -18), new WpfPoint(-20, -14), true, true);
        }
        archBody.Freeze();

        var fl = BuildLegGeometry(-16, -18, -22, 0);
        var fr = BuildLegGeometry(-11, -18, -14, 1);
        var bl = BuildLegGeometry(11, -18, 15, 1);
        var br = BuildLegGeometry(16, -18, 22, 0);
        var head = BuildWalkHeadGeometry(style, -22, -26, 1.0, isRunning: false);

        // Bristled straight-up fluffy startled tail!
        var tail = BuildQuadraticCurve(new WpfPoint(18, -24), new WpfPoint(27, -42), new WpfPoint(24, -58));

        if (stickerOutline)
        {
            var legOut = CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.2, scale));
            var bodyOut = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            dc.DrawGeometry(null, legOut, fl);
            dc.DrawGeometry(null, legOut, fr);
            dc.DrawGeometry(null, legOut, bl);
            dc.DrawGeometry(null, legOut, br);
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(8.6, scale)), tail);
            dc.DrawGeometry(WhiteBrush, bodyOut, archBody);
            dc.DrawGeometry(WhiteBrush, bodyOut, head);
        }

        var fill = CreateFrozenBrush(style.BodyColor);
        var legPen = CreateFrozenPen(style.BodyColor, 6.2);
        dc.DrawGeometry(null, legPen, fl);
        dc.DrawGeometry(null, legPen, fr);
        dc.DrawGeometry(null, legPen, bl);
        dc.DrawGeometry(null, legPen, br);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 8.6), tail);
        Draw3DTailSheen(dc, style, tail);
        dc.DrawGeometry(fill, null, archBody);
        Draw3DGenericBodyShading(dc, style, archBody, 0, -28, 20, 15);
        dc.DrawGeometry(fill, null, head);
        Draw3DGenericBodyShading(dc, style, head, -22, -26, 15, 15);

        DrawFace(dc, agent, style, -23.0, -24.2, isThreeQuarterSitting: false, forceWideEyes: true);
    }

    // =========================================================================
    // ROLL OVER (Playful Belly-Up Flop & Wiggling Paws!)
    // =========================================================================
    private static void DrawRollOverPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double wig = Math.Sin(agent.AnimPhase);
        var body = BuildWalkTorsoGeometry(-11.5, 22.0, 10.5, isRunning: false);
        var head = BuildWalkHeadGeometry(style, -22.5, -16.5, 0, isRunning: false);
        var tail = BuildQuadraticCurve(new WpfPoint(20, -10), new WpfPoint(32, -8 + wig * 3), new WpfPoint(42, -14 - wig * 4));

        // 4 cute little paws sticking up in the air wiggling!
        var p1 = BuildLegGeometry(-10, -18, -12 + wig * 3.5, -31);
        var p2 = BuildLegGeometry(-3, -18, -2 - wig * 3.5, -30);
        var p3 = BuildLegGeometry(8, -18, 8 + wig * 3.0, -30);
        var p4 = BuildLegGeometry(15, -18, 16 - wig * 3.0, -29);

        if (stickerOutline)
        {
            var pawOut = CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.2, scale));
            var bodyOut = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            dc.DrawGeometry(null, pawOut, p1);
            dc.DrawGeometry(null, pawOut, p2);
            dc.DrawGeometry(null, pawOut, p3);
            dc.DrawGeometry(null, pawOut, p4);
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale)), tail);
            dc.DrawGeometry(WhiteBrush, bodyOut, body);
            dc.DrawGeometry(WhiteBrush, bodyOut, head);
        }

        var fill = CreateFrozenBrush(style.BodyColor);
        var pawPen = CreateFrozenPen(style.BodyColor, 6.2);
        dc.DrawGeometry(null, pawPen, p1);
        dc.DrawGeometry(null, pawPen, p2);
        dc.DrawGeometry(null, pawPen, p3);
        dc.DrawGeometry(null, pawPen, p4);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.2), tail);
        Draw3DTailSheen(dc, style, tail);
        dc.DrawGeometry(fill, null, body);
        Draw3DGenericBodyShading(dc, style, body, 0, -11.5, 22, 11);
        dc.DrawGeometry(fill, null, head);
        Draw3DGenericBodyShading(dc, style, head, -22.5, -16.5, 15, 15);

        // Soft belly patch hint
        if (style.Pattern == CoatPattern.Tuxedo || style.Pattern == CoatPattern.ShibaCoat || style.Pattern == CoatPattern.Tabby)
        {
            dc.PushClip(body);
            dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(2, -16), 13, 6);
            dc.Pop();
        }
        else
        {
            dc.DrawGeometry(null, CreateFrozenPen(style.CreaseColor, 1.2), BuildQuadraticCurve(new WpfPoint(-6, -15), new WpfPoint(4, -18), new WpfPoint(13, -15)));
        }

        // Happy upside-down/tilted smiling eyes!
        dc.PushTransform(new RotateTransform(-16, -22, -16));
        DrawFace(dc, agent, style, -23.5, -14.8, isThreeQuarterSitting: false, forceHappyEyes: true);
        dc.Pop();
    }

    // =========================================================================
    // MOTHER-CAT CARRY / PULL POSE (Drags windows & objects like her kitten!)
    // =========================================================================
    private static void DrawCarryingDragPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double ph = agent.AnimPhase;
        double moveFactor = Math.Clamp(agent.CarrySpeedNormalized, 0.0, 1.2);
        double strideX = 10.5 * moveFactor;
        double liftY = 7.4 * moveFactor;
        double bodyBob = -Math.Abs(Math.Sin(ph)) * 2.6 * moveFactor;

        double flPhase = ph;
        double brPhase = ph + 0.35;
        double frPhase = ph + Math.PI;
        double blPhase = ph + Math.PI + 0.35;

        double torsoY = -20.5 + bodyBob;
        double headX = -21.5;
        double headY = -31.5 + bodyBob * 0.6;

        // Proud high-stepping mother-cat legs!
        // Forward catwalk gait: lifted paw (cos > 0) swings FORWARD (-X), planted paw pushes BACKWARD (+X)!
        var farFrontLeg = BuildLegGeometry(-13, torsoY + 4, -14 - Math.Sin(flPhase) * strideX, -1 - Math.Max(0, Math.Cos(flPhase)) * liftY);
        var farBackLeg = BuildLegGeometry(12, torsoY + 4, 13 - Math.Sin(brPhase) * strideX, -1 - Math.Max(0, Math.Cos(brPhase)) * liftY);
        var nearFrontLeg = BuildLegGeometry(-10, torsoY + 5, -10 - Math.Sin(frPhase) * strideX, 0 - Math.Max(0, Math.Cos(frPhase)) * liftY);
        var nearBackLeg = BuildLegGeometry(15, torsoY + 5, 16 - Math.Sin(blPhase) * strideX, 0 - Math.Max(0, Math.Cos(blPhase)) * liftY);

        var headGeo = BuildWalkHeadGeometry(style, headX, headY, agent.EarTwitch, isRunning: false);
        var tailGeo = BuildWalkTailGeometry(style, agent.TailPhase, torsoY - 2, isRunning: false);
        var torsoGeo = BuildWalkTorsoGeometry(torsoY, 19.5, 11.2, isRunning: false);

        // Mouth grip point in local coordinates: (-31, -24) — aligns right onto dragged cursor/object!
        var mouthPoint = new WpfPoint(-31.0, -24.0 + bodyBob * 0.5);

        // In Studio Preview, render an adorable miniature dangling kitten held by the scruff!
        double kittenSwing = Math.Sin(ph * 0.9) * 8.0;
        if (agent.IsPreviewMode)
        {
            DrawDanglingPreviewKitten(dc, mouthPoint, style, kittenSwing, stickerOutline);
        }

        // PASS 1: Unified white vinyl-sticker border (scale-compensated)
        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            var legOutlinePen = CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.6, scale));
            var bodyOutlinePen = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            var tailOutlinePen = CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale));

            dc.DrawGeometry(null, legOutlinePen, farFrontLeg);
            dc.DrawGeometry(null, legOutlinePen, farBackLeg);
            if (style.Species == CompanionSpecies.Bunny)
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(22, torsoY - 1), 6.2 + bm, 5.8 + bm);
            else
                dc.DrawGeometry(null, tailOutlinePen, tailGeo);

            dc.DrawGeometry(WhiteBrush, bodyOutlinePen, torsoGeo);
            dc.DrawGeometry(null, legOutlinePen, nearFrontLeg);
            dc.DrawGeometry(null, legOutlinePen, nearBackLeg);

            // Slight proud chin lift on head while carrying
            dc.PushTransform(new RotateTransform(-7, headX + 4, headY + 4));
            dc.DrawGeometry(WhiteBrush, bodyOutlinePen, headGeo);
            // Extended gentle gripping muzzle reaching right to mouthPoint
            dc.DrawEllipse(WhiteBrush, null, new WpfPoint(headX - 10.5, headY + 7.2), 4.0 + bm * 0.85, 2.8 + bm * 0.85);
            dc.Pop();
        }

        // PASS 2: Cat body fill
        var bodyBrush = CreateFrozenBrush(style.BodyColor);
        var farLegPen = CreateFrozenPen(DarkenSlightly(style.BodyColor, 0.08), 6.2);
        var nearLegPen = CreateFrozenPen(style.BodyColor, 6.6);
        var tailPen = CreateFrozenPen(style.BodyColor, 5.2);

        dc.DrawGeometry(null, farLegPen, farFrontLeg);
        dc.DrawGeometry(null, farLegPen, farBackLeg);
        if (style.Species == CompanionSpecies.Bunny)
            dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(22, torsoY - 1), 6.2, 5.8);
        else
            dc.DrawGeometry(null, tailPen, tailGeo);

        dc.DrawGeometry(bodyBrush, null, torsoGeo);
        dc.DrawGeometry(null, nearLegPen, nearFrontLeg);
        dc.DrawGeometry(null, nearLegPen, nearBackLeg);

        dc.PushTransform(new RotateTransform(-7, headX + 4, headY + 4));
        dc.DrawGeometry(bodyBrush, null, headGeo);
        dc.DrawEllipse(bodyBrush, null, new WpfPoint(headX - 10.5, headY + 7.2), 4.0, 2.8);

        DrawWalkingCoatMarkings(dc, style, torsoGeo, headGeo, headX, headY, torsoY);
        if (_active3DEffect) Draw3DWalkingShading(dc, style, torsoGeo, headGeo, headX, headY, torsoY, 19.5, 11.2);

        if (IsLightCoat(style.BodyColor))
        {
            dc.DrawGeometry(null, CreateFrozenPen(style.CreaseColor, 1.05), headGeo);
        }

        // Focused loving golden eyes while carrying!
        DrawFace(dc, agent, style, headX - 1.5, headY + 1.4, isThreeQuarterSitting: false);

        // Cute gentle pink mouth grip accent right at the jaws!
        var gripPink = CreateFrozenBrush(WpfColor.FromRgb(236, 134, 158));
        dc.DrawEllipse(gripPink, null, new WpfPoint(headX - 10.5, headY + 7.6), 2.1, 1.4);
        dc.Pop();

        // Subtle golden grip emphasis arcs right at the mouth-cursor latch point when latched on desktop!
        if (agent.IsCarryLatched && !agent.IsPreviewMode)
        {
            var gripPen = CreateFrozenPen(WpfColor.FromArgb(205, style.EyeRingColor.R, style.EyeRingColor.G, style.EyeRingColor.B), 1.9);
            dc.DrawGeometry(null, gripPen, BuildQuadraticCurve(
                new WpfPoint(mouthPoint.X - 5.5, mouthPoint.Y - 5.5),
                new WpfPoint(mouthPoint.X - 8.5, mouthPoint.Y),
                new WpfPoint(mouthPoint.X - 5.5, mouthPoint.Y + 5.5)));
            dc.DrawGeometry(null, gripPen, BuildQuadraticCurve(
                new WpfPoint(mouthPoint.X - 2.0, mouthPoint.Y + 7.5),
                new WpfPoint(mouthPoint.X + 2.0, mouthPoint.Y + 9.2),
                new WpfPoint(mouthPoint.X + 5.5, mouthPoint.Y + 6.8)));
        }
    }

    private static void DrawDanglingPreviewKitten(
        DrawingContext dc,
        WpfPoint gripPoint,
        CompanionStyle style,
        double swingDeg,
        bool stickerOutline)
    {
        // Miniature adorable limp kitten dangling peacefully from the mother cat's mouth!
        dc.PushTransform(new TranslateTransform(gripPoint.X - 2, gripPoint.Y + 1));
        dc.PushTransform(new RotateTransform(swingDeg, 0, 0));

        var kittenBody = new StreamGeometry();
        using (var ctx = kittenBody.Open())
        {
            // Cute tiny scruff-held curled body + tiny head & ears
            ctx.BeginFigure(new WpfPoint(-6, 4), true, true);
            // Tiny left ear -> right ear
            ctx.LineTo(new WpfPoint(-8, -3), true, true);
            ctx.LineTo(new WpfPoint(-3, 1), true, true);
            ctx.LineTo(new WpfPoint(1, -2), true, true);
            ctx.LineTo(new WpfPoint(4, 3), true, true);
            // Limp dangling round tummy & tiny tucked paws
            ctx.BezierTo(new WpfPoint(8, 12), new WpfPoint(5, 22), new WpfPoint(-2, 22), true, true);
            ctx.BezierTo(new WpfPoint(-9, 22), new WpfPoint(-10, 12), new WpfPoint(-6, 4), true, true);
        }
        kittenBody.Freeze();

        var tinyTail = BuildQuadraticCurve(new WpfPoint(3, 19), new WpfPoint(8, 24), new WpfPoint(5, 29));

        if (stickerOutline)
        {
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, 8.2), tinyTail);
            dc.DrawGeometry(WhiteBrush, CreateFrozenPen(Colors.White, 6.2), kittenBody);
        }

        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 2.8), tinyTail);
        dc.DrawGeometry(CreateFrozenBrush(style.BodyColor), null, kittenBody);

        // Peaceful tiny golden kitten eyes!
        var kEye = CreateFrozenPen(style.EyeRingColor, 1.3);
        dc.DrawGeometry(null, kEye, BuildQuadraticCurve(new WpfPoint(-6.2, 6.2), new WpfPoint(-4.6, 7.6), new WpfPoint(-3.0, 6.2)));
        dc.DrawGeometry(null, kEye, BuildQuadraticCurve(new WpfPoint(-1.4, 6.2), new WpfPoint(0.2, 7.6), new WpfPoint(1.8, 6.2)));

        dc.Pop();
        dc.Pop();
    }

    // =========================================================================
    // BONK DIZZY POSE (Tom bonked into the Mouse Hole — orbiting stars & bump!)
    // =========================================================================
    private static void DrawBonkDizzyPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double wobble = Math.Sin(agent.AnimPhase) * 6.5;
        var bodyGeo = BuildSittingBodyGeometry(style, 0, 0);
        var tailGeo = BuildSittingTailGeometry(style, Math.Sin(agent.TailPhase) * 0.5);

        dc.PushTransform(new RotateTransform(wobble, 2, -4));

        // Cute red-pink cartoon bump popping up between the ears!
        double bumpH = 5.5 + Math.Sin(agent.AnimPhase * 2.0) * 1.2;
        var bumpCenter = new WpfPoint(-7.5, -56.5 - bumpH * 0.3);

        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            if (style.Species == CompanionSpecies.Bunny)
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(24.5, -9.5), 6.4 + bm, 5.8 + bm);
            else
                dc.DrawGeometry(WhiteBrush, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.4, scale)), tailGeo);

            dc.DrawEllipse(WhiteBrush, null, bumpCenter, 4.6 + bm * 0.85, bumpH + bm * 0.85);
            dc.DrawGeometry(WhiteBrush, CreateFrozenPen(Colors.White, BodyOutlineWidth(scale)), bodyGeo);
        }

        var fill = CreateFrozenBrush(style.BodyColor);
        if (style.Species == CompanionSpecies.Bunny)
            dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(24.5, -9.5), 6.4, 5.8);
        else
            dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.4), tailGeo);

        // Cartoon bump on head
        dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(242, 126, 146)), null, bumpCenter, 4.6, bumpH);
        dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(255, 198, 208)), null, new WpfPoint(bumpCenter.X - 1.2, bumpCenter.Y - 1.5), 1.6, 1.3);

        dc.DrawGeometry(fill, null, bodyGeo);
        DrawSittingCoatMarkings(dc, style, bodyGeo, 0);
        if (_active3DEffect) Draw3DSittingShading(dc, style, bodyGeo, 0);

        // Dizzy uneven spinning golden ring eyes (@ @)!
        var eyePen = CreateFrozenPen(style.EyeRingColor, 2.0);
        double spin = agent.AnimPhase * 2.2;
        double lx = -13.0;
        double rx = -2.4;
        double ey = -34.0;
        dc.DrawEllipse(CreateFrozenBrush(style.EyePupilColor), eyePen, new WpfPoint(lx, ey), 3.4, 4.2);
        dc.DrawEllipse(CreateFrozenBrush(style.EyePupilColor), eyePen, new WpfPoint(rx, ey), 4.6, 3.6);
        // Dizzy orbiting pupils inside each eye!
        var dotGold = CreateFrozenBrush(style.EyeRingColor);
        dc.DrawEllipse(dotGold, null, new WpfPoint(lx + Math.Cos(spin) * 1.4, ey + Math.Sin(spin) * 1.6), 1.2, 1.2);
        dc.DrawEllipse(dotGold, null, new WpfPoint(rx - Math.Cos(spin) * 1.8, ey - Math.Sin(spin) * 1.4), 1.3, 1.3);

        dc.Pop();

        // 3 Classic Orbiting Golden Cartoon Stars circling around Tom's dizzy head!
        double orbitY = -72.0;
        for (int i = 0; i < 3; i++)
        {
            double ang = agent.AnimPhase * 1.45 + (i * Math.PI * 2.0 / 3.0);
            double sx = -7.0 + Math.Cos(ang) * 20.0;
            double sy = orbitY + Math.Sin(ang) * 5.8;
            double starR = 4.6 + Math.Sin(ang) * 1.2;

            dc.PushTransform(new TranslateTransform(sx, sy));
            var star = BuildFourPointStar(starR);
            if (stickerOutline)
            {
                dc.DrawGeometry(null, CreateFrozenPen(Colors.White, 3.6), star);
            }
            dc.DrawGeometry(CreateFrozenBrush(WpfColor.FromRgb(252, 202, 56)), null, star);
            dc.Pop();
        }
    }

    // =========================================================================
    // CARTOON SKID POSE (Slamming on all 4 paw brakes when Jerry U-turns!)
    // =========================================================================
    private static void DrawCartoonSkidPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double torsoY = -18.5;
        // Front paws stiffly braced FAR forward digging into the floor!
        var frontFar = BuildLegGeometry(-12, torsoY + 3, -30, -1);
        var frontNear = BuildLegGeometry(-8, torsoY + 4, -25, 0);
        var backFar = BuildLegGeometry(12, torsoY + 4, 4, -1);
        var backNear = BuildLegGeometry(16, torsoY + 5, 9, 0);

        var torso = BuildWalkTorsoGeometry(torsoY, 19.0, 11.2, isRunning: false);
        var head = BuildWalkHeadGeometry(style, -16.0, -33.5, 1.0, isRunning: true);
        var tail = BuildQuadraticCurve(new WpfPoint(18, torsoY - 4), new WpfPoint(29, torsoY - 18), new WpfPoint(35, torsoY - 34));

        dc.PushTransform(new RotateTransform(16, 4, -8));

        if (stickerOutline)
        {
            var legOut = CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.6, scale));
            var bodyOut = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));
            dc.DrawGeometry(null, legOut, frontFar);
            dc.DrawGeometry(null, legOut, backFar);
            dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.2, scale)), tail);
            dc.DrawGeometry(WhiteBrush, bodyOut, torso);
            dc.DrawGeometry(null, legOut, frontNear);
            dc.DrawGeometry(null, legOut, backNear);
            dc.DrawGeometry(WhiteBrush, bodyOut, head);
        }

        var fill = CreateFrozenBrush(style.BodyColor);
        var farPen = CreateFrozenPen(DarkenSlightly(style.BodyColor, 0.08), 6.2);
        var nearPen = CreateFrozenPen(style.BodyColor, 6.6);

        dc.DrawGeometry(null, farPen, frontFar);
        dc.DrawGeometry(null, farPen, backFar);
        dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.2), tail);
        dc.DrawGeometry(fill, null, torso);
        dc.DrawGeometry(null, nearPen, frontNear);
        dc.DrawGeometry(null, nearPen, backNear);
        dc.DrawGeometry(fill, null, head);
        if (_active3DEffect) Draw3DWalkingShading(dc, style, torso, head, -16.0, -33.5, torsoY, 19.0, 11.2);

        DrawFace(dc, agent, style, -17.2, -31.8, isThreeQuarterSitting: false, forceWideEyes: true);
        dc.Pop();
    }

    // =========================================================================
    // BEING DRAGGED POSE (Adorable limp scruff-held "longcat" dangling under cursor!)
    // =========================================================================
    private static void DrawBeingDraggedPose(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        bool stickerOutline,
        double scale)
    {
        double wig = Math.Sin(agent.AnimPhase);

        // Elongated limp dangling torso hanging straight down from scruff (-52)!
        var torso = new StreamGeometry();
        using (var ctx = torso.Open())
        {
            ctx.BeginFigure(new WpfPoint(-9, -46), true, true);
            ctx.BezierTo(new WpfPoint(-12, -32), new WpfPoint(-11, -18), new WpfPoint(-8, -10), true, true);
            ctx.BezierTo(new WpfPoint(-4, -5), new WpfPoint(6, -5), new WpfPoint(10, -10), true, true);
            ctx.BezierTo(new WpfPoint(13, -18), new WpfPoint(12, -34), new WpfPoint(9, -46), true, true);
            ctx.BezierTo(new WpfPoint(4, -51), new WpfPoint(-4, -51), new WpfPoint(-9, -46), true, true);
        }
        torso.Freeze();

        // Head tucked right at top under the cursor's scruff-pinch!
        var head = BuildWalkHeadGeometry(style, -2.0, -52.0, 0, isRunning: false);

        // Limp dangling front & back paws gently wiggling!
        var frontL = BuildLegGeometry(-8, -36, -15 + wig * 2.5, -21);
        var frontR = BuildLegGeometry(6, -36, 13 - wig * 2.5, -21);
        var backL = BuildLegGeometry(-6, -12, -8 - wig * 2.0, 4);
        var backR = BuildLegGeometry(6, -12, 8 + wig * 2.0, 4);

        // Drooping gently swaying tail!
        var tail = BuildQuadraticCurve(
            new WpfPoint(8, -12),
            new WpfPoint(17 + wig * 3.0, -2),
            new WpfPoint(14 - wig * 4.0, 11));

        if (stickerOutline)
        {
            double bm = StickerMargin(scale);
            var pawOut = CreateFrozenPen(Colors.White, StrokeOutlineWidth(6.0, scale));
            var bodyOut = CreateFrozenPen(Colors.White, BodyOutlineWidth(scale));

            if (style.Species == CompanionSpecies.Bunny)
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(10, -10), 6.2 + bm, 5.8 + bm);
            else
                dc.DrawGeometry(null, CreateFrozenPen(Colors.White, StrokeOutlineWidth(5.0, scale)), tail);

            dc.DrawGeometry(null, pawOut, backL);
            dc.DrawGeometry(null, pawOut, backR);
            dc.DrawGeometry(WhiteBrush, bodyOut, torso);
            dc.DrawGeometry(null, pawOut, frontL);
            dc.DrawGeometry(null, pawOut, frontR);
            dc.DrawGeometry(WhiteBrush, bodyOut, head);
        }

        var fill = CreateFrozenBrush(style.BodyColor);
        var pawPen = CreateFrozenPen(style.BodyColor, 6.0);

        if (style.Species == CompanionSpecies.Bunny)
            dc.DrawEllipse(CreateFrozenBrush(style.AccentPatchColor), null, new WpfPoint(10, -10), 6.2, 5.8);
        else
            dc.DrawGeometry(null, CreateFrozenPen(style.BodyColor, 5.0), tail);

        dc.DrawGeometry(null, pawPen, backL);
        dc.DrawGeometry(null, pawPen, backR);
        dc.DrawGeometry(fill, null, torso);
        Draw3DGenericBodyShading(dc, style, torso, 0, -28, 12, 22);
        dc.DrawGeometry(null, pawPen, frontL);
        dc.DrawGeometry(null, pawPen, frontR);
        dc.DrawGeometry(fill, null, head);
        Draw3DGenericBodyShading(dc, style, head, -2.0, -52.0, 15, 15);

        // Coat markings on dangling tummy
        if (style.Pattern == CoatPattern.Tuxedo || style.Pattern == CoatPattern.ShibaCoat)
        {
            dc.PushClip(torso);
            dc.DrawEllipse(CreateFrozenBrush(style.SecondaryColor), null, new WpfPoint(0, -24), 6.5, 13.0);
            dc.Pop();
        }
        else if (style.Pattern == CoatPattern.Tabby)
        {
            dc.PushClip(torso);
            var sp = CreateFrozenPen(style.SecondaryColor, 2.4);
            dc.DrawLine(sp, new WpfPoint(-10, -30), new WpfPoint(10, -30));
            dc.DrawLine(sp, new WpfPoint(-10, -22), new WpfPoint(10, -22));
            dc.Pop();
        }

        // Cute surprised wide golden eyes looking up!
        DrawFace(dc, agent, style, -3.0, -50.0, isThreeQuarterSitting: false, forceWideEyes: true);
    }

    // =========================================================================
    // EXPRESSIVE ANIMATED FACE & GOLDEN RING EYES
    // =========================================================================
    private static void DrawFace(
        DrawingContext dc,
        CatAgent agent,
        CompanionStyle style,
        double faceCenterX,
        double faceCenterY,
        bool isThreeQuarterSitting,
        bool forceWideEyes = false,
        bool forceHappyEyes = false,
        bool showMeowMouth = false)
    {
        // Normalized local gaze direction (-X = forward toward nose, +X = glancing back over shoulder!)
        double gx = Math.Clamp(agent.FacingLeft ? agent.LookX : -agent.LookX, -1.0, 1.0);
        double gy = Math.Clamp(agent.LookY, -1.0, 1.0);

        // Keep eye sockets, nose, mouth, cheek puffs, and whiskers FIXED on the face —
        // ONLY the retinas/pupils glide smoothly inside the eyes to follow the cursor!
        double leftX = faceCenterX - (isThreeQuarterSitting ? 5.6 : 4.8);
        double rightX = faceCenterX + (isThreeQuarterSitting ? 5.4 : 4.8);
        double eyeY = faceCenterY;

        bool happy = forceHappyEyes || agent.State == CatActionState.Purring || agent.State == CatActionState.Grooming;
        bool wide = forceWideEyes || agent.State == CatActionState.Alert;

        if (happy)
        {
            // Happy upturned ^ ^ arcs!
            var pen = CreateFrozenPen(style.EyeRingColor, 2.2);
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(leftX - 3.0, eyeY + 1.2), new WpfPoint(leftX, eyeY - 3.4), new WpfPoint(leftX + 3.0, eyeY + 1.2)));
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(rightX - 3.3, eyeY + 1.2), new WpfPoint(rightX, eyeY - 3.6), new WpfPoint(rightX + 3.3, eyeY + 1.2)));
        }
        else if (agent.BlinkAmount > 0.82)
        {
            // Closed blink line
            var pen = CreateFrozenPen(style.EyeRingColor, 2.0);
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(leftX - 2.8, eyeY + 0.5), new WpfPoint(leftX, eyeY + 2.0), new WpfPoint(leftX + 2.8, eyeY + 0.5)));
            dc.DrawGeometry(null, pen, BuildQuadraticCurve(new WpfPoint(rightX - 3.5, eyeY + 0.5), new WpfPoint(rightX, eyeY + 2.1), new WpfPoint(rightX + 3.5, eyeY + 0.5)));
        }
        else
        {
            double openScale = Math.Max(0.18, 1.0 - agent.BlinkAmount * 0.9);
            double wideBoost = wide ? 1.16 : 1.0;

            // Left eye slightly foreshortened in 3/4 view — exact charm of the uploaded image!
            double leftRx = (isThreeQuarterSitting ? 2.9 : 3.25) * wideBoost;
            double leftRy = 4.45 * openScale * wideBoost;
            double rightRx = 4.1 * wideBoost;
            double rightRy = 4.45 * openScale * wideBoost;

            if (_active3DEffect)
            {
                // =====================================================================
                // 3D PIXAR-STYLE GLOSSY GLASS-MARBLE EYES — ONLY RETINA/PUPIL TRACKS CURSOR!
                // =====================================================================
                double irisL_Rx = (isThreeQuarterSitting ? 3.2 : 3.5) * wideBoost;
                double irisL_Ry = 4.55 * openScale * wideBoost;
                double irisR_Rx = 4.35 * wideBoost;
                double irisR_Ry = 4.55 * openScale * wideBoost;

                // Expressive retina/pupil travel strictly inside the fixed eye socket!
                double pupilL_Rx = Math.Max(1.3, irisL_Rx * 0.56);
                double pupilL_Ry = Math.Max(1.4, irisL_Ry * 0.60);
                double pupilR_Rx = Math.Max(1.5, irisR_Rx * 0.56);
                double pupilR_Ry = Math.Max(1.4, irisR_Ry * 0.60);

                double pupilOffLX = gx * Math.Max(0.8, irisL_Rx - pupilL_Rx - 0.15);
                double pupilOffRX = gx * Math.Max(1.0, irisR_Rx - pupilR_Rx - 0.15);
                double pupilOffY = gy * Math.Max(0.8, irisR_Ry - pupilR_Ry - 0.15);

                var irisGrad = Get3DIrisBrush(style.EyeRingColor);
                var darkPupil = CreateFrozenBrush(WpfColor.FromRgb(10, 12, 18));
                var lidShadowPen = CreateFrozenPen(WpfColor.FromArgb(145, 18, 20, 30), 1.5);
                bool showSclera = !IsDarkCoat(style.BodyColor);

                // Left glossy 3D eye (fixed socket, moving retina/pupil!)
                dc.PushTransform(new RotateTransform(isThreeQuarterSitting ? -7 : 0, leftX, eyeY));
                if (showSclera)
                    dc.DrawEllipse(WhiteBrush, null, new WpfPoint(leftX - 0.35, eyeY), irisL_Rx + 0.9, irisL_Ry + 0.55);
                dc.DrawEllipse(irisGrad, null, new WpfPoint(leftX, eyeY), irisL_Rx, irisL_Ry);
                dc.DrawEllipse(darkPupil, null, new WpfPoint(leftX + pupilOffLX, eyeY + pupilOffY), pupilL_Rx, pupilL_Ry);
                // Primary + secondary glossy 3D window catchlights (gliding subtly with retina!)
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(leftX + pupilOffLX * 0.45 - 0.95, eyeY + pupilOffY * 0.45 - 1.35 * openScale), 1.15, 1.25 * openScale);
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromArgb(185, 255, 255, 255)), null, new WpfPoint(leftX + 1.05, eyeY + 1.6 * openScale), 0.52, 0.52 * openScale);
                dc.DrawGeometry(null, lidShadowPen, BuildQuadraticCurve(
                    new WpfPoint(leftX - irisL_Rx, eyeY - irisL_Ry * 0.45),
                    new WpfPoint(leftX, eyeY - irisL_Ry * 1.12),
                    new WpfPoint(leftX + irisL_Rx, eyeY - irisL_Ry * 0.45)));
                dc.Pop();

                // Right glossy 3D eye (fixed socket, moving retina/pupil!)
                if (showSclera)
                    dc.DrawEllipse(WhiteBrush, null, new WpfPoint(rightX + 0.35, eyeY), irisR_Rx + 0.95, irisR_Ry + 0.55);
                dc.DrawEllipse(irisGrad, null, new WpfPoint(rightX, eyeY), irisR_Rx, irisR_Ry);
                dc.DrawEllipse(darkPupil, null, new WpfPoint(rightX + pupilOffRX, eyeY + pupilOffY), pupilR_Rx, pupilR_Ry);
                dc.DrawEllipse(WhiteBrush, null, new WpfPoint(rightX + pupilOffRX * 0.45 - 1.15, eyeY + pupilOffY * 0.45 - 1.35 * openScale), 1.3, 1.35 * openScale);
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromArgb(185, 255, 255, 255)), null, new WpfPoint(rightX + 1.3, eyeY + 1.6 * openScale), 0.58, 0.58 * openScale);
                dc.DrawGeometry(null, lidShadowPen, BuildQuadraticCurve(
                    new WpfPoint(rightX - irisR_Rx, eyeY - irisR_Ry * 0.45),
                    new WpfPoint(rightX, eyeY - irisR_Ry * 1.12),
                    new WpfPoint(rightX + irisR_Rx, eyeY - irisR_Ry * 0.45)));
            }
            else if (style.HollowRingEyes)
            {
                // Flat sticker mode: fixed golden ring, moving dark inner pupil!
                var ringBrush = CreateFrozenBrush(style.EyeRingColor);
                var pupilBrush = CreateFrozenBrush(style.EyePupilColor);
                double ringW = 1.95;

                double pupilOffX = gx * 1.35;
                double pupilOffY = gy * 1.35 * openScale;

                dc.PushTransform(new RotateTransform(isThreeQuarterSitting ? -8 : 0, leftX, eyeY));
                dc.DrawEllipse(ringBrush, null, new WpfPoint(leftX, eyeY), leftRx + ringW * 0.5, leftRy + ringW * 0.5);
                dc.DrawEllipse(
                    pupilBrush,
                    null,
                    new WpfPoint(leftX + pupilOffX * 0.8, eyeY + pupilOffY * 0.85),
                    Math.Max(1.0, leftRx - ringW * 0.55),
                    Math.Max(1.0, leftRy - ringW * 0.55));
                dc.Pop();

                dc.DrawEllipse(ringBrush, null, new WpfPoint(rightX, eyeY), rightRx + ringW * 0.5, rightRy + ringW * 0.5);
                dc.DrawEllipse(
                    pupilBrush,
                    null,
                    new WpfPoint(rightX + pupilOffX, eyeY + pupilOffY * 0.85),
                    Math.Max(1.1, rightRx - ringW * 0.55),
                    Math.Max(1.0, rightRy - ringW * 0.55));

                if (wide || agent.GazeFocus > 0.84)
                {
                    byte ga = (byte)(wide ? 210 : 135);
                    var glint = CreateFrozenBrush(WpfColor.FromArgb(ga, 255, 248, 224));
                    double gxGlint = pupilOffX * 0.6 - 0.65;
                    double gyGlint = pupilOffY * 0.6 - 1.2 * openScale;
                    dc.DrawEllipse(glint, null, new WpfPoint(leftX + gxGlint * 0.8, eyeY + gyGlint), wide ? 1.0 : 0.78, wide ? 1.0 : 0.78);
                    dc.DrawEllipse(glint, null, new WpfPoint(rightX + gxGlint, eyeY + gyGlint), wide ? 1.15 : 0.88, wide ? 1.15 : 0.88);
                }
            }
            else
            {
                // Solid kawaii eyes: fixed eye sockets, moving directional glint!
                var eyeBrush = CreateFrozenBrush(style.EyeRingColor);
                var glintBrush = CreateFrozenBrush(style.EyePupilColor);

                dc.DrawEllipse(eyeBrush, null, new WpfPoint(leftX, eyeY), leftRx, leftRy * 0.9);
                dc.DrawEllipse(eyeBrush, null, new WpfPoint(rightX, eyeY), rightRx * 0.92, rightRy * 0.9);

                double gxGlint = gx * 1.15 - 0.5;
                double gyGlint = gy * 1.1 - 0.9 * openScale;
                dc.DrawEllipse(glintBrush, null, new WpfPoint(leftX + gxGlint * 0.85, eyeY + gyGlint), 1.15, 1.15);
                dc.DrawEllipse(glintBrush, null, new WpfPoint(rightX + gxGlint, eyeY + gyGlint), 1.25, 1.25);
            }
        }

        // Cute 3D puffy muzzle cushions, rosy 3D nose, smile & delicate curved whiskers!
        double midX = (leftX + rightX) * 0.5 - 0.5;
        double noseY = eyeY + 4.9;

        if (_active3DEffect && style.Id != "black-cat")
        {
            // Fluffy cream 3D cheek muzzle puffs (exact charm of the uploaded 3D silver kitten!)
            var puffBrush = CreateFrozenBrush(style.Id == "cloud-3d"
                ? WpfColor.FromArgb(235, 245, 247, 252)
                : WpfColor.FromArgb(145, 255, 252, 248));
            dc.DrawEllipse(puffBrush, null, new WpfPoint(midX - 2.4, noseY + 1.5), 3.1, 2.2);
            dc.DrawEllipse(puffBrush, null, new WpfPoint(midX + 2.4, noseY + 1.5), 3.1, 2.2);

            // Happy little smiling mouth (or open happy pink mouth like the uploaded kitten!)
            bool openSmile = showMeowMouth || style.Id == "cloud-3d" || agent.State == CatActionState.Purring;
            if (openSmile)
            {
                double openH = showMeowMouth ? 2.6 + Math.Abs(Math.Sin(agent.AnimPhase)) * 1.4 : 2.3;
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(118, 36, 48)), null, new WpfPoint(midX, noseY + 3.4), 2.8, openH);
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(238, 128, 146)), null, new WpfPoint(midX, noseY + 4.1), 1.9, openH * 0.62);
            }
            else
            {
                var smilePen = CreateFrozenPen(WpfColor.FromRgb(95, 78, 86), 1.0);
                dc.DrawGeometry(null, smilePen, BuildQuadraticCurve(new WpfPoint(midX - 2.6, noseY + 2.1), new WpfPoint(midX - 1.2, noseY + 3.4), new WpfPoint(midX, noseY + 2.1)));
                dc.DrawGeometry(null, smilePen, BuildQuadraticCurve(new WpfPoint(midX, noseY + 2.1), new WpfPoint(midX + 1.2, noseY + 3.4), new WpfPoint(midX + 2.6, noseY + 2.1)));
            }

            // Glossy rosy 3D button nose with tiny white highlight dot!
            dc.DrawEllipse(CreateFrozenBrush(style.NoseColor), null, new WpfPoint(midX, noseY), 2.1, 1.45);
            dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromArgb(190, 255, 255, 255)), null, new WpfPoint(midX - 0.5, noseY - 0.45), 0.7, 0.45);

            // Delicate curved Pixar-style translucent whiskers
            var whiskerPen = CreateFrozenPen(WpfColor.FromArgb(155, 255, 255, 255), 0.75);
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX - 3.6, noseY + 1.2), new WpfPoint(midX - 9.0, noseY + 0.6), new WpfPoint(midX - 13.5, noseY + 2.4)));
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX - 3.4, noseY + 2.2), new WpfPoint(midX - 8.5, noseY + 2.6), new WpfPoint(midX - 12.2, noseY + 4.8)));
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX + 3.6, noseY + 1.2), new WpfPoint(midX + 9.2, noseY + 0.6), new WpfPoint(midX + 13.8, noseY + 2.4)));
            dc.DrawGeometry(null, whiskerPen, BuildQuadraticCurve(new WpfPoint(midX + 3.4, noseY + 2.2), new WpfPoint(midX + 8.8, noseY + 2.6), new WpfPoint(midX + 12.6, noseY + 4.8)));
        }
        else
        {
            // Classic minimal nose & open Meow mouth
            if (style.Id != "black-cat")
            {
                dc.DrawEllipse(CreateFrozenBrush(style.NoseColor), null, new WpfPoint(midX, noseY + 0.3), 1.7, 1.2);
            }
            if (showMeowMouth)
            {
                double openH = 2.4 + Math.Abs(Math.Sin(agent.AnimPhase)) * 1.4;
                dc.DrawEllipse(CreateFrozenBrush(WpfColor.FromRgb(236, 128, 152)), null, new WpfPoint(midX, noseY + 1.9), 2.4, openH);
            }
        }
    }

    // =========================================================================
    // PARTICLES (Paw Prints, Hearts, Zzz, Sparkles, Alert !, Dust)
    // =========================================================================
    private static void DrawParticle(DrawingContext dc, Particle p, bool stickerOutline, double dpiScale)
    {
        double alpha = p.Kind switch
        {
            ParticleKind.PawPrint => (1.0 - p.Progress) * 0.45,
            ParticleKind.DustPuff => (1.0 - p.Progress) * 0.55,
            ParticleKind.TearScrap => p.Progress < 0.62 ? 1.0 : 1.0 - (p.Progress - 0.62) / 0.38,
            ParticleKind.SlapSwipe => 1.0 - p.Progress * p.Progress,
            ParticleKind.SpeechBubble or ParticleKind.AlertBang => p.Progress < 0.75 ? 1.0 : 1.0 - (p.Progress - 0.75) / 0.25,
            _ => p.Progress < 0.15 ? 0.35 + (p.Progress / 0.15) * 0.65 : 1.0 - (p.Progress - 0.15) / 0.85
        };
        byte a = (byte)Math.Clamp(alpha * 255, 0, 255);
        if (a < 4) return;

        var col = WpfColor.FromArgb(a, p.Color.R, p.Color.G, p.Color.B);
        var brush = CreateFrozenBrush(col);

        switch (p.Kind)
        {
            case ParticleKind.PawPrint:
                dc.PushTransform(new TranslateTransform(p.X, p.Y));
                dc.PushTransform(new RotateTransform(p.AngleDeg));
                dc.PushTransform(new ScaleTransform(p.Scale, p.Scale));

                if (stickerOutline)
                {
                    var halo = CreateFrozenBrush(WpfColor.FromArgb((byte)(a * 0.75), 255, 255, 255));
                    dc.DrawEllipse(halo, null, new WpfPoint(0, 1.5), 4.6, 3.9);
                }

                // Main pad + 3 tiny toe beans
                dc.DrawEllipse(brush, null, new WpfPoint(0, 2.0), 3.1, 2.4);
                dc.DrawEllipse(brush, null, new WpfPoint(-3.2, -1.6), 1.35, 1.6);
                dc.DrawEllipse(brush, null, new WpfPoint(0.0, -2.8), 1.35, 1.6);
                dc.DrawEllipse(brush, null, new WpfPoint(3.2, -1.6), 1.35, 1.6);

                dc.Pop();
                dc.Pop();
                dc.Pop();
                break;

            case ParticleKind.TearScrap:
                dc.PushTransform(new TranslateTransform(p.X, p.Y));
                dc.PushTransform(new RotateTransform(p.AngleDeg));
                dc.PushTransform(new ScaleTransform(p.Scale, p.Scale));
                var scrapGeo = new StreamGeometry();
                using (var ctx = scrapGeo.Open())
                {
                    ctx.BeginFigure(new WpfPoint(-4.2, -2.0), true, true);
                    ctx.LineTo(new WpfPoint(2.8, -3.4), true, false);
                    ctx.LineTo(new WpfPoint(4.6, 1.6), true, false);
                    ctx.LineTo(new WpfPoint(-1.8, 3.2), true, false);
                }
                scrapGeo.Freeze();
                dc.DrawGeometry(brush, CreateFrozenPen(WpfColor.FromArgb((byte)(a * 0.78), 112, 120, 140), 0.9), scrapGeo);
                dc.Pop();
                dc.Pop();
                dc.Pop();
                break;

            case ParticleKind.DustPuff:
                double r = (3.5 + p.Progress * 5.0) * p.Scale;
                dc.DrawEllipse(brush, null, new WpfPoint(p.X, p.Y), r, r * 0.8);
                break;

            case ParticleKind.Heart:
                dc.PushTransform(new TranslateTransform(p.X, p.Y));
                double hs = p.Scale * (0.85 + Math.Sin(p.Progress * Math.PI) * 0.35);
                dc.PushTransform(new ScaleTransform(hs, hs));

                var heartGeo = BuildHeartGeometry();
                if (stickerOutline)
                {
                    var wPen = CreateFrozenPen(WpfColor.FromArgb(a, 255, 255, 255), 3.2);
                    dc.DrawGeometry(null, wPen, heartGeo);
                }
                dc.DrawGeometry(brush, null, heartGeo);

                dc.Pop();
                dc.Pop();
                break;

            case ParticleKind.Sparkle:
                dc.PushTransform(new TranslateTransform(p.X, p.Y));
                double ss = p.Scale * (1.0 - p.Progress * 0.4) * 5.5;
                var star = BuildFourPointStar(ss);
                dc.DrawGeometry(brush, null, star);
                dc.Pop();
                break;

            case ParticleKind.SlapSwipe:
                dc.PushTransform(new TranslateTransform(p.X, p.Y));
                double sDir = p.FacingLeft ? 1.0 : -1.0;
                dc.PushTransform(new ScaleTransform(p.Scale * sDir * (0.75 + p.Progress * 0.55), p.Scale * (0.75 + p.Progress * 0.55)));
                var swipe1 = BuildQuadraticCurve(new WpfPoint(6, -15), new WpfPoint(-8, -6), new WpfPoint(-10, 12));
                var swipe2 = BuildQuadraticCurve(new WpfPoint(12, -10), new WpfPoint(-1, -2), new WpfPoint(-3, 14));
                var swipe3 = BuildQuadraticCurve(new WpfPoint(1, -18), new WpfPoint(-12, -8), new WpfPoint(-14, 7));

                if (stickerOutline)
                {
                    var wSwipe = CreateFrozenPen(WpfColor.FromArgb(a, 255, 255, 255), 5.2);
                    dc.DrawGeometry(null, wSwipe, swipe1);
                    dc.DrawGeometry(null, wSwipe, swipe2);
                    dc.DrawGeometry(null, wSwipe, swipe3);
                }

                var gSwipe = CreateFrozenPen(col, 2.4);
                dc.DrawGeometry(null, gSwipe, swipe1);
                dc.DrawGeometry(null, gSwipe, swipe2);
                dc.DrawGeometry(null, gSwipe, swipe3);
                dc.Pop();
                dc.Pop();
                break;

            case ParticleKind.TussleCloud:
                // Classic boiling white Tom & Jerry cartoon fight cloud + "POW!" burst!
                dc.PushTransform(new TranslateTransform(p.X, p.Y));
                double cloudScale = p.Scale * (0.75 + Math.Sin(p.Progress * Math.PI) * 0.45);
                dc.PushTransform(new ScaleTransform(cloudScale, cloudScale));

                var cloudWhite = CreateFrozenBrush(WpfColor.FromArgb(a, 250, 251, 255));
                var cloudRim = CreateFrozenPen(WpfColor.FromArgb((byte)(a * 0.65), 188, 192, 206), 2.2);
                double spinT = p.Age * 12.0;
                for (int i = 0; i < 6; i++)
                {
                    double ang = spinT + i * (Math.PI * 2.0 / 6.0);
                    double ox = Math.Cos(ang) * 16.0;
                    double oy = Math.Sin(ang) * 11.5;
                    double pr = 14.5 + Math.Sin(ang * 2.0) * 3.0;
                    dc.DrawEllipse(cloudWhite, cloudRim, new WpfPoint(ox, oy), pr, pr * 0.88);
                }
                dc.DrawEllipse(cloudWhite, null, new WpfPoint(0, 0), 17, 14);

                // Flashing comic "POW!" / "BAP!" text inside the dust cloud!
                var powText = new FormattedText(
                    string.IsNullOrEmpty(p.Text) ? "POW!" : p.Text,
                    CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight,
                    ParticleTypeface,
                    14.5,
                    CreateFrozenBrush(WpfColor.FromArgb(a, 232, 138, 22)),
                    Math.Max(1.0, dpiScale));
                var powGeo = powText.BuildGeometry(new WpfPoint(-powText.Width / 2, -powText.Height / 2));
                dc.DrawGeometry(null, CreateFrozenPen(WpfColor.FromArgb(a, 255, 255, 255), 3.2), powGeo);
                dc.DrawText(powText, new WpfPoint(-powText.Width / 2, -powText.Height / 2));

                dc.Pop();
                dc.Pop();
                break;

            case ParticleKind.SpeechBubble:
                var bText = new FormattedText(
                    p.Text,
                    CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight,
                    ParticleTypeface,
                    12.5 * p.Scale,
                    CreateFrozenBrush(WpfColor.FromArgb(a, 24, 26, 34)),
                    Math.Max(1.0, dpiScale));

                double padX = 9 * p.Scale;
                double padY = 4.5 * p.Scale;
                double bw = bText.Width + padX * 2;
                double bh = bText.Height + padY * 2;
                var rect = new Rect(p.X - bw / 2, p.Y - bh / 2, bw, bh);

                var bubbleFill = CreateFrozenBrush(WpfColor.FromArgb(a, 255, 255, 255));
                var bubbleBorder = CreateFrozenPen(WpfColor.FromArgb((byte)(a * 0.85), 32, 34, 44), 1.6);

                dc.DrawRoundedRectangle(bubbleFill, bubbleBorder, rect, 10 * p.Scale, 10 * p.Scale);
                // Little speech pointer triangle
                var tip = BuildTriangle(
                    new WpfPoint(p.X - 4 * p.Scale, rect.Bottom - 1),
                    new WpfPoint(p.X + 4 * p.Scale, rect.Bottom - 1),
                    new WpfPoint(p.X, rect.Bottom + 5.5 * p.Scale));
                dc.DrawGeometry(bubbleFill, null, tip);
                dc.DrawText(bText, new WpfPoint(rect.Left + padX, rect.Top + padY));
                break;

            case ParticleKind.Zzz:
            case ParticleKind.AlertBang:
                var ft = new FormattedText(
                    p.Text,
                    CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight,
                    ParticleTypeface,
                    (p.Kind == ParticleKind.AlertBang ? 17 : 14) * p.Scale,
                    brush,
                    Math.Max(1.0, dpiScale));

                if (stickerOutline)
                {
                    var outlineGeo = ft.BuildGeometry(new WpfPoint(p.X - ft.Width / 2, p.Y - ft.Height / 2));
                    dc.DrawGeometry(null, CreateFrozenPen(WpfColor.FromArgb(a, 255, 255, 255), 3.4), outlineGeo);
                }
                dc.DrawText(ft, new WpfPoint(p.X - ft.Width / 2, p.Y - ft.Height / 2));
                break;
        }
    }

    // =========================================================================
    // GEOMETRY HELPERS
    // =========================================================================
    private static StreamGeometry BuildLegGeometry(double x1, double y1, double x2, double y2)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        double midX = (x1 + x2) * 0.5 + (x1 < 0 ? 1.8 : -2.2);
        double midY = (y1 + y2) * 0.5;
        ctx.BeginFigure(new WpfPoint(x1, y1), false, false);
        ctx.QuadraticBezierTo(new WpfPoint(midX, midY), new WpfPoint(x2, y2), true, true);
        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildRoundedSegment(WpfPoint a, WpfPoint b)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(a, false, false);
        ctx.LineTo(b, true, true);
        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildQuadraticCurve(WpfPoint p0, WpfPoint p1, WpfPoint p2)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(p0, false, false);
        ctx.QuadraticBezierTo(p1, p2, true, true);
        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildTriangle(WpfPoint a, WpfPoint b, WpfPoint c)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(a, true, true);
        ctx.LineTo(b, true, true);
        ctx.LineTo(c, true, true);
        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildHeartGeometry()
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new WpfPoint(0, 5), true, true);
        ctx.BezierTo(new WpfPoint(-7, 0), new WpfPoint(-8, -7), new WpfPoint(-3.5, -7), true, true);
        ctx.BezierTo(new WpfPoint(-1, -7), new WpfPoint(0, -4.5), new WpfPoint(0, -4.5), true, true);
        ctx.BezierTo(new WpfPoint(0, -4.5), new WpfPoint(1, -7), new WpfPoint(3.5, -7), true, true);
        ctx.BezierTo(new WpfPoint(8, -7), new WpfPoint(7, 0), new WpfPoint(0, 5), true, true);
        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildFourPointStar(double r)
    {
        double inner = r * 0.3;
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new WpfPoint(0, -r), true, true);
        ctx.LineTo(new WpfPoint(inner, -inner), true, true);
        ctx.LineTo(new WpfPoint(r, 0), true, true);
        ctx.LineTo(new WpfPoint(inner, inner), true, true);
        ctx.LineTo(new WpfPoint(0, r), true, true);
        ctx.LineTo(new WpfPoint(-inner, inner), true, true);
        ctx.LineTo(new WpfPoint(-r, 0), true, true);
        ctx.LineTo(new WpfPoint(-inner, -inner), true, true);
        g.Freeze();
        return g;
    }

    private static bool IsLightCoat(WpfColor c)
    {
        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        return luminance > 0.85;
    }

    private static bool IsDarkCoat(WpfColor c)
    {
        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        return luminance < 0.25;
    }

    private static WpfColor DarkenSlightly(WpfColor c, double amount)
    {
        double factor = 1.0 - amount;
        return WpfColor.FromArgb(
            c.A,
            (byte)(c.R * factor),
            (byte)(c.G * factor),
            (byte)(c.B * factor));
    }
}
