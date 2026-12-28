# Code Signing Policy

Free code signing is provided by [SignPath.io](https://signpath.io/), using a certificate by the [SignPath Foundation](https://signpath.org/).

## Signing Scope

Only binaries built directly from this public repository (`narayane88/CatCursor`) through our GitHub Actions CI workflow are submitted for code signing:

- `CatCursor.exe` / `CatCursor.dll` — Windows desktop companion application
- `CatCursor-Setup.exe` — Per-user Windows installer bundling `CatCursor`

No third-party binaries, closed-source components, or unrelated tools are signed under this project.

## Team Roles & Approval Process

- **Committers & Maintainers**: `narayane88`
- **Reviewers & Signing Approvers**: `narayane88`
- All signed releases are built reproducibly from tagged commits on the `main` branch via GitHub Actions (`.github/workflows/build.yml`) and manually reviewed before approval and publication to [GitHub Releases](https://github.com/narayane88/CatCursor/releases).

## Privacy Policy

CatCursor runs entirely locally on the user's Windows PC:

- **No telemetry, analytics, ads, or tracking** of any kind.
- **No personal data** is collected, stored externally, or transmitted.
- User preferences are stored locally in `%AppData%\CatCursor\settings.json`.
- The only network connection made by CatCursor is an optional read-only check to the public GitHub Releases API (`https://api.github.com/repos/narayane88/CatCursor/releases/latest`) to check for newer releases. Users can disable automatic updates anytime in CatCursor Studio.
