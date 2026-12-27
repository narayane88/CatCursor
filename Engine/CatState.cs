namespace CatCursor.Engine;

public enum CatActionState
{
    Sitting,
    Alert,
    Walking,
    Running,
    Pouncing,
    Batting,
    SlapHand,      // Left-click single big paw slap with swipe arc!
    RapidSlap,     // Right-click rapid alternating "bap-bap-bap" double-paw flurry!
    StartledJump,  // Classic startled arched-back vertical boing jump!
    Backflip,      // Acrobatic 360° joyful somersault!
    RollOver,      // Cute belly-up playful flop & paw wiggle!
    Meow,          // Expressive head-tilt meow with sticker speech bubble!
    CarryingDrag,  // Grips & pulls dragged windows/objects like a mother cat carrying her kitten!
    BonkDizzy,     // Hilarious Tom & Jerry wall-bonk at the mouse hole with circling stars!
    CartoonSkid,   // Comedic paw-braking skid when Jerry makes a sharp U-turn!
    BeingDragged,  // Picked up by the user and dangling gently by the scruff!
    Stretching,
    Grooming,
    Sleeping,
    Purring
}

public enum ParticleKind
{
    PawPrint,
    Heart,
    Zzz,
    Sparkle,
    AlertBang,
    DustPuff,
    SlapSwipe,     // Curved comic paw-slap motion arc!
    SpeechBubble,  // Cute white sticker speech bubble ("Meow~", "Bap!", etc.)
    TussleCloud,   // Classic boiling Tom & Jerry cartoon fight dust cloud!
    TearScrap      // Fluttering torn paper/screen shard when the screen rips open!
}

public sealed class Particle
{
    public ParticleKind Kind { get; init; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public double AngleDeg { get; set; }
    public double Scale { get; set; } = 1.0;
    public double Age { get; set; }
    public double Lifetime { get; init; } = 1.5;
    public System.Windows.Media.Color Color { get; init; }
    public string Text { get; init; } = string.Empty;
    public bool FacingLeft { get; init; } = true;

    public double Progress => Math.Clamp(Age / Math.Max(0.001, Lifetime), 0.0, 1.0);
    public bool IsDead => Age >= Lifetime;
}

public sealed class ToyDot
{
    public bool IsDroppedToy { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public double Squash { get; set; }
    public double PulsePhase { get; set; }
}

public enum RatPhase
{
    Hidden,
    TearingOpen,   // Screen rips open & tiny rat paws pry the torn flaps apart!
    PeekingOut,    // Jerry peeks out from behind the torn screen taunting Tom!
    Chasing,       // Wild Tom & Jerry chase across the desktop!
    DashingToHole, // Jerry sprints straight back into the torn screen!
    GigglingInHole // Jerry safely behind the torn screen peeking & giggling at dizzy Tom!
}

public sealed class MouseHole
{
    public bool Active { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double SlitProgress { get; set; } // 0..1 vertical rip slit length (tearing down / zipping shut)
    public double OpenScale { get; set; }    // 0..1+ how wide the torn screen flaps are pried open
    public double AnimTime { get; set; }     // Continuous animation timer for flap flutter & rip sparks
    public double TiltDeg { get; set; }      // Slight organic hand-ripped angle (-7..+7 deg)
    public int Seed { get; set; } = 1;       // Deterministic jagged tear profile per spawn
    public double RipPawsAlpha { get; set; } // 0..1 tiny rat paws gripping & prying the torn edges
    public int ScrapSpawnedCount { get; set; }
    public bool Closing { get; set; }
    public bool OnLeftSide { get; set; }
}

public sealed class CartoonRat
{
    public bool Active { get; set; }
    public RatPhase Phase { get; set; } = RatPhase.Hidden;
    public bool IsEscaping => Phase == RatPhase.DashingToHole || Phase == RatPhase.GigglingInHole;
    public bool CarryingCheese { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public bool FacingLeft { get; set; } = true;
    public double RunPhase { get; set; }
    public double PhaseTimer { get; set; }
    public double LifeTimer { get; set; }
    public double MaxChaseDuration { get; set; } = 11.0;
    public double WaypointX { get; set; }
    public double WaypointY { get; set; }
    public double WaypointTimer { get; set; }
    public double SqueakCooldown { get; set; }
    public double TussleCooldown { get; set; }
    public double HopHeight { get; set; }
}
