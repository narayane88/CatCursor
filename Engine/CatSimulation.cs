using CatCursor.Audio;
using CatCursor.Models;

namespace CatCursor.Engine;

public sealed class CatSimulation
{
    public List<CatAgent> Agents { get; } = [];
    public List<Particle> Particles { get; } = [];
    public ToyDot ToyDot { get; } = new();
    public CartoonRat Rat { get; } = new();
    public MouseHole Hole { get; } = new();

    private readonly Random _rng = new();
    private double _lastCursorX;
    private double _lastCursorY;
    private double _cursorIdleTimer;
    private double _nextIdleEventAt = 13.0;
    private double _freeRoamRatTimer = 6.5;
    private bool _manualRatSpawn;
    private double _lastScreenW = 1280;
    private double _lastScreenH = 720;
    private bool _wasLeftDown;
    private bool _wasRightDown;
    private double _timeSinceLastLeftClick = 10.0;
    private double _dragStartX;
    private double _dragStartY;
    private bool _isDragging;
    private CatAgent? _dragCandidateCat;
    private CatAgent? _grabbedCat;
    private double _smoothCursorVx;
    private double _smoothCursorVy;
    private bool _initialized;

    public void Initialize(double initialX, double initialY, AppSettings settings)
    {
        _lastCursorX = initialX;
        _lastCursorY = initialY;
        ToyDot.X = initialX;
        ToyDot.Y = initialY;
        _initialized = true;
        SyncCompanions(settings, initialX, initialY);
    }

    public void SyncCompanions(AppSettings settings, double anchorX, double anchorY)
    {
        var primaryStyle = CompanionStyle.GetById(settings.CompanionId);
        int desiredCount = Math.Clamp(settings.CompanionCount, 1, 3);

        while (Agents.Count > desiredCount)
        {
            Agents.RemoveAt(Agents.Count - 1);
        }

        while (Agents.Count < desiredCount)
        {
            int idx = Agents.Count;
            var style = PickCompanionStyleForSlot(primaryStyle, idx);
            // Spread companions cleanly across different screen spots so they immediately feel independent!
            double offsetX = idx == 0 ? 52 : (idx == 1 ? -110 : 150);
            double offsetY = idx == 0 ? -10 : (idx == 1 ? 45 : 70);
            Agents.Add(new CatAgent(idx, style, anchorX + offsetX, anchorY + offsetY, idx * 37));
        }

        for (int i = 0; i < Agents.Count; i++)
        {
            Agents[i].Style = PickCompanionStyleForSlot(primaryStyle, i);
        }
    }

