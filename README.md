# CatCursor v2.2.0

A lightweight, native Windows 10/11 WPF desktop companion that walks, runs, sits, rotates smoothly in 3D, slaps clicks, pulls dragged windows like her kitten, chases a Tom & Jerry cartoon rat, and talks with built-in cat voices across your desktop.

![CatCursor 9 Interactive 3D & Sticker Companions](docs/images/hero-companions.png)

## Quick Install (Windows 10 / 11)

Download and run **`CatCursor-Setup-v2.2.0.exe`** from the [Latest Release](https://github.com/narayane88/CatCursor/releases/latest) page (no administrator rights required):

- Installs cleanly to `%LocalAppData%\Programs\CatCursor`
- Automatically adds CatCursor to **Windows Startup** (`--minimized`)
- Creates **Desktop** and **Start Menu** shortcuts with a custom black-cat icon
- Registers **CatCursor — Desktop Companion** in Windows **Installed Apps** for one-click uninstall
- **Built-In Auto-Updater**: Checks GitHub Releases automatically on startup & every 6 hours and upgrades seamlessly to the latest release

---

## Interactive Actions & Tom & Jerry Comedy

![Interactive Actions, Kitten-Carry Drag & Tom & Jerry Chases](docs/images/actions-and-tom-jerry.png)

| Action / Trigger | What Your Cat Does |
|---|---|
| **Left-Click nearby** | Whips out a paw slap with golden swipe arcs & pink toe beans (or pounces from mid-range) |
| **Right-Click nearby** | Rapid twin-paw `"Bap-Bap-Bap!"` flurry (or startled boing jump if right on the cat) |
| **Double-Click** | Acrobatic 360° mid-air backflip with sparkles |
| **Drag any window or file** | Latches onto the dragged object and marches alongside pulling it like her kitten |
| **Drag & Drop any cat** | Pick up any cat by the scruff and place it anywhere *(active in Free Roam, Zoomies, Sit & Watch, and Shy modes)* |
| **Wiggle cursor over head** | Pet the cat for purring & floating hearts |
| **Idle or Free Roam (or *Spawn Rat!*)** | Launches a Tom & Jerry cartoon rat chase with screen-tear entrance, cheese-stealing Jerry, **Bonk Dizzy** stars, **Cartoon Skid**, and **`POW!`** fight clouds |

---

## Smooth 3D Rotation & Retina Eye Tracking

![Smooth Continuous 3D Sitting Rotation & Retina Eye Tracking](docs/images/smooth-3d-rotation.png)

- **Continuous 3D Sitting Turn**: Instead of snapping left/right, sitting cats smoothly pivot through a symmetrical front-facing 3D view (`+1.0 → 0.0 → -1.0`) with natural glance-first anticipation.
- **Retina-Only Cursor Tracking**: Eye sockets, nose, cheek puffs, mouth, and whiskers stay steady while only the glossy dark pupils glide inside the eyes to track your pointer.
- **3D Plush vs. Classic Sticker Toggle**: Switch anytime between volumetric 3D plush shading & glossy glass-marble eyes or flat minimalist vinyl-sticker art.

---

## Behavior Modes, Squads & Cat Voices

- **5 Behavior Modes**:
  - **Follow Cursor** — Walks, runs, sits beside your pointer, and reacts to clicks & window drags.
  - **Playful Zoomies** — Faster sprints, frequent pounces, and extra energy.
  - **Free Roam** — Explores your desktop autonomously with automatic Tom & Jerry rat chases.
  - **Shy** — Never follows your cursor; keeps a wide safe distance, peeks back over her shoulder while fleeing, and watches warily from afar.
  - **Sit & Watch** — Stays perched wherever you drop her and tracks your cursor with her eyes.
- **Independent Multi-Cat Squads (1–3 Cats)**: Each cat has its own speed, roaming rhythm, reaction personality, and sibling spacing so 3 cats never move like clones.
- **Built-In Offline Cat Voices**: Synthesized meows, purrs, trills, paw slaps, startled chirps, cartoon bonks, and rat squeaks — with a one-click **Voice: ON / Muted** button and **Volume** slider in CatCursor Studio and the system tray.

---

## Build from Source

Requires the **.NET 10 SDK** on Windows:

```powershell
# Build the desktop app
dotnet publish CatCursor.csproj -c Release -o publish\app

# Package payload & build standalone single-file installer
New-Item -ItemType Directory -Force -Path Installer\Payload | Out-Null
Compress-Archive -Path publish\app\* -DestinationPath Installer\Payload\CatCursorPayload.zip -Force
dotnet publish Installer\CatCursorSetup.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -o publish\setup
```

---

## Code Signing Policy & Privacy

- **Code Signing**: Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/). See [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md) for signing scope, CI build process, and maintainer roles.
- **Privacy**: CatCursor runs 100% locally with **zero telemetry, ads, or personal data collection**. The only optional network request is checking `api.github.com/repos/narayane88/CatCursor/releases/latest` for updates (can be disabled in settings).

## License

Released under the [MIT License](LICENSE).
