# CatCursor v2.2.0

A lightweight, native Windows 10/11 WPF desktop companion that walks, runs, sits, turns smoothly in 3D, slaps clicks, pulls dragged windows like her kitten, chases a Tom & Jerry cartoon rat, and talks with built-in cat voices across your desktop.

## Install (Windows 10 / 11)

Download and run **`CatCursor-Setup-v2.2.0.exe`** from the [Releases](https://github.com/narayane88/CatCursor/releases/latest) page (no administrator rights required):

- Installs to `%LocalAppData%\Programs\CatCursor`
- Automatically adds CatCursor to **Windows Startup** (`--minimized`)
- Creates **Desktop** and **Start Menu** shortcuts with a custom cat icon
- Registers **CatCursor — Desktop Companion** in Windows **Installed Apps** for clean one-click uninstall
- **Built-in Auto-Updater**: Automatically checks GitHub Releases on startup (and every 6 hours) and upgrades seamlessly to the latest release!

## Highlights

- **3D Plush & Sticker Art (9 Companions)**:
  - Toggleable **3D Plush Shading & Glossy Marble Eyes** (volumetric lighting, under-chin shadows, 3D tail sheen, puffy cheek muzzle, and whiskers) or classic flat vinyl-sticker outline.
  - Switch between **Shadow Cat**, **Cloud 3D Kitty**, **Tuxedo Cat**, **Marmalade Tabby**, **Mochi White**, **Calico Lucky**, **Sakura Kitty**, **Shiba Buddy**, and **Velvet Bunny** — with up to **3 independent cats** on screen at once.
- **Natural Smooth 3D Rotation & Eye Tracking**:
  - Continuous 3D sitting turn (Left ↔ Front 3D ↔ Right) with natural look-first anticipation — never snaps or splits.
  - Retina/pupil-only eye tracking keeps the face, nose, mouth, and whiskers steady while the pupils follow your cursor smoothly.
- **Interactive Mouse & Window Actions**:
  - **Drag any window or file**: Cat latches on and pulls/carries it like her kitten.
  - **Left-Click**: Paw slap with golden swipe arcs (or pounce from mid-range).
  - **Right-Click**: Rapid twin-paw `"Bap-Bap-Bap!"` combo (or startled boing jump if right on the cat).
  - **Double-Click**: Acrobatic 360° backflip.
  - **Drag & Drop Any Cat**: Pick up any cat by the scruff and drop it anywhere (in Free Roam, Zoomies, Sit & Watch, and Shy modes).
- **Tom & Jerry Cartoon Rat Chases**:
  - Automatic episodes in **Free Roam** or when idle (or trigger anytime via **Spawn Rat!**): Jerry rips open a cartoon screen hole, teases Tom, dashes back inside, and triggers slapstick **Bonk Dizzy**, **Cartoon Skid**, and **`POW!` Fight Cloud** moments.
- **5 Behavior Modes**: *Follow Cursor*, *Playful Zoomies*, *Free Roam*, *Shy* (keeps a wide distance from your cursor & peeks back while fleeing), and *Sit & Watch*.
- **Built-In Offline Cat Voices**: Synthesized meows, purrs, trills, slap pops, startled chirps, cartoon bonks, and rat squeaks — with one-click **Mute** and a **Volume** slider in CatCursor Studio and the system tray.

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