    private static CompanionStyle PickCompanionStyleForSlot(CompanionStyle primary, int slot)
    {
        if (slot == 0) return primary;
        var all = CompanionStyle.All;
        int primaryIdx = 0;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Id == primary.Id)
            {
                primaryIdx = i;
                break;
            }
        }
        return all[(primaryIdx + slot) % all.Count];
    }

    public void PetAll(double scale = 1.0)
    {
        foreach (var agent in Agents)
        {
            agent.ForceState(CatActionState.Purring, Particles, scale);
        }
    }

    public void TriggerAllState(CatActionState state, double scale = 1.0)
    {
        foreach (var agent in Agents)
        {
            agent.ForceState(state, Particles, scale);
        }
    }

    public void DropToyAt(double x, double y)
    {
        ToyDot.IsDroppedToy = true;
        ToyDot.X = x;
        ToyDot.Y = y;
        ToyDot.Vx = 160;
        ToyDot.Vy = -90;
        ToyDot.Squash = 0.25;
    }

    public void RecallToy()
    {
        ToyDot.IsDroppedToy = false;
        ToyDot.Vx = 0;
        ToyDot.Vy = 0;
    }

    public void SpawnRat(double scale, bool manual = true)
    {
        double w = Math.Max(420, _lastScreenW);
        double h = Math.Max(320, _lastScreenH);

        // Tear open the screen on the left or right mid-lower desktop area!
        bool onLeft = _rng.NextDouble() < 0.5;
        Hole.Active = true;
        Hole.Closing = false;
        Hole.SlitProgress = 0.02;
        Hole.OpenScale = 0.0;
        Hole.AnimTime = 0.0;
        Hole.RipPawsAlpha = 0.0;
        Hole.ScrapSpawnedCount = 0;
        Hole.Seed = _rng.Next(1, 100000);
        Hole.TiltDeg = (onLeft ? 1.0 : -1.0) * (2.5 + _rng.NextDouble() * 4.5);
        Hole.OnLeftSide = onLeft;
        Hole.X = onLeft
            ? Math.Clamp(w * (0.11 + _rng.NextDouble() * 0.16), 76 * scale, w * 0.36)
            : Math.Clamp(w * (0.73 + _rng.NextDouble() * 0.16), w * 0.64, w - 76 * scale);
        Hole.Y = Math.Clamp(h * (0.42 + _rng.NextDouble() * 0.36), 130 * scale, h - 68 * scale);

        Rat.Active = true;
        Rat.Phase = RatPhase.TearingOpen;
        Rat.PhaseTimer = 0;
        Rat.CarryingCheese = _rng.NextDouble() < 0.8;
        Rat.X = Hole.X;
        Rat.Y = Hole.Y;
        Rat.FacingLeft = !onLeft;
        Rat.Vx = 0;
        Rat.Vy = 0;
        Rat.RunPhase = 0;
        Rat.LifeTimer = 0;
        Rat.MaxChaseDuration = 8.5 + _rng.NextDouble() * 4.5;
        Rat.WaypointX = w * (0.25 + _rng.NextDouble() * 0.5);
        Rat.WaypointY = Math.Clamp(h * (0.25 + _rng.NextDouble() * 0.52), 90 * scale, h - 85 * scale);
        Rat.WaypointTimer = 1.2;
        Rat.SqueakCooldown = 0.8;
        Rat.TussleCooldown = 2.0;
        Rat.HopHeight = 0;
        _manualRatSpawn = manual;

        Particles.Add(new Particle
        {
            Kind = ParticleKind.SpeechBubble,
            X = Hole.X,
            Y = Hole.Y - 62 * scale,
            Vx = 0,
            Vy = -14,
            Scale = scale * 0.88,
            Lifetime = 0.82,
            Color = System.Windows.Media.Color.FromRgb(40, 42, 52),
            Text = _rng.NextDouble() < 0.55 ? "RIIIIP!" : "RIP!"
        });
        CatVoiceEngine.Play(CatVoiceKind.Squeak);
    }

    private void SpawnTearScrap(double x, double y, double scale, bool burstOutward = false)
    {
        bool goLeft = _rng.NextDouble() < 0.5;
        double speedX = (burstOutward ? 55 : 28) + _rng.NextDouble() * (burstOutward ? 85 : 52);
        double speedY = -45 - _rng.NextDouble() * 75;
        byte shade = (byte)(232 + _rng.Next(22));
        Particles.Add(new Particle
        {
            Kind = ParticleKind.TearScrap,
            X = x + (_rng.NextDouble() - 0.5) * 10 * scale,
            Y = y + (_rng.NextDouble() - 0.5) * 10 * scale,
            Vx = (goLeft ? -speedX : speedX) * scale,
            Vy = speedY * scale,
            AngleDeg = _rng.NextDouble() * 360.0,
            Scale = (0.72 + _rng.NextDouble() * 0.55) * scale,
            Lifetime = 0.65 + _rng.NextDouble() * 0.42,
            Color = System.Windows.Media.Color.FromRgb(shade, (byte)(shade + 2), 255),
            FacingLeft = goLeft
        });
    }

    public void Update(
        double dt,
        double cursorX,
        double cursorY,
        bool isLeftMouseDown,
        bool isRightMouseDown,
        double screenWidth,
        double screenHeight,
        AppSettings settings)
    {
        if (!_initialized)
        {
            Initialize(cursorX, cursorY, settings);
        }

        if (settings.IsPaused) return;

        dt = Math.Clamp(dt, 0.001, 0.05);
        _timeSinceLastLeftClick += dt;
        if (screenWidth > 100) _lastScreenW = screenWidth;
        if (screenHeight > 100) _lastScreenH = screenHeight;

        double cursorMove = double.Hypot(cursorX - _lastCursorX, cursorY - _lastCursorY);
        if (cursorMove > 2.5)
        {
            _cursorIdleTimer = 0;
            _nextIdleEventAt = 12.0 + _rng.NextDouble() * 7.0;

            // In FollowCursor/Zoomies mode, if user moves mouse actively during an idle rat chase, Jerry zips back into the torn screen!
            if (settings.BehaviorMode != BehaviorMode.FreeRoam &&
                Rat.Active &&
                !Rat.IsEscaping &&
                !_manualRatSpawn &&
                cursorMove > 14.0)
            {
                if (Rat.Phase == RatPhase.TearingOpen || Rat.Phase == RatPhase.PeekingOut)
                {
                    Rat.Active = false;
                    Rat.Phase = RatPhase.Hidden;
                    Hole.Closing = true;
                    _manualRatSpawn = false;
                }
                else
                {
                    TriggerRatDashToHole(settings.Scale, "Eek!");
                }
            }
        }
        else
        {
            _cursorIdleTimer += dt;
        }
        bool cursorMovedRecently = _cursorIdleTimer < 0.8;

        // FREE ROAM / AVOID CURSOR: Automatically kick off Tom & Jerry cartoon chases on the desktop!
        if ((settings.BehaviorMode == BehaviorMode.FreeRoam || settings.BehaviorMode == BehaviorMode.AvoidCursor) &&
            settings.EnableIdleRatChase &&
            !Rat.Active &&
            !Hole.Active &&
            !ToyDot.IsDroppedToy)
        {
            _freeRoamRatTimer -= dt;
            if (_freeRoamRatTimer <= 0)
            {
                _freeRoamRatTimer = 8.5 + _rng.NextDouble() * 7.5;
                if (_rng.NextDouble() < 0.72)
                {
                    SpawnRat(settings.Scale, manual: false);
                }
                else if (Agents.Count > 0 && Agents[0].State == CatActionState.Sitting)
                {
                    Agents[0].ForceState(_rng.NextDouble() < 0.5 ? CatActionState.Sleeping : CatActionState.RollOver, Particles, settings.Scale);
                }
            }
        }

        // FOLLOW / ZOOMIES IDLE: When mouse is idle ("not working"), randomly choose Sleeping or Tom & Jerry chase!
        if (!cursorMovedRecently &&
            settings.BehaviorMode != BehaviorMode.FreeRoam &&
            settings.BehaviorMode != BehaviorMode.SitAndWatch &&
            settings.EnableIdleRatChase &&
            !Rat.Active &&
            !Hole.Active &&
            !ToyDot.IsDroppedToy &&
            _cursorIdleTimer >= _nextIdleEventAt)
        {
            _nextIdleEventAt = _cursorIdleTimer + 14.0 + _rng.NextDouble() * 10.0;
            if (_rng.NextDouble() < 0.55)
            {
                SpawnRat(settings.Scale, manual: false);
            }
            else
            {
                foreach (var a in Agents)
                {
                    if (a.State == CatActionState.Sitting)
                    {
                        a.ForceState(CatActionState.Sleeping, Particles, settings.Scale);
                    }
                }
            }
        }

        bool leftClickJustPressed = isLeftMouseDown && !_wasLeftDown;
        bool rightClickJustPressed = isRightMouseDown && !_wasRightDown;
        bool leftDoubleClick = false;
        bool dragJustReleased = false;

        double rawVx = (cursorX - _lastCursorX) / dt;
        double rawVy = (cursorY - _lastCursorY) / dt;
        double velSmooth = 1.0 - Math.Pow(0.001, dt);
        _smoothCursorVx += (rawVx - _smoothCursorVx) * velSmooth;
        _smoothCursorVy += (rawVy - _smoothCursorVy) * velSmooth;

        if (leftClickJustPressed)
        {
            _dragStartX = cursorX;
            _dragStartY = cursorY;
            _isDragging = false;
            _dragCandidateCat = null;
            _grabbedCat = null;

            // Allow picking up & dragging ANY cat when NOT in FollowCursor mode!
            if (settings.BehaviorMode != BehaviorMode.FollowCursor)
            {
                _dragCandidateCat = FindCatUnderCursor(cursorX, cursorY, settings.Scale);
            }

            if (_timeSinceLastLeftClick < 0.34)
            {
                leftDoubleClick = true;
                _timeSinceLastLeftClick = 10.0;
            }
            else
            {
                _timeSinceLastLeftClick = 0;
            }
        }
        else if (isLeftMouseDown)
        {
            double dragDist = double.Hypot(cursorX - _dragStartX, cursorY - _dragStartY);
            if (_dragCandidateCat != null && _grabbedCat == null && settings.BehaviorMode != BehaviorMode.FollowCursor)
            {
                if (dragDist > 6.0)
                {
                    _grabbedCat = _dragCandidateCat;
                    _grabbedCat.BeginUserDrag(cursorX, cursorY, Particles, settings.Scale);
                }
            }
            else if (_grabbedCat == null && !_isDragging && dragDist > 14.0)
            {
                _isDragging = true;
            }
        }
        else if (_wasLeftDown)
        {
            if (_grabbedCat != null)
            {
                _grabbedCat.EndUserDrag(cursorX, cursorY, screenWidth, screenHeight, Particles, settings.Scale);
                _grabbedCat = null;
            }
            _dragCandidateCat = null;

            if (_isDragging)
            {
                dragJustReleased = true;
                _isDragging = false;
            }
        }

        // If user switches to FollowCursor mid-drag, release any grabbed cat cleanly
        if (_grabbedCat != null && settings.BehaviorMode == BehaviorMode.FollowCursor)
        {
            _grabbedCat.EndUserDrag(cursorX, cursorY, screenWidth, screenHeight, Particles, settings.Scale);
            _grabbedCat = null;
            _dragCandidateCat = null;
        }

        _wasLeftDown = isLeftMouseDown;
        _wasRightDown = isRightMouseDown;
        _lastCursorX = cursorX;
        _lastCursorY = cursorY;

        UpdateToyDot(dt, cursorX, cursorY, screenWidth, screenHeight, settings.Scale);
        UpdateRat(dt, screenWidth, screenHeight, settings);

        // Determine which cat is closest to the cursor so clicks don't trigger all 3 cats identically!
        int closestIndex = 0;
        double minCursorDist = double.MaxValue;
        for (int i = 0; i < Agents.Count; i++)
        {
            double d = double.Hypot(Agents[i].X - cursorX, Agents[i].Y - cursorY);
            if (d < minCursorDist)
            {
                minCursorDist = d;
                closestIndex = i;
            }
        }

        foreach (var agent in Agents)
        {
            bool isThisCatGrabbed = ReferenceEquals(agent, _grabbedCat);
            bool allowClickReaction = _grabbedCat == null && _dragCandidateCat == null;
            agent.Update(
                dt,
                cursorX,
                cursorY,
                cursorMovedRecently,
                leftClickJustPressed && allowClickReaction,
                leftDoubleClick && allowClickReaction,
                rightClickJustPressed,
                _isDragging && _grabbedCat == null,
                dragJustReleased,
                isThisCatGrabbed,
                _smoothCursorVx,
                _smoothCursorVy,
                screenWidth,
                screenHeight,
                settings,
                ToyDot,
                Rat,
                Agents,
                agent.Index == closestIndex,
                Particles);
        }

        UpdateParticles(dt);
    }

    private CatAgent? FindCatUnderCursor(double cursorX, double cursorY, double scale)
    {
        CatAgent? hit = null;
        double bestDist = double.MaxValue;
        double hitRadius = 42.0 * Math.Max(0.75, scale);

        // Search front-to-back (higher Y drawn on top)
        foreach (var agent in Agents)
        {
            double centerX = agent.X;
            double centerY = agent.Y - 26.0 * scale;
            double d = double.Hypot(cursorX - centerX, cursorY - centerY);
            if (d <= hitRadius && d < bestDist)
            {
                bestDist = d;
                hit = agent;
            }
        }

        return hit;
    }

    private void TriggerRatDashToHole(double scale, string shout)
    {
        if (Rat.Phase == RatPhase.DashingToHole || Rat.Phase == RatPhase.GigglingInHole) return;
        Rat.Phase = RatPhase.DashingToHole;
        Rat.PhaseTimer = 0;
        Particles.Add(new Particle
        {
            Kind = ParticleKind.SpeechBubble,
            X = Rat.X,
            Y = Rat.Y - 30 * scale,
            Vx = 0,
            Vy = -14,
            Scale = scale * 0.85,
            Lifetime = 1.0,
            Color = System.Windows.Media.Color.FromRgb(40, 42, 52),
            Text = shout
        });
    }

    private void UpdateRat(double dt, double screenWidth, double screenHeight, AppSettings settings)
    {
        double scale = settings.Scale;

        // Animate Screen Tear opening, subtle flutter, and zip-closing!
        if (Hole.Active)
        {
            Hole.AnimTime += dt;

            if (Hole.Closing)
            {
                // Stage 1: Rat's paws pull the curled screen flaps shut
                if (Hole.OpenScale > 0.01)
                {
                    Hole.OpenScale = Math.Max(0.0, Hole.OpenScale - dt * 3.4);
                    Hole.RipPawsAlpha = Math.Clamp(Hole.OpenScale * 2.2, 0.0, 1.0);
                }
                else
                {
                    // Stage 2: Vertical seam zips smoothly back up and heals!
                    Hole.RipPawsAlpha = 0.0;
                    Hole.SlitProgress = Math.Max(0.0, Hole.SlitProgress - dt * 4.4);
                    if (Hole.SlitProgress <= 0.01)
                    {
                        Hole.Active = false;
                        Hole.Closing = false;
                        Particles.Add(new Particle
                        {
                            Kind = ParticleKind.Sparkle,
                            X = Hole.X,
                            Y = Hole.Y - 24 * scale,
                            Vx = 0,
                            Vy = -8,
                            Scale = 1.0 * scale,
                            Lifetime = 0.45,
                            Color = System.Windows.Media.Color.FromRgb(245, 248, 255)
                        });
                    }
                }
            }
            else if (!Rat.Active || Rat.Phase != RatPhase.TearingOpen)
            {
                // Keep torn screen smoothly settled open while rat is peeking, chasing, or giggling
                Hole.SlitProgress = 1.0;
                Hole.OpenScale += (1.0 - Hole.OpenScale) * Math.Min(1.0, dt * 12.0);
                double targetPaws = (Rat.Active && (Rat.Phase == RatPhase.PeekingOut || Rat.Phase == RatPhase.GigglingInHole)) ? 1.0 : 0.0;
                Hole.RipPawsAlpha += (targetPaws - Hole.RipPawsAlpha) * Math.Min(1.0, dt * 11.0);
            }
        }

        if (!Rat.Active) return;

        Rat.LifeTimer += dt;
        Rat.PhaseTimer += dt;
        Rat.SqueakCooldown = Math.Max(0, Rat.SqueakCooldown - dt);
        Rat.TussleCooldown = Math.Max(0, Rat.TussleCooldown - dt);

        // =====================================================================
        // ACT 0: TEAR SCREEN ANIMATION (Rip slit down -> Paws pry flaps open!)
        // =====================================================================
        if (Rat.Phase == RatPhase.TearingOpen)
        {
            Rat.X = Hole.X;
            Rat.Y = Hole.Y;
            Rat.HopHeight = 0;

            const double slitDuration = 0.36;
            const double pryDuration = 0.56;
            const double totalTearDuration = slitDuration + pryDuration;

            if (Rat.PhaseTimer < slitDuration)
            {
                // Stage A: Jagged slit rips rapidly top-to-bottom across the screen!
                double u = Math.Clamp(Rat.PhaseTimer / slitDuration, 0.0, 1.0);
                Hole.SlitProgress = 1.0 - Math.Pow(1.0 - u, 2.2);
                Hole.OpenScale = u * 0.08;
                Hole.RipPawsAlpha = 0.0;

                // Shed fluttering torn-screen scraps right at the moving rip tip!
                int desiredScraps = (int)(u * 7);
                while (Hole.ScrapSpawnedCount < desiredScraps)
                {
                    Hole.ScrapSpawnedCount++;
                    double ripTipY = Hole.Y + (-54.0 + 64.0 * Hole.SlitProgress) * scale;
                    SpawnTearScrap(Hole.X, ripTipY, scale, burstOutward: false);
                }
            }
            else
            {
                // Stage B: Tiny pink rat paws poke through and pry the torn screen flaps wide open!
                Hole.SlitProgress = 1.0;
                double v = Math.Clamp((Rat.PhaseTimer - slitDuration) / pryDuration, 0.0, 1.0);
                Hole.RipPawsAlpha = Math.Clamp(v * 4.5, 0.0, 1.0);

                // Energetic elastic pry-open curve (slight overshoot to 1.08, settles crisply at 1.0)
                double eased = 1.0 - Math.Pow(1.0 - v, 3.0);
                double overshoot = Math.Sin(v * Math.PI) * 0.11;
                Hole.OpenScale = Math.Clamp(0.08 + eased * 0.92 + overshoot, 0.08, 1.12);

                int desiredScraps = 7 + (int)(v * 5);
                while (Hole.ScrapSpawnedCount < desiredScraps)
                {
                    Hole.ScrapSpawnedCount++;
                    SpawnTearScrap(Hole.X, Hole.Y - (14 + _rng.NextDouble() * 24) * scale, scale, burstOutward: true);
                }

                if (Rat.PhaseTimer - dt < slitDuration)
                {
                    // Subtle dust puff as the flaps peel apart!
                    Particles.Add(new Particle
                    {
                        Kind = ParticleKind.DustPuff,
                        X = Hole.X - 10 * scale,
                        Y = Hole.Y - 20 * scale,
                        Vx = -32 * scale,
                        Vy = -8 * scale,
                        Scale = 0.72 * scale,
                        Lifetime = 0.45,
                        Color = System.Windows.Media.Color.FromRgb(236, 238, 246)
                    });
                    Particles.Add(new Particle
                    {
                        Kind = ParticleKind.DustPuff,
                        X = Hole.X + 10 * scale,
                        Y = Hole.Y - 20 * scale,
                        Vx = 32 * scale,
                        Vy = -8 * scale,
                        Scale = 0.72 * scale,
                        Lifetime = 0.45,
                        Color = System.Windows.Media.Color.FromRgb(236, 238, 246)
                    });
                }
            }

            // Screen is now torn open wide -> Transition to rat peeking & coming out!
            if (Rat.PhaseTimer >= totalTearDuration)
            {
                Hole.SlitProgress = 1.0;
                Hole.OpenScale = 1.0;
                Hole.RipPawsAlpha = 1.0;
                Rat.Phase = RatPhase.PeekingOut;
                Rat.PhaseTimer = 0;

                Particles.Add(new Particle
                {
                    Kind = ParticleKind.SpeechBubble,
                    X = Hole.X,
                    Y = Hole.Y - 62 * scale,
                    Vx = 0,
                    Vy = -12,
                    Scale = scale * 0.88,
                    Lifetime = 1.15,
                    Color = System.Windows.Media.Color.FromRgb(40, 42, 52),
                    Text = _rng.NextDouble() < 0.55 ? "Psst! Hehe!" : "Squeak!"
                });
            }
            return;
        }

        // =====================================================================
        // ACT 1: PEEKING OUT OF TORN SCREEN (Taunting Tom before leaping out!)
        // =====================================================================
        if (Rat.Phase == RatPhase.PeekingOut)
        {
            Rat.X = Hole.X;
            Rat.Y = Hole.Y;
            Rat.HopHeight = 0;
            Rat.RunPhase += dt * 6.5;

            // Startle cats with independent personality reactions (not all in lockstep!)
            if (Rat.PhaseTimer > 0.35 && Rat.PhaseTimer - dt <= 0.35)
            {
                foreach (var a in Agents)
                {
                    if (a.State == CatActionState.CarryingDrag) continue;
                    if (a.Index == 0)
                    {
                        a.ForceState(_rng.NextDouble() < 0.65 ? CatActionState.StartledJump : CatActionState.Alert, Particles, scale);
                    }
                    else if (a.Index == 1)
                    {
                        a.ForceState(CatActionState.Alert, Particles, scale);
                    }
                    else if (a.Index == 2 && a.State != CatActionState.Sleeping && _rng.NextDouble() < 0.55)
                    {
                        // Chill 3rd cat often stays lounging or just meows lazily!
                        a.ForceState(CatActionState.Meow, Particles, scale);
                    }
                }
            }

            if (Rat.PhaseTimer >= 1.05)
            {
                Rat.Phase = RatPhase.Chasing;
                Rat.PhaseTimer = 0;
                Rat.HopHeight = 9.0 * scale;
                Rat.Vx = Hole.OnLeftSide ? 280 : -280;
                Rat.Vy = -95;
            }
            return;
        }

        // =====================================================================
        // ACT 3: SAFELY BEHIND TORN SCREEN (Peeking & giggling at dizzy Tom!)
        // =====================================================================
        if (Rat.Phase == RatPhase.GigglingInHole)
        {
            Rat.X = Hole.X;
            Rat.Y = Hole.Y;
            Rat.Vx = 0;
            Rat.Vy = 0;
            Rat.HopHeight = 0;
            Rat.RunPhase += dt * 10.0;

            if (Rat.PhaseTimer > 0.65 && Rat.PhaseTimer - dt <= 0.65)
            {
                Particles.Add(new Particle
                {
                    Kind = ParticleKind.SpeechBubble,
                    X = Hole.X,
                    Y = Hole.Y - 62 * scale,
                    Vx = 0,
                    Vy = -12,
                    Scale = scale * 0.85,
                    Lifetime = 1.25,
                    Color = System.Windows.Media.Color.FromRgb(40, 42, 52),
                    Text = "Hehe!"
                });
            }

            if (Rat.PhaseTimer >= 2.25)
            {
                Rat.Active = false;
                Rat.Phase = RatPhase.Hidden;
                Hole.Closing = true;
                _manualRatSpawn = false;
            }
            return;
        }

        // Find nearest chasing cat
        CatAgent? nearestCat = null;
        double minCatDist = double.MaxValue;
        foreach (var a in Agents)
        {
            double d = double.Hypot(a.X - Rat.X, a.Y - Rat.Y);
            if (d < minCatDist)
            {
                minCatDist = d;
                nearestCat = a;
            }
        }

        if (Rat.Phase == RatPhase.Chasing && Rat.LifeTimer >= Rat.MaxChaseDuration)
        {
            TriggerRatDashToHole(scale, "Bye~!");
        }

        double speed = (Rat.Phase == RatPhase.DashingToHole ? 445.0 : 345.0) * settings.SpeedMultiplier * Math.Clamp(scale, 0.75, 1.45);
        double targetX;
        double targetY;

        if (Rat.Phase == RatPhase.DashingToHole)
        {
            targetX = Hole.X;
            targetY = Hole.Y;

            // Jerry dives safely INTO the arched Mouse Hole!
            if (double.Hypot(Hole.X - Rat.X, Hole.Y - Rat.Y) < 26 * scale)
            {
                Rat.Phase = RatPhase.GigglingInHole;
                Rat.PhaseTimer = 0;
                Rat.X = Hole.X;
                Rat.Y = Hole.Y;
                Rat.FacingLeft = !Hole.OnLeftSide;

                // FUNNY MOMENT: If Tom was chasing right behind Jerry, Tom BONKS straight into the mouse hole wall!!
                foreach (var a in Agents)
                {
                    double catToHole = double.Hypot(a.X - Hole.X, a.Y - Hole.Y);
                    if (catToHole < 195 * scale && a.State != CatActionState.CarryingDrag)
                    {
                        a.TriggerBonkAtHole(Hole.X, Hole.Y, Particles, scale);
                    }
                }
                return;
            }
        }
        else
        {
            // FUNNY MOMENT: Classic boiling Tom & Jerry cartoon Fight Dust Cloud when Tom catches Jerry!
            if (nearestCat != null && minCatDist < 34 * scale && Rat.LifeTimer > 2.0 && Rat.TussleCooldown <= 0)
            {
                Rat.TussleCooldown = 5.0;
                Particles.Add(new Particle
                {
                    Kind = ParticleKind.TussleCloud,
                    X = (Rat.X + nearestCat.X) * 0.5,
                    Y = (Rat.Y + nearestCat.Y) * 0.5 - 12 * scale,
                    Scale = 1.15 * scale,
                    Lifetime = 0.95,
                    Color = nearestCat.Style.EyeRingColor,
                    Text = _rng.NextDouble() < 0.5 ? "POW!" : "BAP!"
                });

                for (int i = 0; i < 4; i++)
                {
                    double ang = (i / 4.0) * Math.PI * 2 + 0.4;
                    Particles.Add(new Particle
                    {
                        Kind = ParticleKind.Sparkle,
                        X = Rat.X,
                        Y = Rat.Y - 10 * scale,
                        Vx = Math.Cos(ang) * 85,
                        Vy = Math.Sin(ang) * 65 - 10,
                        Scale = 1.05 * scale,
                        Lifetime = 0.65,
                        Color = nearestCat.Style.EyeRingColor
                    });
                }

                // Jerry drops the cheese and bolts straight for his Mouse Hole!
                Rat.CarryingCheese = false;
                TriggerRatDashToHole(scale, "Squeak!!");
                return;
            }

            // Sharp Jerry juke away from the cat!
            Rat.WaypointTimer -= dt;
            double wpDist = double.Hypot(Rat.WaypointX - Rat.X, Rat.WaypointY - Rat.Y);
            if (wpDist < 48 * scale || Rat.WaypointTimer <= 0 || (nearestCat != null && minCatDist < 120 * scale && Rat.WaypointTimer < 0.72))
            {
                double padX = Math.Max(70 * scale, screenWidth * 0.08);
                double padY = Math.Max(80 * scale, screenHeight * 0.14);
                double wSpan = Math.Max(140, screenWidth - padX * 2);
                double hSpan = Math.Max(120, screenHeight - padY * 2);

                double bestX = padX + _rng.NextDouble() * wSpan;
                double bestY = padY + _rng.NextDouble() * hSpan;
                if (nearestCat != null)
                {
                    for (int tries = 0; tries < 3; tries++)
                    {
                        double candX = padX + _rng.NextDouble() * wSpan;
                        double candY = padY + _rng.NextDouble() * hSpan;
                        if (double.Hypot(candX - nearestCat.X, candY - nearestCat.Y) >
                            double.Hypot(bestX - nearestCat.X, bestY - nearestCat.Y))
                        {
                            bestX = candX;
                            bestY = candY;
                        }
                    }

                    // FUNNY MOMENT: If Jerry just made a sharp juke near sprinting Tom, Tom skids out on his paws!
                    if (minCatDist < 140 * scale && nearestCat.State == CatActionState.Running && _rng.NextDouble() < 0.35)
                    {
                        nearestCat.TriggerCartoonSkid(Particles, scale);
                    }
                }

                Rat.WaypointX = bestX;
                Rat.WaypointY = bestY;
                Rat.WaypointTimer = 1.15 + _rng.NextDouble() * 1.05;

                if (Rat.SqueakCooldown <= 0 && _rng.NextDouble() < 0.45)
                {
                    Rat.SqueakCooldown = 2.6;
                    Particles.Add(new Particle
                    {
                        Kind = ParticleKind.SpeechBubble,
                        X = Rat.X,
                        Y = Rat.Y - 28 * scale,
                        Vx = 0,
                        Vy = -14,
                        Scale = scale * 0.82,
                        Lifetime = 0.95,
                        Color = System.Windows.Media.Color.FromRgb(40, 42, 52),
                        Text = _rng.NextDouble() < 0.5 ? "Squeak!" : "Hehe!"
                    });
                }
            }

            targetX = Rat.WaypointX;
            targetY = Rat.WaypointY;
        }

        double dx = targetX - Rat.X;
        double dy = targetY - Rat.Y;
        double dist = Math.Max(1.0, double.Hypot(dx, dy));
        double desiredVx = (dx / dist) * speed;
        double desiredVy = (dy / dist) * speed;

        double steer = 1.0 - Math.Pow(0.0002, dt);
        Rat.Vx += (desiredVx - Rat.Vx) * steer;
        Rat.Vy += (desiredVy - Rat.Vy) * steer;
        Rat.X += Rat.Vx * dt;
        Rat.Y += Rat.Vy * dt;

        if (Math.Abs(Rat.Vx) > 24)
        {
            Rat.FacingLeft = Rat.Vx < 0;
        }

        double curSpeed = double.Hypot(Rat.Vx, Rat.Vy);
        Rat.RunPhase += dt * 16.5 * Math.Clamp(curSpeed / 260.0, 0.6, 1.5);
        Rat.HopHeight = Math.Abs(Math.Sin(Rat.RunPhase)) * 4.5 * scale;

        if (_rng.NextDouble() < dt * 6.0)
        {
            Particles.Add(new Particle
            {
                Kind = ParticleKind.DustPuff,
                X = Rat.X + (Rat.FacingLeft ? 12 : -12) * scale,
                Y = Rat.Y,
                Vx = (Rat.FacingLeft ? 20 : -20),
                Vy = -10,
                Scale = 0.55 * scale,
                Lifetime = 0.42,
                Color = System.Windows.Media.Color.FromRgb(232, 232, 238)
            });
        }
    }

    private void UpdateToyDot(
        double dt,
        double cursorX,
        double cursorY,
        double screenWidth,
        double screenHeight,
        double scale)
    {
        ToyDot.PulsePhase += dt * 3.5;
        ToyDot.Squash *= Math.Pow(0.002, dt);

        if (ToyDot.IsDroppedToy)
        {
            ToyDot.X += ToyDot.Vx * dt;
            ToyDot.Y += ToyDot.Vy * dt;
            double drag = Math.Pow(0.28, dt);
            ToyDot.Vx *= drag;
            ToyDot.Vy *= drag;

            double pad = 28 * scale;
            if (ToyDot.X < pad)
            {
                ToyDot.X = pad;
                ToyDot.Vx = Math.Abs(ToyDot.Vx) * 0.78;
                ToyDot.Squash = 0.25;
            }
            else if (ToyDot.X > screenWidth - pad)
            {
                ToyDot.X = screenWidth - pad;
                ToyDot.Vx = -Math.Abs(ToyDot.Vx) * 0.78;
                ToyDot.Squash = 0.25;
            }

            if (ToyDot.Y < pad)
            {
                ToyDot.Y = pad;
                ToyDot.Vy = Math.Abs(ToyDot.Vy) * 0.78;
                ToyDot.Squash = 0.25;
            }
            else if (ToyDot.Y > screenHeight - pad)
            {
                ToyDot.Y = screenHeight - pad;
                ToyDot.Vy = -Math.Abs(ToyDot.Vy) * 0.78;
                ToyDot.Squash = 0.25;
            }
        }
        else
        {
            // Offset cleanly below-right of the pointer tip so the small follower ball never covers text or buttons!
            double targetX = cursorX + 15;
            double targetY = cursorY + 19;
            double follow = 1.0 - Math.Pow(0.00001, dt);
            ToyDot.X += (targetX - ToyDot.X) * follow;
            ToyDot.Y += (targetY - ToyDot.Y) * follow;
        }
    }

    private void UpdateParticles(double dt)
    {
        for (int i = Particles.Count - 1; i >= 0; i--)
        {
            var p = Particles[i];
            p.Age += dt;
            if (p.IsDead)
            {
                Particles.RemoveAt(i);
                continue;
            }

            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;

            if (p.Kind == ParticleKind.Heart || p.Kind == ParticleKind.Zzz)
            {
                p.X += Math.Sin(p.Age * 4.5) * 14 * dt;
            }
            else if (p.Kind == ParticleKind.Sparkle || p.Kind == ParticleKind.DustPuff || p.Kind == ParticleKind.SlapSwipe)
            {
                p.Vx *= Math.Pow(0.12, dt);
                p.Vy *= Math.Pow(0.12, dt);
            }
            else if (p.Kind == ParticleKind.TearScrap)
            {
                p.Vy += 235 * dt;
                p.Vx *= Math.Pow(0.24, dt);
                p.AngleDeg += (p.FacingLeft ? -310 : 310) * dt;
            }
        }

        if (Particles.Count > 55)
        {
            Particles.RemoveRange(0, Particles.Count - 55);
        }
    }
}
