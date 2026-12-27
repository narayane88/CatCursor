using CatCursor.Audio;
using CatCursor.Models;

namespace CatCursor.Engine;

public sealed class CatAgent
{
    private readonly Random _rng;
    private static readonly string[] MeowLines = ["Meow~", "Mrrp!", "Nya~", "Purr~", "Mew?"];

    public int Index { get; }
    public CompanionStyle Style { get; set; }

    // World position in overlay DIPs (ground anchor between paws)
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }

    // FacingLeft = true matches the uploaded reference image (cat looking down-left at dot)
    // FacingVisual smoothly rotates continuously between +1.0 (left), 0.0 (front 3D), and -1.0 (right)!
    public bool FacingLeft { get; set; } = true;
    public double FacingVisual { get; private set; } = 1.0;

    public void SetFacingVisualImmediate(double facingVisual)
    {
        FacingVisual = Math.Clamp(facingVisual, -1.0, 1.0);
        FacingLeft = FacingVisual >= 0;
    }
    private double _turnCooldown;
    private double _sitOppositeLookTimer;
    private int _restSide = 1; // +1 = sit to right of cursor (facing left), -1 = sit to left (facing right)

    public CatActionState State { get; private set; } = CatActionState.Sitting;
    public double StateTime { get; private set; }
    public double AnimPhase { get; private set; }
    public double TailPhase { get; private set; }
    public double BreathPhase { get; private set; }

    // Eye tracking (-1..1 normalized local offset), natural concentration & blink
    public double LookX { get; private set; } = -0.35;
    public double LookY { get; private set; } = 0.45;
    public double GazeFocus { get; private set; } = 1.0; // 0..1 intensity of concentration on cursor
    public double BlinkAmount { get; private set; } // 0 = open, 1 = closed
    private double _nextBlinkTimer = 2.6;
    private double _blinkProgress = -1;
    private double _naturalGlanceTimer = 4.2;
    private double _naturalGlanceDuration;
    private double _naturalGlanceX;
    private double _naturalGlanceY;
    private double _chaseLookBackPhase;

    // Subtle ear twitch
    public double EarTwitch { get; private set; }
    private double _nextEarTwitchTimer = 4.0;
    private double _earTwitchProgress = -1;

    // Jump / pounce / backflip / slap state
    public double JumpHeight { get; private set; }
    public double BodyRotationDeg { get; private set; }
    public double SquashStretch { get; private set; } // >0 stretched tall, <0 squashed wide
    private double _pounceStartX;
    private double _pounceStartY;
    private double _pounceTargetX;
    private double _pounceTargetY;
    private bool _pounceLeapt;
    private bool _slapImpactFired;
    private double _rapidSlapHitTimer;
    private bool _pendingSlapAfterArrival;
    private bool _pendingRapidSlapAfterArrival;

    // Kitten-carry drag state
    public bool IsCarryLatched { get; private set; }
    public double CarrySpeedNormalized { get; private set; }
    private bool _carryGrabAnnouncementSent;
    private double _ratPounceCooldown;
    private double _skidCooldown;
    private double _bonkBounceVx;

    // Independent personality & autonomous behavior timer for multi-cat squads (1, 2, 3)
    private double _personalitySpeedFactor = 1.0;
    private bool _independentRoamActive;
    private double _independentModeTimer;
    private double _siblingGreetCooldown;
    private double _shyShoutCooldown;

    // Idle & roaming bookkeeping
    private double _idleSeconds;
    private double _nextIdleActionAt = 7.5;
    private double _sleepAfterSeconds = 22.0;
    private double _roamTargetX;
    private double _roamTargetY;
    private double _roamPauseTimer;
    private bool _hasRoamTarget;

    // Step cadence for paw prints & dust
    private double _stepAccumulator;
    private bool _leftPawNext;
    private double _particleTimer;

    // Petting wiggle & playful mouse-shake detection
    private double _petWiggleEnergy;
    private double _lastCursorXForPet;
    private double _cursorShakeEnergy;
    private double _lastCursorDxSign;

    // Forced demo override (used by Studio preview)
    public bool IsPreviewMode { get; set; }

    public CatAgent(int index, CompanionStyle style, double startX, double startY, int seedOffset = 0)
    {
        Index = index;
        Style = style;
        X = startX;
        Y = startY;
        _rng = new Random(Environment.TickCount + index * 7919 + seedOffset * 131);
        TailPhase = _rng.NextDouble() * Math.PI * 2;
        BreathPhase = _rng.NextDouble() * Math.PI * 2;
        _nextBlinkTimer = 1.5 + _rng.NextDouble() * 3.5;
        _nextIdleActionAt = (index == 1 ? 3.5 : index == 2 ? 4.5 : 6.0) + _rng.NextDouble() * 4.5;
        _sleepAfterSeconds = index == 2
            ? 10.0 + _rng.NextDouble() * 6.0   // Cat 3 (Chill): loves cozy naps sooner!
            : index == 1
                ? 28.0 + _rng.NextDouble() * 10.0 // Cat 2 (Playful): stays energetic much longer!
                : 19.0 + _rng.NextDouble() * 7.0; // Cat 1 (Leader): balanced!

        _personalitySpeedFactor = index switch
        {
            1 => 1.15, // Playful energetic sprinter
            2 => 0.84, // Chill relaxed stroller
            _ => 1.0
        };
        _independentRoamActive = index == 2; // Cat 3 loves wandering independently right away!
        _independentModeTimer = 5.0 + _rng.NextDouble() * 6.0;
    }

    public void ForceState(CatActionState newState, List<Particle>? particles = null, double scale = 1.0)
    {
        State = newState;
        StateTime = 0;
        JumpHeight = 0;
        BodyRotationDeg = 0;
        _pounceLeapt = false;
        _slapImpactFired = false;
        _rapidSlapHitTimer = 0.08;
        _pendingSlapAfterArrival = false;
        _pendingRapidSlapAfterArrival = false;

        if (particles == null) return;

        switch (newState)
        {
            case CatActionState.Purring:
                SpawnHeart(particles);
                SpawnHeart(particles);
                CatVoiceEngine.Play(CatVoiceKind.Purr);
                break;
            case CatActionState.Pouncing:
                _pounceStartX = X;
                _pounceStartY = Y;
                _pounceTargetX = X + (FacingLeft ? -68 : 68) * scale;
                _pounceTargetY = Y;
                break;
            case CatActionState.StartledJump:
                SpawnAlertBang(particles, scale, "?!");
                CatVoiceEngine.Play(CatVoiceKind.Startled);
                break;
            case CatActionState.Meow:
                SpawnSpeechBubble(particles, scale, MeowLines[_rng.Next(MeowLines.Length)]);
                CatVoiceEngine.Play(_rng.NextDouble() < 0.5 ? CatVoiceKind.Meow : CatVoiceKind.MeowHigh);
                break;
            case CatActionState.RollOver:
                SpawnHeart(particles);
                CatVoiceEngine.Play(CatVoiceKind.Trill);
                break;
            case CatActionState.Backflip:
                SpawnDustPuff(particles, scale);
                CatVoiceEngine.Play(CatVoiceKind.Trill);
                break;
            case CatActionState.Sleeping:
                Vx = 0;
                Vy = 0;
                break;
        }
    }

    public void BeginUserDrag(double cursorX, double cursorY, List<Particle> particles, double scale)
    {
        State = CatActionState.BeingDragged;
        StateTime = 0;
        JumpHeight = 0;
        BodyRotationDeg = 0;
        Vx = 0;
        Vy = 0;
        _idleSeconds = 0;
        _hasRoamTarget = false;
        SquashStretch = 0.14;
        SpawnSpeechBubble(particles, scale, _rng.NextDouble() < 0.5 ? "Mew!" : "Whoa~");
        CatVoiceEngine.Play(CatVoiceKind.Trill);
    }

    public void EndUserDrag(double cursorX, double cursorY, double screenWidth, double screenHeight, List<Particle> particles, double scale)
    {
        double margin = 44 * scale;
        X = Math.Clamp(cursorX, margin, Math.Max(margin + 10, screenWidth - margin));
        Y = Math.Clamp(cursorY + 52 * scale, margin + 25 * scale, Math.Max(margin + 35 * scale, screenHeight - 16 * scale));
        Vx = 0;
        Vy = 0;
        JumpHeight = 0;
        BodyRotationDeg = 0;
        SquashStretch = -0.22;
        State = CatActionState.Sitting;
        StateTime = 0;
        _idleSeconds = 0;
        // Let the cat happily chill right where you dropped it before roaming again!
        _hasRoamTarget = false;
        _roamPauseTimer = 4.5 + _rng.NextDouble() * 3.0;
        SpawnHeart(particles);
        SpawnSparkle(particles, X, Y - 18 * scale);
    }

    public void TriggerBonkAtHole(double holeX, double holeY, List<Particle> particles, double scale)
    {
        FacingLeft = holeX < X;
        _bonkBounceVx = (FacingLeft ? 1.0 : -1.0) * 145.0 * scale;
        State = CatActionState.BonkDizzy;
        StateTime = 0;
        JumpHeight = 0;
        BodyRotationDeg = 0;
        SquashStretch = -0.26;
        Vx = 0;
        Vy = 0;

        SpawnSpeechBubble(particles, scale, "BONK!");
        SpawnSparkle(particles, holeX, holeY - 14 * scale);
        SpawnDustPuff(particles, scale);
        CatVoiceEngine.Play(CatVoiceKind.Bonk);
    }

    public void TriggerCartoonSkid(List<Particle> particles, double scale)
    {
        if (_skidCooldown > 0 || State != CatActionState.Running) return;
        _skidCooldown = 3.2;
        State = CatActionState.CartoonSkid;
        StateTime = 0;
        JumpHeight = 0;
        SpawnSpeechBubble(particles, scale, _rng.NextDouble() < 0.5 ? "Whoa!" : "Screech!");
        SpawnDustPuff(particles, scale);
    }

    public void TriggerSlapToward(double targetX, double targetY, bool rapidCombo, List<Particle> particles, double scale)
    {
        double dx = targetX - X;
        if (Math.Abs(dx) > 6)
        {
            FacingLeft = dx < 0;
            _turnCooldown = 0.25;
        }

        State = rapidCombo ? CatActionState.RapidSlap : CatActionState.SlapHand;
        StateTime = 0;
        JumpHeight = 0;
        BodyRotationDeg = 0;
        Vx = 0;
        Vy = 0;
        _slapImpactFired = false;
        _rapidSlapHitTimer = 0.07;
        _idleSeconds = 0;

        if (rapidCombo)
        {
            SpawnSpeechBubble(particles, scale, "Bap!");
        }
        CatVoiceEngine.Play(CatVoiceKind.Slap);
    }

    public void TriggerPounceToward(double targetX, double targetY, List<Particle> particles, double scale, bool slapOnLanding = false)
    {
        double dx = targetX - X;
        double dy = targetY - Y;
        double dist = double.Hypot(dx, dy);
        if (dist < 12) return;

        FacingLeft = dx < 0;
        _turnCooldown = 0.25;
        double leapDist = Math.Min(dist - 24 * scale, 145 * scale);
        if (leapDist < 20 * scale) leapDist = Math.Min(dist, 55 * scale);

        _pounceStartX = X;
        _pounceStartY = Y;
        _pounceTargetX = X + (dx / dist) * leapDist;
        _pounceTargetY = Y + (dy / dist) * leapDist;
        _pounceLeapt = false;
        _pendingSlapAfterArrival = slapOnLanding;
        State = CatActionState.Pouncing;
        StateTime = 0;
        BodyRotationDeg = 0;
        _idleSeconds = 0;
        SpawnSparkle(particles, targetX, targetY);
    }

    public void Update(
        double dt,
        double cursorX,
        double cursorY,
        bool cursorMovedRecently,
        bool leftClickJustPressed,
        bool leftDoubleClick,
        bool rightClickJustPressed,
        bool isDragging,
        bool dragJustReleased,
        bool isBeingDraggedByUser,
        double cursorVx,
        double cursorVy,
        double screenWidth,
        double screenHeight,
        AppSettings settings,
        ToyDot toyDot,
        CartoonRat rat,
        IReadOnlyList<CatAgent>? siblings,
        bool isClosestToCursor,
        List<Particle> particles)
    {
        dt = Math.Clamp(dt, 0.001, 0.05);
        StateTime += dt;
        _turnCooldown = Math.Max(0, _turnCooldown - dt);
        _ratPounceCooldown = Math.Max(0, _ratPounceCooldown - dt);
        _skidCooldown = Math.Max(0, _skidCooldown - dt);
        _siblingGreetCooldown = Math.Max(0, _siblingGreetCooldown - dt);
        _shyShoutCooldown = Math.Max(0, _shyShoutCooldown - dt);
        BreathPhase += dt * (State == CatActionState.Sleeping ? 1.8 : 2.9);
        TailPhase += dt * GetTailSpeed();
        SquashStretch *= Math.Pow(0.01, dt);

        // Smooth continuous 3D rotational turn (+1 = left, 0 = front-facing, -1 = right) — never snaps!
        double desiredFacing = FacingLeft ? 1.0 : -1.0;
        bool isSittingLike = State is CatActionState.Sitting or CatActionState.Purring or CatActionState.Meow or CatActionState.Alert;
        double turnRate = isSittingLike ? 5.2 : 10.5; // Graceful ~0.38s natural pivot when sitting, nimble ~0.19s when running
        double maxStep = turnRate * dt;
        double diff = desiredFacing - FacingVisual;
        if (Math.Abs(diff) <= maxStep)
        {
            FacingVisual = desiredFacing;
        }
        else
        {
            // Ease smoothly near ends and glide briskly through the middle for organic weight
            double easeBoost = 0.65 + 0.75 * (1.0 - Math.Abs(FacingVisual) * 0.55);
            FacingVisual += Math.Sign(diff) * Math.Min(Math.Abs(diff), maxStep * easeBoost);
        }

        UpdateBlink(dt);
        UpdateEarTwitch(dt);

        if (IsPreviewMode)
        {
            UpdatePreviewOnly(dt, settings.Scale, particles);
            return;
        }

        // =====================================================================
        // USER DRAG-AND-DROP THIS CAT (Active in Free Roam, Zoomies, Sit & Watch!)
        // =====================================================================
        if (isBeingDraggedByUser)
        {
            State = CatActionState.BeingDragged;
            AnimPhase += dt * 7.5;
            JumpHeight = 0;

            // Anchor cat's scruff right under the mouse pointer!
            double dragTargetX = cursorX;
            double dragTargetY = cursorY + 52.0 * settings.Scale;
            double follow = 1.0 - Math.Pow(0.000001, dt);
            X += (dragTargetX - X) * follow;
            Y += (dragTargetY - Y) * follow;
            Vx = cursorVx;
            Vy = cursorVy;

            // Smooth pendulum sway opposite to horizontal drag velocity!
            double desiredSwing = Math.Clamp(-cursorVx * 0.04, -28.0, 28.0);
            double swingSmooth = 1.0 - Math.Pow(0.0005, dt);
            BodyRotationDeg += (desiredSwing - BodyRotationDeg) * swingSmooth;
            LookX = Math.Clamp(cursorVx / 400.0, -0.8, 0.8);
            LookY = -0.35;
            return;
        }
        else if (State == CatActionState.BeingDragged)
        {
            BodyRotationDeg = 0;
            State = CatActionState.Sitting;
            StateTime = 0;
        }

        // Independent personality switching for Cat 2 (Playful) & Cat 3 (Chill) so all 3 cats behave differently!
        if (Index > 0 && settings.BehaviorMode != BehaviorMode.SitAndWatch)
        {
            _independentModeTimer -= dt;
            if (_independentModeTimer <= 0)
            {
                if (Index == 1)
                {
                    // Cat 2 alternates between playfully following cursor and independent side-adventures
                    _independentRoamActive = _rng.NextDouble() < 0.58;
                    _independentModeTimer = 6.0 + _rng.NextDouble() * 7.0;
                }
                else
                {
                    // Cat 3 mostly roams & naps independently, occasionally strolling over to check on your cursor
                    _independentRoamActive = _rng.NextDouble() < 0.78;
                    _independentModeTimer = 8.0 + _rng.NextDouble() * 9.0;
                }
                _hasRoamTarget = false;
            }
        }
        else
        {
            _independentRoamActive = false;
        }

        // Determine target point (Tom & Jerry rat chase overrides idle target!)
        // Cat 3 only joins the rat chase half the time or if Jerry gets near, keeping its chill independent vibe!
        bool wantsRatChase = Index switch
        {
            0 => true,
            1 => true,
            _ => State != CatActionState.Sleeping && double.Hypot(rat.X - X, rat.Y - Y) < 260 * settings.Scale
        };
        bool chasingRat = rat.Active &&
                          wantsRatChase &&
                          (rat.Phase == RatPhase.Chasing || rat.Phase == RatPhase.DashingToHole) &&
                          settings.BehaviorMode != BehaviorMode.SitAndWatch;

        // Cat 2 flanks Jerry from an ambush offset instead of stacking directly on top of Cat 1!
        double ratTargetX = Index == 1 ? rat.X + Math.Sign(rat.Vx == 0 ? 1 : rat.Vx) * 58 * settings.Scale : rat.X;
        double ratTargetY = Index == 1 ? rat.Y + (rat.Y > screenHeight * 0.5 ? -36 : 36) * settings.Scale : rat.Y;

        double targetX = chasingRat ? ratTargetX : (toyDot.IsDroppedToy ? toyDot.X : cursorX);
        double targetY = chasingRat ? ratTargetY : (toyDot.IsDroppedToy ? toyDot.Y : cursorY);

        // Latch which side of the cursor we prefer to rest on based on ACTUAL position,
        // NOT on FacingLeft — this completely prevents left/right oscillation & confusion!
        double relX = X - targetX;
        double switchThreshold = 38 * settings.Scale;
        if (relX > switchThreshold)
            _restSide = 1;  // Sit to the right of cursor, facing left (classic pose!)
        else if (relX < -switchThreshold)
            _restSide = -1; // Sit to the left of cursor, facing right

        // Multi-companion fan-out so 2-3 buddies never overlap or fight over the same spot
        double companionOffsetX = 0;
        double companionOffsetY = 0;
        if (Index == 1)
        {
            companionOffsetX = -_restSide * 86 * settings.Scale;
            companionOffsetY = 14 * settings.Scale;
        }
        else if (Index == 2)
        {
            companionOffsetX = _restSide * 58 * settings.Scale;
            companionOffsetY = 44 * settings.Scale;
        }

        double restOffsetX = _restSide * 46 * settings.Scale + companionOffsetX;
        double restOffsetY = -6 * settings.Scale + companionOffsetY;
        double desiredStandX = targetX + restOffsetX;
        double desiredStandY = targetY + restOffsetY;

        // Detect petting over cat's head + playful fast mouse shake (disabled in Shy/AvoidCursor mode!)
        double headX = X + (FacingLeft ? -6 : 6) * settings.Scale;
        double headY = Y - 36 * settings.Scale;
        double distCursorToHead = double.Hypot(cursorX - headX, cursorY - headY);
        double cursorDx = cursorX - _lastCursorXForPet;
        if (settings.BehaviorMode != BehaviorMode.AvoidCursor)
        {
            if (distCursorToHead < 36 * settings.Scale)
            {
                double moveX = Math.Abs(cursorDx);
                if (moveX > 2.5 && moveX < 42)
                {
                    _petWiggleEnergy += moveX * 0.065;
                }
                if (_petWiggleEnergy > 2.3 && State is CatActionState.Sitting or CatActionState.Sleeping or CatActionState.Meow)
                {
                    _petWiggleEnergy = 0;
                    ForceState(CatActionState.Purring, particles, settings.Scale);
                }
            }
            else
            {
                _petWiggleEnergy = Math.Max(0, _petWiggleEnergy - dt * 2.4);
            }

            // Fast mouse shake excitement -> playful meow or backflip!
            if (Math.Abs(cursorDx) > 22)
            {
                double sign = Math.Sign(cursorDx);
                if (_lastCursorDxSign != 0 && sign != _lastCursorDxSign)
                {
                    _cursorShakeEnergy += 1.0;
                }
                _lastCursorDxSign = sign;
            }
            _cursorShakeEnergy = Math.Max(0, _cursorShakeEnergy - dt * 2.2);
            if (_cursorShakeEnergy >= 4.2 && settings.ClickReactions && State == CatActionState.Sitting)
            {
                _cursorShakeEnergy = 0;
                ForceState(_rng.NextDouble() < 0.55 ? CatActionState.Backflip : CatActionState.Meow, particles, settings.Scale);
            }
        }
        _lastCursorXForPet = cursorX;

        // =====================================================================
        // DRAG-CARRY / KITTEN-PULL BEHAVIOR (dragging a window, file, or item!)
        // Disabled in AvoidCursor mode so the cat always stays far away from cursor.
        // =====================================================================
        if (settings.DragCarryBehavior && settings.BehaviorMode != BehaviorMode.AvoidCursor && !toyDot.IsDroppedToy && Index == 0)
        {
            if (isDragging)
            {
                if (State != CatActionState.CarryingDrag)
                {
                    State = CatActionState.CarryingDrag;
                    StateTime = 0;
                    JumpHeight = 0;
                    BodyRotationDeg = 0;
                    IsCarryLatched = false;
                    _carryGrabAnnouncementSent = false;
                    _idleSeconds = 0;
                    _particleTimer = 0.5;
                }
            }
            else if (dragJustReleased && State == CatActionState.CarryingDrag)
            {
                // Proudly set the carried object down with hearts!
                IsCarryLatched = false;
                CarrySpeedNormalized = 0;
                SquashStretch = 0.14;
                SpawnHeart(particles);
                SpawnSparkle(particles, cursorX, cursorY);
                if (StateTime > 0.65)
                {
                    SpawnSpeechBubble(particles, settings.Scale, "Purr~");
                }
                State = CatActionState.Sitting;
                StateTime = 0;
                _idleSeconds = 0;
            }
        }

        // =====================================================================
        // LEFT CLICK, DOUBLE CLICK & RIGHT CLICK REACTIONS!
        // In AvoidCursor mode, clicks startle the cat away instead of bringing it closer!
        // =====================================================================
        if (settings.ClickReactions && settings.BehaviorMode != BehaviorMode.AvoidCursor && !toyDot.IsDroppedToy && State != CatActionState.CarryingDrag)
        {
            double distClick = double.Hypot(cursorX - X, cursorY - Y);

            if (isClosestToCursor)
            {
                if (leftDoubleClick && distClick < 260 * settings.Scale)
                {
                    FacingLeft = cursorX < X;
                    ForceState(CatActionState.Backflip, particles, settings.Scale);
                    SpawnSparkle(particles, cursorX, cursorY);
                }
                else if (rightClickJustPressed)
                {
                    if (distClick < 38 * settings.Scale)
                    {
                        ForceState(CatActionState.StartledJump, particles, settings.Scale);
                    }
                    else if (distClick < 145 * settings.Scale)
                    {
                        TriggerSlapToward(cursorX, cursorY, rapidCombo: true, particles, settings.Scale);
                        NudgeDot(toyDot, X, Y, 0.32);
                    }
                    else if (settings.BehaviorMode != BehaviorMode.SitAndWatch)
                    {
                        _pendingRapidSlapAfterArrival = true;
                        _pendingSlapAfterArrival = false;
                        State = CatActionState.Running;
                        StateTime = 0;
                        _idleSeconds = 0;
                        SpawnAlertBang(particles, settings.Scale, "!");
                    }
                    else
                    {
                        TriggerSlapToward(cursorX, cursorY, rapidCombo: true, particles, settings.Scale);
                    }
                }
                else if (leftClickJustPressed)
                {
                    if (distClick < 115 * settings.Scale)
                    {
                        TriggerSlapToward(cursorX, cursorY, rapidCombo: false, particles, settings.Scale);
                        NudgeDot(toyDot, X, Y, 0.25);
                    }
                    else if (settings.BehaviorMode != BehaviorMode.SitAndWatch && distClick < 310 * settings.Scale)
                    {
                        TriggerPounceToward(cursorX, cursorY, particles, settings.Scale, slapOnLanding: true);
                    }
                    else
                    {
                        SpawnSparkle(particles, cursorX, cursorY);
                    }
                }
            }
            else if (distClick < 130 * settings.Scale && State == CatActionState.Sitting)
            {
                // Sibling cats react differently based on their personality!
                if (leftDoubleClick && Index == 1)
                {
                    ForceState(CatActionState.RollOver, particles, settings.Scale);
                }
                else if (rightClickJustPressed && Index == 1)
                {
                    ForceState(CatActionState.StartledJump, particles, settings.Scale);
                }
                else if (leftClickJustPressed && Index == 2 && _rng.NextDouble() < 0.45)
                {
                    ForceState(CatActionState.Meow, particles, settings.Scale);
                }
            }
        }

        // =====================================================================
        // SHY MODE: NEVER follow cursor — ALWAYS run far away & keep a big safe distance!
        // Uses a committed escape destination with hysteresis so sprinting is smooth with zero jitter.
        // =====================================================================
        bool shyBeingChased = false;
        if (settings.BehaviorMode == BehaviorMode.AvoidCursor && State != CatActionState.CarryingDrag)
        {
            double distFromCursor = double.Hypot(X - cursorX, Y - cursorY);
            double triggerRadius = 265.0 * Math.Clamp(settings.Scale, 0.75, 1.3);
            double pad = Math.Max(72 * settings.Scale, 60);

            bool needNewEscapeSpot = !_hasRoamTarget ||
                                     double.Hypot(_roamTargetX - cursorX, _roamTargetY - cursorY) < triggerRadius * 1.15;

            if (distFromCursor < triggerRadius)
            {
                // Fleeing ALWAYS overrides rat chases, naps, stretching, etc.!
                chasingRat = false;
                shyBeingChased = true;

                if (needNewEscapeSpot)
                {
                    // Pick the single best far-away safe spot on the opposite side of the screen
                    double safeW = Math.Max(200, screenWidth - pad * 2);
                    double safeH = Math.Max(180, screenHeight - pad * 2);
                    double bestX = X;
                    double bestY = Y;
                    double bestScore = -1;

                    for (int tries = 0; tries < 10; tries++)
                    {
                        double candX = pad + _rng.NextDouble() * safeW;
                        double candY = pad + 20 + _rng.NextDouble() * Math.Max(100, safeH - 20);
                        double dCursor = double.Hypot(candX - cursorX, candY - cursorY);
                        double dSelf = double.Hypot(candX - X, candY - Y);
                        double score = dCursor * 1.5 - dSelf * 0.25;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestX = candX;
                            bestY = candY;
                        }
                    }

                    _roamTargetX = Math.Clamp(bestX, pad, Math.Max(pad + 10, screenWidth - pad));
                    _roamTargetY = Math.Clamp(bestY, pad + 20, Math.Max(pad + 40, screenHeight - 38 * settings.Scale));
                    _hasRoamTarget = true;
                }

                _roamPauseTimer = 0;
                _idleSeconds = 0;
                desiredStandX = _roamTargetX;
                desiredStandY = _roamTargetY;
                targetX = cursorX; // Keep eyes aware of the cursor chasing her!
                targetY = cursorY;

                if (State != CatActionState.Running && State != CatActionState.StartledJump && State != CatActionState.BonkDizzy)
                {
                    if (_shyShoutCooldown <= 0 && distFromCursor < triggerRadius * 0.78)
                    {
                        _shyShoutCooldown = 2.6;
                        SpawnSpeechBubble(particles, settings.Scale, _rng.NextDouble() < 0.5 ? "Eek!" : "Nope!");
                        CatVoiceEngine.Play(CatVoiceKind.Startled);
                    }
                    State = CatActionState.Running;
                    StateTime = 0;
                }
            }
            else if (_hasRoamTarget && double.Hypot(_roamTargetX - cursorX, _roamTargetY - cursorY) >= triggerRadius)
            {
                // Finish running smoothly all the way to our committed far safe spot!
                shyBeingChased = State is CatActionState.Running or CatActionState.Walking;
                desiredStandX = _roamTargetX;
                desiredStandY = _roamTargetY;
                targetX = cursorX;
                targetY = cursorY;
            }
            else if (!chasingRat)
            {
                // Already safely far away from cursor — sit & watch cursor warily!
                _hasRoamTarget = false;
                desiredStandX = X;
                desiredStandY = Y;
                targetX = cursorX;
                targetY = cursorY;
            }
            else if (chasingRat && double.Hypot(rat.X - cursorX, rat.Y - cursorY) < triggerRadius)
            {
                // Don't chase a rat right into the user's cursor!
                chasingRat = false;
                desiredStandX = X;
                desiredStandY = Y;
                targetX = cursorX;
                targetY = cursorY;
            }
        }

        // FreeRoam OR autonomous sibling exploration overrides destination independently per cat!
        bool useRoam = (settings.BehaviorMode == BehaviorMode.FreeRoam || (_independentRoamActive && settings.BehaviorMode != BehaviorMode.AvoidCursor)) &&
                       !toyDot.IsDroppedToy &&
                       !chasingRat &&
                       State != CatActionState.CarryingDrag;
        if (useRoam)
        {
            UpdateFreeRoamTarget(dt, screenWidth, screenHeight, settings.Scale, ref desiredStandX, ref desiredStandY);
            targetX = desiredStandX;
            targetY = desiredStandY;
        }

        // Friendly sibling separation + occasional nose-boop greeting so 3 cats never stack!
        if (siblings != null && siblings.Count > 1 && State is CatActionState.Walking or CatActionState.Running)
        {
            double sepDist = 62 * settings.Scale;
            foreach (var other in siblings)
            {
                if (ReferenceEquals(other, this)) continue;
                double sdx = X - other.X;
                double sdy = Y - other.Y;
                double sd = double.Hypot(sdx, sdy);
                if (sd > 0.1 && sd < sepDist)
                {
                    double push = (sepDist - sd) / sepDist;
                    X += (sdx / sd) * push * 55 * dt;
                    Y += (sdy / sd) * push * 45 * dt;

                    // Occasional cute greeting when two independent cats cross paths!
                    if (_siblingGreetCooldown <= 0 && !chasingRat && _rng.NextDouble() < dt * 0.45)
                    {
                        _siblingGreetCooldown = 9.0;
                        ForceState(_rng.NextDouble() < 0.5 ? CatActionState.Purring : CatActionState.Meow, particles, settings.Scale);
                    }
                }
            }
        }

        // During a Tom & Jerry rat chase, sprint straight at Jerry and occasionally launch cartoon pounces!
        if (chasingRat &&
            State != CatActionState.CarryingDrag &&
            State != CatActionState.Pouncing &&
            State != CatActionState.Alert &&
            State != CatActionState.StartledJump &&
            State != CatActionState.CartoonSkid &&
            State != CatActionState.BonkDizzy &&
            State != CatActionState.Purring)
        {
            desiredStandX = rat.X;
            desiredStandY = rat.Y;
            double ratDist = double.Hypot(rat.X - X, rat.Y - Y);
            if (_ratPounceCooldown <= 0 && ratDist > 68 * settings.Scale && ratDist < 175 * settings.Scale)
            {
                _ratPounceCooldown = 2.4 + _rng.NextDouble() * 1.4;
                TriggerPounceToward(rat.X, rat.Y, particles, settings.Scale, slapOnLanding: false);
            }
            else if (State != CatActionState.Running)
            {
                State = CatActionState.Running;
                StateTime = 0;
            }
        }

        // Smooth, natural eye tracking: concentrates on cursor when sitting or being chased,
        // with realistic occasional curious glances away when calm and looking back over shoulder while fleeing!
        UpdateNaturalEyeGaze(
            dt,
            cursorX,
            cursorY,
            targetX,
            targetY,
            cursorMovedRecently,
            shyBeingChased,
            chasingRat,
            settings);

        double distToTarget = double.Hypot(targetX - X, targetY - Y);
        double distToStand = double.Hypot(desiredStandX - X, desiredStandY - Y);
        double stopRadius = 22 * settings.Scale;
        double wakeDistance = (settings.BehaviorMode == BehaviorMode.PlayfulZoomies ? 64 : 80) * settings.Scale;
        double runDistance = (settings.BehaviorMode == BehaviorMode.PlayfulZoomies ? 140 : 235) * settings.Scale;

        switch (State)
        {
            case CatActionState.Sitting:
                Vx *= Math.Pow(0.001, dt);
                Vy *= Math.Pow(0.001, dt);
                JumpHeight = 0;
                BodyRotationDeg = 0;
                AnimPhase += dt * 2.0;

                // Natural real-cat turn: eyes glance first for a brief beat, then smoothly pivot to face cursor!
                double cursorSideDx = targetX - X;
                bool sitWantLeft = cursorSideDx < 0;
                if (sitWantLeft != FacingLeft && Math.Abs(cursorSideDx) > 42 * settings.Scale && _turnCooldown <= 0)
                {
                    _sitOppositeLookTimer += dt;
                    if (_sitOppositeLookTimer >= 0.14)
                    {
                        FacingLeft = sitWantLeft;
                        _sitOppositeLookTimer = 0;
                        _turnCooldown = 0.42;
                    }
                }
                else
                {
                    _sitOppositeLookTimer = Math.Max(0, _sitOppositeLookTimer - dt * 2.0);
                }

                if (settings.BehaviorMode != BehaviorMode.SitAndWatch &&
                    (distToStand > wakeDistance || (toyDot.IsDroppedToy && distToTarget > 48 * settings.Scale)))
                {
                    _idleSeconds = 0;
                    if (StateTime > 2.4)
                    {
                        State = CatActionState.Alert;
                        StateTime = 0;
                        SpawnAlertBang(particles, settings.Scale);
                    }
                    else
                    {
                        State = distToStand > runDistance ? CatActionState.Running : CatActionState.Walking;
                        StateTime = 0;
                    }
                    break;
                }

                // Distinct idle personality preferences per cat!
                _idleSeconds += dt;
                if (!cursorMovedRecently || settings.BehaviorMode == BehaviorMode.SitAndWatch || _independentRoamActive)
                {
                    if (_idleSeconds >= _sleepAfterSeconds && settings.BehaviorMode != BehaviorMode.PlayfulZoomies)
                    {
                        State = CatActionState.Sleeping;
                        StateTime = 0;
                        _particleTimer = 0.6;
                    }
                    else if (StateTime >= _nextIdleActionAt)
                    {
                        _nextIdleActionAt = (Index == 1 ? 3.8 : 5.5) + _rng.NextDouble() * 4.5;
                        double roll = _rng.NextDouble();
                        if (Index == 1)
                        {
                            // Playful Cat 2 favors backflips, roll-overs, batting & meows!
                            if (roll < 0.25) ForceState(CatActionState.Backflip, particles, settings.Scale);
                            else if (roll < 0.50) ForceState(CatActionState.RollOver, particles, settings.Scale);
                            else if (roll < 0.75) ForceState(CatActionState.Batting, particles, settings.Scale);
                            else ForceState(CatActionState.Meow, particles, settings.Scale);
                        }
                        else if (Index == 2)
                        {
                            // Chill Cat 3 favors stretching, grooming, rolling over & cozy napping!
                            if (roll < 0.30) ForceState(CatActionState.Grooming, particles, settings.Scale);
                            else if (roll < 0.58) ForceState(CatActionState.Stretching, particles, settings.Scale);
                            else if (roll < 0.80) ForceState(CatActionState.RollOver, particles, settings.Scale);
                            else ForceState(CatActionState.Sleeping, particles, settings.Scale);
                        }
                        else
                        {
                            if (roll < 0.24 && distToTarget < 115 * settings.Scale)
                                ForceState(CatActionState.Batting, particles, settings.Scale);
                            else if (roll < 0.44)
                                ForceState(CatActionState.Grooming, particles, settings.Scale);
                            else if (roll < 0.64)
                                ForceState(CatActionState.Stretching, particles, settings.Scale);
                            else if (roll < 0.82)
                                ForceState(CatActionState.Meow, particles, settings.Scale);
                            else
                                ForceState(CatActionState.RollOver, particles, settings.Scale);
                        }
                    }
                }
                else
                {
                    _idleSeconds = Math.Max(0, _idleSeconds - dt * 1.5);
                }
                break;

            case CatActionState.Alert:
                Vx = 0;
                Vy = 0;
                if (Math.Abs(targetX - X) > 16 * settings.Scale)
                {
                    FacingLeft = targetX < X;
                }
                SquashStretch = 0.08 * Math.Sin(Math.Min(1, StateTime / 0.22) * Math.PI);
                if (StateTime >= 0.22)
                {
                    State = distToStand > runDistance ? CatActionState.Running : CatActionState.Walking;
                    StateTime = 0;
                }
                break;

            case CatActionState.Walking:
            case CatActionState.Running:
                bool isRunning = State == CatActionState.Running;
                double baseSpeed = isRunning ? (chasingRat ? 410.0 : (settings.BehaviorMode == BehaviorMode.AvoidCursor ? 430.0 : 370.0)) : 180.0;
                if (settings.BehaviorMode == BehaviorMode.PlayfulZoomies) baseSpeed *= 1.25;
                if (Style.Species == CompanionSpecies.Bunny) baseSpeed *= 1.12;
                baseSpeed *= _personalitySpeedFactor;
                double speed = baseSpeed * settings.SpeedMultiplier * Math.Clamp(settings.Scale, 0.75, 1.5);

                double moveTargetX = chasingRat ? rat.X : (toyDot.IsDroppedToy ? toyDot.X : desiredStandX);
                double moveTargetY = chasingRat ? rat.Y : (toyDot.IsDroppedToy ? toyDot.Y : desiredStandY);
                double mdx = moveTargetX - X;
                double mdy = moveTargetY - Y;
                double mdist = double.Hypot(mdx, mdy);

                if (settings.BehaviorMode == BehaviorMode.SitAndWatch)
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                    break;
                }

                // Transition walk <-> run smoothly
                if (!isRunning && mdist > runDistance)
                {
                    State = CatActionState.Running;
                }
                else if (isRunning && mdist < runDistance * 0.55 && !_pendingRapidSlapAfterArrival)
                {
                    State = CatActionState.Walking;
                }

                // Arrived cleanly near destination!
                double arrivalRadius = chasingRat ? 18 * settings.Scale : (toyDot.IsDroppedToy ? 36 * settings.Scale : stopRadius);
                if (!chasingRat && mdist <= arrivalRadius)
                {
                    Vx = 0;
                    Vy = 0;
                    JumpHeight = 0;
                    // Face toward cursor/toy when stopping
                    if (Math.Abs(targetX - X) > 8)
                    {
                        FacingLeft = targetX < X;
                        _turnCooldown = 0.2;
                    }

                    if (_pendingRapidSlapAfterArrival)
                    {
                        _pendingRapidSlapAfterArrival = false;
                        TriggerSlapToward(targetX, targetY, rapidCombo: true, particles, settings.Scale);
                    }
                    else if (_pendingSlapAfterArrival)
                    {
                        _pendingSlapAfterArrival = false;
                        TriggerSlapToward(targetX, targetY, rapidCombo: false, particles, settings.Scale);
                    }
                    else if (toyDot.IsDroppedToy)
                    {
                        double kickAngle = Math.Atan2(toyDot.Y - Y, toyDot.X - X) + (_rng.NextDouble() - 0.5) * 0.7;
                        toyDot.Vx = Math.Cos(kickAngle) * 360;
                        toyDot.Vy = Math.Sin(kickAngle) * 360;
                        toyDot.Squash = 0.38;
                        TriggerSlapToward(toyDot.X, toyDot.Y, rapidCombo: false, particles, settings.Scale);
                    }
                    else
                    {
                        State = CatActionState.Sitting;
                        StateTime = 0;
                        _idleSeconds = 0;
                        if (settings.BehaviorMode == BehaviorMode.FreeRoam || settings.BehaviorMode == BehaviorMode.AvoidCursor || _independentRoamActive)
                        {
                            _roamPauseTimer = (Index == 2 ? 3.5 : 1.8) + _rng.NextDouble() * 4.0;
                            _hasRoamTarget = false;
                        }
                    }
                    break;
                }

                // Smooth steering with gentle slowdown near destination
                double slowFactor = Math.Clamp(mdist / (58 * settings.Scale), 0.42, 1.0);
                double desiredVx = (mdx / mdist) * speed * slowFactor;
                double desiredVy = (mdy / mdist) * speed * slowFactor;

                double steer = 1.0 - Math.Pow(0.0004, dt);
                Vx += (desiredVx - Vx) * steer;
                Vy += (desiredVy - Vy) * steer;

                X += Vx * dt;
                Y += Vy * dt;

                // Clean left/right facing with deadzone & turn cooldown:
                // Only turn when clearly moving horizontally (avoids flipping during vertical moves!)
                bool clearlyHorizontal = Math.Abs(Vx) > 28 && Math.Abs(Vx) > Math.Abs(Vy) * 0.35 && Math.Abs(mdx) > 16 * settings.Scale;
                if (clearlyHorizontal && _turnCooldown <= 0)
                {
                    bool wantLeft = Vx < 0;
                    if (wantLeft != FacingLeft)
                    {
                        FacingLeft = wantLeft;
                        _turnCooldown = 0.18;
                    }
                }

                double actualSpeed = double.Hypot(Vx, Vy);
                AnimPhase += dt * (isRunning ? 11.8 : 8.6) * Math.Clamp(actualSpeed / 165.0, 0.55, 1.65);

                if (Style.Species == CompanionSpecies.Bunny)
                {
                    JumpHeight = Math.Max(0, Math.Sin(AnimPhase)) * (isRunning ? 16 : 9) * settings.Scale;
                }
                else
                {
                    JumpHeight = 0;
                }

                _stepAccumulator += actualSpeed * dt;
                double stepSpacing = (isRunning ? 42 : 30) * settings.Scale;
                if (_stepAccumulator >= stepSpacing)
                {
                    _stepAccumulator = 0;
                    _leftPawNext = !_leftPawNext;
                    if (settings.ShowPawPrints)
                    {
                        SpawnPawPrint(particles, settings.Scale);
                    }
                    if (isRunning)
                    {
                        SpawnDustPuff(particles, settings.Scale);
                    }
                }
                break;

            case CatActionState.CarryingDrag:
                if (!isDragging || !settings.DragCarryBehavior)
                {
                    IsCarryLatched = false;
                    CarrySpeedNormalized = 0;
                    State = CatActionState.Sitting;
                    StateTime = 0;
                    break;
                }

                // Choose clean pull direction based on drag velocity with hysteresis so it never jitters
                if (Math.Abs(cursorVx) > 55 && _turnCooldown <= 0)
                {
                    bool wantLeft = cursorVx < 0;
                    if (wantLeft != FacingLeft)
                    {
                        FacingLeft = wantLeft;
                        _turnCooldown = 0.24;
                    }
                }
                else if (!IsCarryLatched && Math.Abs(cursorX - X) > 26 * settings.Scale && _turnCooldown <= 0)
                {
                    FacingLeft = cursorX < X;
                }

                // Align cat's jaws (-31, -24 in local coords) right onto the dragged cursor/object!
                double carryDir = FacingLeft ? 1.0 : -1.0;
                double mouthAnchorX = cursorX + carryDir * 31.0 * settings.Scale;
                double mouthAnchorY = cursorY + 24.0 * settings.Scale;

                double cdx = mouthAnchorX - X;
                double cdy = mouthAnchorY - Y;
                double cdist = double.Hypot(cdx, cdy);

                if (cdist <= 24.0 * settings.Scale)
                {
                    if (!IsCarryLatched)
                    {
                        IsCarryLatched = true;
                        SquashStretch = 0.12;
                        SpawnSparkle(particles, cursorX, cursorY);
                        if (!_carryGrabAnnouncementSent)
                        {
                            _carryGrabAnnouncementSent = true;
                            SpawnSpeechBubble(particles, settings.Scale, _rng.NextDouble() < 0.5 ? "Got it!" : "Mrrp~");
                            CatVoiceEngine.Play(CatVoiceKind.Trill);
                        }
                    }

                    // Snug elastic lock onto the dragged window/object
                    double snap = 1.0 - Math.Pow(0.000001, dt);
                    double prevX = X;
                    double prevY = Y;
                    X += cdx * snap;
                    Y += cdy * snap;
                    Vx = (X - prevX) / dt;
                    Vy = (Y - prevY) / dt;
                }
                else
                {
                    // Sprint eagerly to catch up & latch onto the dragged object!
                    double catchSpeed = Math.Max(460.0, double.Hypot(cursorVx, cursorVy) * 1.35) * settings.SpeedMultiplier;
                    double step = Math.Min(cdist, catchSpeed * dt);
                    Vx = (cdx / cdist) * catchSpeed;
                    Vy = (cdy / cdist) * catchSpeed;
                    X += (cdx / cdist) * step;
                    Y += (cdy / cdist) * step;
                }

                double carryMoveSpeed = double.Hypot(Vx, Vy);
                CarrySpeedNormalized = Math.Clamp(carryMoveSpeed / 220.0, 0.0, 1.35);

                if (CarrySpeedNormalized > 0.08)
                {
                    // Proud high-stepping mother-cat march while pulling/carrying!
                    AnimPhase += dt * (7.5 + CarrySpeedNormalized * 6.5);
                    _stepAccumulator += carryMoveSpeed * dt;
                    if (_stepAccumulator >= 34 * settings.Scale)
                    {
                        _stepAccumulator = 0;
                        _leftPawNext = !_leftPawNext;
                        if (settings.ShowPawPrints)
                        {
                            SpawnPawPrint(particles, settings.Scale);
                        }
                    }
                }
                else
                {
                    // Holding object gently in jaws while user pauses mid-drag
                    AnimPhase += dt * 1.2;
                }

                // Gentle loving hearts occasionally while carrying like her kitten
                _particleTimer -= dt;
                if (IsCarryLatched && _particleTimer <= 0)
                {
                    _particleTimer = 1.15;
                    SpawnHeart(particles);
                }

                // Keep ToyDot tucked gently inside the jaws while carrying
                if (IsCarryLatched)
                {
                    toyDot.X = cursorX;
                    toyDot.Y = cursorY;
                }
                break;

            case CatActionState.BonkDizzy:
                // Bounce backward briefly on impact, then wobble dizzily with orbiting cartoon stars!
                AnimPhase += dt * 7.5;
                if (StateTime < 0.32)
                {
                    double t = StateTime / 0.32;
                    X += _bonkBounceVx * dt * (1.0 - t * 0.5);
                    JumpHeight = Math.Sin(t * Math.PI) * 24 * settings.Scale;
                }
                else
                {
                    JumpHeight = 0;
                }
                if (StateTime >= 2.35)
                {
                    JumpHeight = 0;
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.CartoonSkid:
                // Dramatic Tom & Jerry paw-braking slide with billowing smoke puffs!
                AnimPhase += dt * 14.0;
                double brake = Math.Pow(0.03, dt);
                Vx *= brake;
                Vy *= brake;
                X += Vx * dt;
                Y += Vy * dt;
                _particleTimer -= dt;
                if (_particleTimer <= 0 && StateTime < 0.42)
                {
                    _particleTimer = 0.09;
                    SpawnDustPuff(particles, settings.Scale);
                }
                if (StateTime >= 0.54)
                {
                    State = chasingRat ? CatActionState.Running : CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.SlapHand:
                // Fast wind-up (0..0.14s) -> snappy slap strike (0.14..0.34s) -> cool recovery (0.34..0.52s)
                Vx *= Math.Pow(0.001, dt);
                Vy *= Math.Pow(0.001, dt);
                AnimPhase += dt * 16.0;
                if (!_slapImpactFired && StateTime >= 0.15)
                {
                    _slapImpactFired = true;
                    double dir = FacingLeft ? -1.0 : 1.0;
                    double hitX = X + dir * 32 * settings.Scale;
                    double hitY = Y - 14 * settings.Scale;
                    SpawnSlapSwipe(particles, hitX, hitY, settings.Scale, FacingLeft);
                    SpawnSparkle(particles, hitX, hitY);
                    SquashStretch = 0.12;
                }
                if (StateTime >= 0.54)
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.RapidSlap:
                // Rapid-fire alternating twin-paw "Bap-Bap-Bap!" combo for 0.95s!
                Vx *= Math.Pow(0.001, dt);
                Vy *= Math.Pow(0.001, dt);
                AnimPhase += dt * 30.0;
                _rapidSlapHitTimer -= dt;
                if (_rapidSlapHitTimer <= 0 && StateTime < 0.82)
                {
                    _rapidSlapHitTimer = 0.16;
                    double dir = FacingLeft ? -1.0 : 1.0;
                    double hitX = X + dir * (30 + _rng.NextDouble() * 8) * settings.Scale;
                    double hitY = Y - (10 + _rng.NextDouble() * 14) * settings.Scale;
                    SpawnSlapSwipe(particles, hitX, hitY, settings.Scale * 0.9, FacingLeft);
                    SpawnSparkle(particles, hitX, hitY);
                }
                if (StateTime >= 0.96)
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.StartledJump:
                // Classic arched-back vertical boing!
                Vx = 0;
                Vy = 0;
                const double boingDuration = 0.56;
                if (StateTime < boingDuration)
                {
                    double t = StateTime / boingDuration;
                    JumpHeight = Math.Sin(t * Math.PI) * 56 * settings.Scale;
                    SquashStretch = Math.Sin(t * Math.PI) * 0.16;
                }
                else if (StateTime < boingDuration + 0.16)
                {
                    JumpHeight = 0;
                    SquashStretch = -0.22 * (1.0 - (StateTime - boingDuration) / 0.16);
                }
                else
                {
                    JumpHeight = 0;
                    SquashStretch = 0;
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.Backflip:
                // Full joyful 360° mid-air somersault!
                Vx *= Math.Pow(0.05, dt);
                Vy *= Math.Pow(0.05, dt);
                const double flipDuration = 0.64;
                if (StateTime < flipDuration)
                {
                    double t = StateTime / flipDuration;
                    JumpHeight = Math.Sin(t * Math.PI) * 68 * settings.Scale;
                    BodyRotationDeg = t * 360.0;
                    if (Math.Abs(t - 0.5) < 0.06)
                    {
                        SpawnSparkle(particles, X, Y - JumpHeight - 18 * settings.Scale);
                    }
                }
                else if (StateTime < flipDuration + 0.15)
                {
                    JumpHeight = 0;
                    BodyRotationDeg = 0;
                    SquashStretch = -0.22 * (1.0 - (StateTime - flipDuration) / 0.15);
                }
                else
                {
                    JumpHeight = 0;
                    BodyRotationDeg = 0;
                    SquashStretch = 0;
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.RollOver:
                Vx = 0;
                Vy = 0;
                AnimPhase += dt * 7.5;
                _particleTimer -= dt;
                if (_particleTimer <= 0)
                {
                    _particleTimer = 0.65;
                    SpawnHeart(particles);
                }
                if (StateTime > 2.6 || (settings.BehaviorMode != BehaviorMode.SitAndWatch && distToStand > wakeDistance * 1.25))
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.Meow:
                Vx = 0;
                Vy = 0;
                AnimPhase += dt * 6.0;
                if (StateTime > 1.35 || (settings.BehaviorMode != BehaviorMode.SitAndWatch && distToStand > wakeDistance * 1.2))
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.Pouncing:
                const double crouchDuration = 0.20;
                const double leapDuration = 0.36;
                const double landDuration = 0.14;

                if (StateTime < crouchDuration)
                {
                    AnimPhase += dt * 28.0;
                    JumpHeight = 0;
                    SquashStretch = -0.16;
                }
                else if (StateTime < crouchDuration + leapDuration)
                {
                    if (!_pounceLeapt)
                    {
                        _pounceLeapt = true;
                        SpawnDustPuff(particles, settings.Scale);
                    }
                    double t = (StateTime - crouchDuration) / leapDuration;
                    double easeT = 1.0 - Math.Pow(1.0 - t, 1.6);
                    X = _pounceStartX + (_pounceTargetX - _pounceStartX) * easeT;
                    Y = _pounceStartY + (_pounceTargetY - _pounceStartY) * easeT;
                    JumpHeight = Math.Sin(t * Math.PI) * 46 * settings.Scale;
                    SquashStretch = 0.14 * Math.Sin(t * Math.PI);
                    AnimPhase += dt * 10;
                }
                else if (StateTime < crouchDuration + leapDuration + landDuration)
                {
                    X = _pounceTargetX;
                    Y = _pounceTargetY;
                    JumpHeight = 0;
                    double lt = (StateTime - crouchDuration - leapDuration) / landDuration;
                    SquashStretch = -0.22 * (1.0 - lt);
                }
                else
                {
                    JumpHeight = 0;
                    SquashStretch = 0;
                    if (_pendingSlapAfterArrival)
                    {
                        _pendingSlapAfterArrival = false;
                        TriggerSlapToward(cursorX, cursorY, rapidCombo: false, particles, settings.Scale);
                    }
                    else
                    {
                        State = CatActionState.Sitting;
                        StateTime = 0;
                        _idleSeconds = 0;
                    }
                }
                break;

            case CatActionState.Batting:
                AnimPhase += dt * 11.0;
                if (StateTime > 1.35 || (settings.BehaviorMode != BehaviorMode.SitAndWatch && distToStand > wakeDistance * 1.15))
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.Stretching:
                AnimPhase += dt * 2.4;
                if (StateTime > 2.3 || (settings.BehaviorMode != BehaviorMode.SitAndWatch && distToStand > wakeDistance * 1.3))
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.Grooming:
                AnimPhase += dt * 7.5;
                if (StateTime > 2.6 || (settings.BehaviorMode != BehaviorMode.SitAndWatch && distToStand > wakeDistance * 1.2))
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                }
                break;

            case CatActionState.Sleeping:
                Vx = 0;
                Vy = 0;
                AnimPhase += dt * 1.5;
                _particleTimer -= dt;
                if (_particleTimer <= 0)
                {
                    _particleTimer = 1.25 + _rng.NextDouble() * 0.55;
                    SpawnZzz(particles, settings.Scale);
                }
                if (settings.BehaviorMode != BehaviorMode.SitAndWatch &&
                    (distToStand > wakeDistance * 1.45 || toyDot.IsDroppedToy))
                {
                    _idleSeconds = 0;
                    State = CatActionState.Alert;
                    StateTime = 0;
                    SpawnAlertBang(particles, settings.Scale);
                }
                break;

            case CatActionState.Purring:
                Vx = 0;
                Vy = 0;
                AnimPhase += dt * 9.0;
                _particleTimer -= dt;
                if (_particleTimer <= 0)
                {
                    _particleTimer = 0.42;
                    SpawnHeart(particles);
                }
                if (StateTime > 2.2)
                {
                    State = CatActionState.Sitting;
                    StateTime = 0;
                    _idleSeconds = 0;
                }
                break;
        }

        // Clamp within virtual screen with comfortable margin
        double margin = 44 * settings.Scale;
        if (screenWidth > margin * 2 && screenHeight > margin * 2)
        {
            X = Math.Clamp(X, margin, screenWidth - margin);
            Y = Math.Clamp(Y, margin + 25 * settings.Scale, screenHeight - 16 * settings.Scale);
        }
    }

    private void UpdatePreviewOnly(double dt, double scale, List<Particle> particles)
    {
        LookX = -0.35 + Math.Sin(BreathPhase * 0.6) * 0.15;
        LookY = 0.35;
        BodyRotationDeg = 0;

        switch (State)
        {
            case CatActionState.Walking:
                AnimPhase += dt * 8.8;
                JumpHeight = Style.Species == CompanionSpecies.Bunny ? Math.Max(0, Math.Sin(AnimPhase)) * 8 : 0;
                break;
            case CatActionState.Running:
                AnimPhase += dt * 14.5;
                JumpHeight = Style.Species == CompanionSpecies.Bunny ? Math.Max(0, Math.Sin(AnimPhase)) * 13 : 0;
                break;
            case CatActionState.SlapHand:
                AnimPhase += dt * 16.0;
                JumpHeight = 0;
                if (StateTime > 0.75)
                {
                    StateTime = 0;
                    _slapImpactFired = false;
                }
                if (!_slapImpactFired && StateTime >= 0.16)
                {
                    _slapImpactFired = true;
                    SpawnSlapSwipe(particles, X - 36 * scale, Y - 14 * scale, scale, FacingLeft);
                    SpawnSparkle(particles, X - 36 * scale, Y - 14 * scale);
                }
                break;
            case CatActionState.RapidSlap:
                AnimPhase += dt * 30.0;
                JumpHeight = 0;
                _rapidSlapHitTimer -= dt;
                if (_rapidSlapHitTimer <= 0)
                {
                    _rapidSlapHitTimer = 0.22;
                    SpawnSlapSwipe(particles, X - 34 * scale, Y - (10 + _rng.NextDouble() * 14) * scale, scale * 0.85, FacingLeft);
                }
                break;
            case CatActionState.StartledJump:
                double bCycle = StateTime % 1.05;
                if (bCycle < 0.56)
                {
                    JumpHeight = Math.Sin((bCycle / 0.56) * Math.PI) * 34;
                }
                else
                {
                    JumpHeight = 0;
                }
                break;
            case CatActionState.Backflip:
                double fCycle = StateTime % 1.15;
                if (fCycle < 0.68)
                {
                    double t = fCycle / 0.68;
                    JumpHeight = Math.Sin(t * Math.PI) * 42;
                    BodyRotationDeg = t * 360.0;
                }
                else
                {
                    JumpHeight = 0;
                    BodyRotationDeg = 0;
                }
                break;
            case CatActionState.RollOver:
                AnimPhase += dt * 7.5;
                JumpHeight = 0;
                break;
            case CatActionState.Meow:
                AnimPhase += dt * 6.0;
                JumpHeight = 0;
                _particleTimer -= dt;
                if (_particleTimer <= 0)
                {
                    _particleTimer = 1.6;
                    SpawnSpeechBubble(particles, scale * 0.85, MeowLines[_rng.Next(MeowLines.Length)]);
                }
                break;
            case CatActionState.CarryingDrag:
                IsCarryLatched = true;
                CarrySpeedNormalized = 0.85;
                AnimPhase += dt * 10.5;
                JumpHeight = 0;
                _particleTimer -= dt;
                if (_particleTimer <= 0)
                {
                    _particleTimer = 1.05;
                    SpawnHeart(particles);
                }
                break;
            case CatActionState.BonkDizzy:
                AnimPhase += dt * 7.5;
                JumpHeight = 0;
                break;
            case CatActionState.CartoonSkid:
                AnimPhase += dt * 12.0;
                JumpHeight = 0;
                break;
            case CatActionState.BeingDragged:
                AnimPhase += dt * 6.5;
                JumpHeight = 14;
                BodyRotationDeg = Math.Sin(AnimPhase * 0.7) * 14.0;
                break;
            case CatActionState.Pouncing:
                AnimPhase += dt * 12;
                double cycle = StateTime % 1.1;
                if (cycle < 0.3)
                {
                    JumpHeight = 0;
                    SquashStretch = -0.14;
                }
                else if (cycle < 0.85)
                {
                    double t = (cycle - 0.3) / 0.55;
                    JumpHeight = Math.Sin(t * Math.PI) * 28;
                    SquashStretch = 0.12 * Math.Sin(t * Math.PI);
                }
                else
                {
                    JumpHeight = 0;
                    SquashStretch = -0.12;
                }
                break;
            case CatActionState.Batting:
                AnimPhase += dt * 10.0;
                JumpHeight = 0;
                break;
            case CatActionState.Grooming:
                AnimPhase += dt * 7.5;
                JumpHeight = 0;
                break;
            case CatActionState.Stretching:
                AnimPhase += dt * 2.5;
                JumpHeight = 0;
                break;
            case CatActionState.Sleeping:
                AnimPhase += dt * 1.5;
                JumpHeight = 0;
                _particleTimer -= dt;
                if (_particleTimer <= 0)
                {
                    _particleTimer = 1.25;
                    SpawnZzz(particles, 1.0);
                }
                break;
            case CatActionState.Purring:
                AnimPhase += dt * 8.5;
                JumpHeight = 0;
                _particleTimer -= dt;
                if (_particleTimer <= 0)
                {
                    _particleTimer = 0.48;
                    SpawnHeart(particles);
                }
                break;
            default:
                AnimPhase += dt * 2.0;
                JumpHeight = 0;
                break;
        }
    }

    private static void NudgeDot(ToyDot toyDot, double fromX, double fromY, double squash)
    {
        toyDot.Squash = Math.Max(toyDot.Squash, squash);
        if (toyDot.IsDroppedToy)
        {
            double angle = Math.Atan2(toyDot.Y - fromY, toyDot.X - fromX);
            toyDot.Vx += Math.Cos(angle) * 240;
            toyDot.Vy += Math.Sin(angle) * 240;
        }
    }

    private void UpdateFreeRoamTarget(
        double dt,
        double screenWidth,
        double screenHeight,
        double scale,
        ref double desiredX,
        ref double desiredY)
    {
        if (_roamPauseTimer > 0)
        {
            _roamPauseTimer -= dt;
            desiredX = X;
            desiredY = Y;
            return;
        }

        if (!_hasRoamTarget)
        {
            double pad = 80 * scale;
            double w = Math.Max(200, screenWidth - pad * 2);
            double h = Math.Max(200, screenHeight - pad * 2);
            _roamTargetX = pad + _rng.NextDouble() * w;
            _roamTargetY = _rng.NextDouble() < 0.65
                ? screenHeight - 55 * scale - _rng.NextDouble() * Math.Min(180, h * 0.4)
                : pad + _rng.NextDouble() * h;
            _hasRoamTarget = true;
        }

        desiredX = _roamTargetX;
        desiredY = _roamTargetY;
    }

    private void UpdateNaturalEyeGaze(
        double dt,
        double cursorX,
        double cursorY,
        double fallbackTargetX,
        double fallbackTargetY,
        bool cursorMovedRecently,
        bool shyBeingChased,
        bool chasingRat,
        AppSettings settings)
    {
        double scale = settings.Scale;
        double headX = X + (FacingLeft ? -8 : 8) * scale;
        double headY = Y - 36 * scale;

        // Primary gaze target: in Shy / SitAndWatch / Sitting, eyes concentrate on the cursor!
        bool preferCursorGaze = settings.BehaviorMode is BehaviorMode.AvoidCursor or BehaviorMode.SitAndWatch
                                || (State == CatActionState.Sitting && !chasingRat);

        double aimX = preferCursorGaze ? cursorX : fallbackTargetX;
        double aimY = preferCursorGaze ? cursorY : fallbackTargetY;

        // When being chased in Shy mode: concentrate on the chasing cursor (peeking back naturally!),
        // alternating briefly with glancing forward where she's running so it looks organic!
        if (shyBeingChased)
        {
            _chaseLookBackPhase += dt;
            bool peekBackAtCursor = (_chaseLookBackPhase % 1.35) < 0.92;
            if (peekBackAtCursor)
            {
                aimX = cursorX;
                aimY = cursorY;
                GazeFocus = 1.0;
            }
            else
            {
                aimX = X + Vx * 0.4;
                aimY = Y + Vy * 0.4;
                GazeFocus = 0.65;
            }
            _naturalGlanceDuration = 0;
        }
        else if (State == CatActionState.Sitting && !chasingRat)
        {
            // While sitting: lock concentration tightly onto cursor whenever cursor moves or is moderately close;
            // when cursor is still for a few seconds, occasionally take a natural curious glance around!
            double distCursor = double.Hypot(cursorX - headX, cursorY - headY);
            if (cursorMovedRecently || distCursor < 220 * scale)
            {
                _naturalGlanceDuration = 0;
                _naturalGlanceTimer = 3.2 + _rng.NextDouble() * 3.5;
                GazeFocus = Math.Clamp(1.15 - distCursor / (650.0 * scale), 0.72, 1.0);
            }
            else if (_naturalGlanceDuration > 0)
            {
                _naturalGlanceDuration -= dt;
                double smoothAway = 1.0 - Math.Pow(0.004, dt);
                LookX += (_naturalGlanceX - LookX) * smoothAway;
                LookY += (_naturalGlanceY - LookY) * smoothAway;
                GazeFocus += (0.25 - GazeFocus) * smoothAway;
                return;
            }
            else
            {
                GazeFocus = 0.85;
                _naturalGlanceTimer -= dt;
                if (_naturalGlanceTimer <= 0)
                {
                    _naturalGlanceTimer = 4.2 + _rng.NextDouble() * 4.8;
                    _naturalGlanceDuration = 1.1 + _rng.NextDouble() * 1.2;
                    // Pick a cute natural glance (slightly up, side, or down toward paws)
                    _naturalGlanceX = (_rng.NextDouble() - 0.5) * 1.5;
                    _naturalGlanceY = (_rng.NextDouble() - 0.55) * 1.1;
                }
            }
        }
        else
        {
            GazeFocus = chasingRat ? 1.0 : 0.75;
        }

        double dx = aimX - headX;
        double dy = aimY - headY;
        double dist = Math.Max(1.0, double.Hypot(dx, dy));

        double desiredLookX = Math.Clamp(dx / Math.Max(dist, 55.0), -1.0, 1.0);
        double desiredLookY = Math.Clamp(dy / Math.Max(dist, 55.0), -1.0, 1.0);

        // Faster snap when concentrating on a moving/chasing cursor, gentle drift otherwise
        double smooth = 1.0 - Math.Pow(GazeFocus > 0.8 ? 0.0004 : 0.0025, dt);
        LookX += (desiredLookX - LookX) * smooth;
        LookY += (desiredLookY - LookY) * smooth;
    }

    private void UpdateBlink(double dt)
    {
        if (State == CatActionState.Sleeping)
        {
            BlinkAmount = 1.0;
            return;
        }

        if (_blinkProgress >= 0)
        {
            _blinkProgress += dt / 0.16;
            if (_blinkProgress >= 1.0)
            {
                _blinkProgress = -1;
                BlinkAmount = 0;
                _nextBlinkTimer = 2.2 + _rng.NextDouble() * 3.8;
            }
            else
            {
                BlinkAmount = Math.Sin(_blinkProgress * Math.PI);
            }
        }
        else
        {
            BlinkAmount = 0;
            _nextBlinkTimer -= dt;
            if (_nextBlinkTimer <= 0)
            {
                _blinkProgress = 0;
            }
        }
    }

    private void UpdateEarTwitch(double dt)
    {
        if (_earTwitchProgress >= 0)
        {
            _earTwitchProgress += dt / 0.22;
            if (_earTwitchProgress >= 1.0)
            {
                _earTwitchProgress = -1;
                EarTwitch = 0;
                _nextEarTwitchTimer = 3.5 + _rng.NextDouble() * 5.0;
            }
            else
            {
                EarTwitch = Math.Sin(_earTwitchProgress * Math.PI * 2) * (1.0 - _earTwitchProgress);
            }
        }
        else
        {
            EarTwitch = 0;
            _nextEarTwitchTimer -= dt;
            if (_nextEarTwitchTimer <= 0)
            {
                _earTwitchProgress = 0;
            }
        }
    }

    private double GetTailSpeed() => State switch
    {
        CatActionState.Running => 9.0,
        CatActionState.Walking => 5.5,
        CatActionState.Pouncing => 12.0,
        CatActionState.SlapHand or CatActionState.RapidSlap => 11.5,
        CatActionState.CarryingDrag => 7.5,
        CatActionState.StartledJump => 14.0,
        CatActionState.Purring or CatActionState.RollOver => 6.0,
        CatActionState.Batting => 7.0,
        CatActionState.Sleeping => 0.7,
        _ => 2.2
    };

    private void SpawnPawPrint(List<Particle> particles, double scale)
    {
        double angle = Math.Atan2(Vy, Vx) * 180.0 / Math.PI + 90.0;
        double sideOffset = (_leftPawNext ? -6 : 6) * scale;
        double backX = X - (Vx != 0 ? Math.Sign(Vx) * 6 * scale : 0);
        particles.Add(new Particle
        {
            Kind = ParticleKind.PawPrint,
            X = backX,
            Y = Y + sideOffset * 0.45,
            AngleDeg = angle,
            Scale = 0.78 * scale,
            Lifetime = 2.4,
            Color = Style.PawPrintColor
        });
    }

    private void SpawnDustPuff(List<Particle> particles, double scale)
    {
        for (int i = 0; i < 2; i++)
        {
            particles.Add(new Particle
            {
                Kind = ParticleKind.DustPuff,
                X = X + (FacingLeft ? 14 : -14) * scale + (_rng.NextDouble() - 0.5) * 10,
                Y = Y - 2 + (_rng.NextDouble() - 0.5) * 6,
                Vx = (FacingLeft ? 18 : -18) + (_rng.NextDouble() - 0.5) * 18,
                Vy = -14 - _rng.NextDouble() * 14,
                Scale = (0.7 + _rng.NextDouble() * 0.5) * scale,
                Lifetime = 0.55,
                Color = System.Windows.Media.Color.FromRgb(235, 235, 240)
            });
        }
    }

    private void SpawnHeart(List<Particle> particles)
    {
        particles.Add(new Particle
        {
            Kind = ParticleKind.Heart,
            X = X + (_rng.NextDouble() - 0.5) * 28,
            Y = Y - 54 + (_rng.NextDouble() - 0.5) * 10,
            Vx = (_rng.NextDouble() - 0.5) * 20,
            Vy = -36 - _rng.NextDouble() * 18,
            Scale = 0.8 + _rng.NextDouble() * 0.4,
            Lifetime = 1.25,
            Color = _rng.NextDouble() < 0.65
                ? System.Windows.Media.Color.FromRgb(244, 108, 144)
                : System.Windows.Media.Color.FromRgb(242, 184, 48)
        });
    }

    private void SpawnZzz(List<Particle> particles, double scale)
    {
        particles.Add(new Particle
        {
            Kind = ParticleKind.Zzz,
            X = X + (FacingLeft ? -14 : 14) * scale,
            Y = Y - 30 * scale,
            Vx = (FacingLeft ? -10 : 10),
            Vy = -26,
            Scale = (0.85 + _rng.NextDouble() * 0.35) * scale,
            Lifetime = 1.85,
            Color = Style.EyeRingColor,
            Text = _rng.NextDouble() < 0.5 ? "z" : "Z"
        });
    }

    private void SpawnAlertBang(List<Particle> particles, double scale, string text = "!")
    {
        particles.Add(new Particle
        {
            Kind = ParticleKind.AlertBang,
            X = X + (FacingLeft ? -12 : 12) * scale,
            Y = Y - 66 * scale,
            Vx = 0,
            Vy = -22,
            Scale = 1.0 * scale,
            Lifetime = 0.55,
            Color = Style.EyeRingColor,
            Text = text
        });
    }

    private void SpawnSlapSwipe(List<Particle> particles, double x, double y, double scale, bool facingLeft)
    {
        particles.Add(new Particle
        {
            Kind = ParticleKind.SlapSwipe,
            X = x,
            Y = y,
            Vx = facingLeft ? -26 : 26,
            Vy = 8,
            Scale = scale,
            Lifetime = 0.28,
            Color = Style.EyeRingColor,
            FacingLeft = facingLeft
        });
    }

    private void SpawnSpeechBubble(List<Particle> particles, double scale, string text)
    {
        particles.Add(new Particle
        {
            Kind = ParticleKind.SpeechBubble,
            X = X + (FacingLeft ? -18 : 18) * scale,
            Y = Y - 74 * scale,
            Vx = 0,
            Vy = -14,
            Scale = scale,
            Lifetime = 1.35,
            Color = Style.BodyColor,
            Text = text
        });
    }

    private void SpawnSparkle(List<Particle> particles, double x, double y)
    {
        for (int i = 0; i < 4; i++)
        {
            double a = (i / 4.0) * Math.PI * 2 + _rng.NextDouble() * 0.6;
            double spd = 34 + _rng.NextDouble() * 30;
            particles.Add(new Particle
            {
                Kind = ParticleKind.Sparkle,
                X = x,
                Y = y,
                Vx = Math.Cos(a) * spd,
                Vy = Math.Sin(a) * spd,
                Scale = 0.75 + _rng.NextDouble() * 0.45,
                Lifetime = 0.45,
                Color = Style.EyeRingColor
            });
        }
    }
}
