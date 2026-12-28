# Nitk Karaoke

A real-time, high-traffic-ready YouTube karaoke room web application built with **.NET 10**, **Blazor WebAssembly**, **SignalR**, and **MudBlazor**.

Open a karaoke screen on your TV or PC, scan the QR code from any phone, and queue songs together — no app installation or account required.

![Nitk Karaoke TV Screen](docs/design/mockups/ref-screen.jpg)

---

## Features (Current Baseline — Phase 1)
- **TV / PC Karaoke Screen (`/screen/{RoomCode}`):**
  - Unobstructed 16:9 YouTube IFrame Player with auto-advance
  - Offline SVG QR code (`QRCoder`) + collapsible sidebar with floating corner QR badge
  - 12-second **Up Next** banner before the current song finishes
  - Keyboard shortcuts (`Space` Play/Pause, `N` Next, `F` Fullscreen)
  - `HostKey` persisted in `localStorage` to automatically reclaim the screen on refresh
- **Mobile Remote Control (`/remote/{RoomCode}`):**
  - Paste any YouTube URL or 11-character video ID (auto-resolves titles via cached oEmbed `GET /api/yt/meta`)
  - **Add to Queue** or **Play Next** (priority insert), reorder up, remove, skip
  - Remote **Volume Down / Mute / Volume Up** & Play/Pause synced via SignalR
  - Live connection status badge with automatic room rejoin on reconnect
- **High-Traffic & Zero-Quota Architecture:**
  - Thread-safe `InMemoryRoomManager` with per-room locking and 100-song queue cap
  - Background `RoomCleanupService` that evicts idle rooms after 6 hours
  - Fixed-window rate limiting (`/api/*`), Brotli/Gzip response compression, `OutputCache`, and `/health`

---

## Tech Stack
- **.NET 10** (`net10.0`) — ASP.NET Core + Blazor `InteractiveWebAssembly`
- **SignalR** — Real-time room, queue, and playback synchronization (`/hubs/karaoke`)
- **MudBlazor** — "Midnight Neon Stage" dark UI theme
- **QRCoder** — Pure C# offline SVG QR code generation

---

## Project Structure

```text
├── source/
│   ├── NitkKaraoke.slnx              # .NET 10 solution
│   ├── NitkKaraoke/                  # ASP.NET Core server, SignalR Hub, APIs
│   ├── NitkKaraoke.Client/           # Blazor WebAssembly UI (Home, Screen, Remote)
│   └── NitkKaraoke.Shared/           # Shared models, SignalR contracts, QR & URL parser
└── docs/
    ├── README.md                     # Documentation hub
    ├── plans/                        # Multi-agent roadmap (Waves 1–4)
    ├── manual/                       # User & Host Manual + feature wireframes
    ├── design/                       # Midnight Neon Stage design system & mockups
    └── guides/                       # Google & YouTube API setup guide
```

---

## Quick Start

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Run Locally
```bash
dotnet run --project source/NitkKaraoke/NitkKaraoke.csproj
```
Open `http://localhost:5280` in your browser:
1. Click **Create Karaoke Room** to open the TV/PC screen.
2. Scan the QR code on your phone (or open `/remote/{RoomCode}`) to queue songs.

### Build
```bash
dotnet build source/NitkKaraoke.slnx
```

---

## Documentation
- **[Documentation Hub](docs/README.md)**
- **[User & Host Manual](docs/manual/USER_MANUAL.md)**
- **[Design System ("Midnight Neon Stage")](docs/design/DESIGN_SYSTEM.md)**
- **[Multi-Agent Implementation Plan](docs/plans/IMPLEMENTATION_PLAN.md)**
- **[Google & YouTube API Setup](docs/guides/GOOGLE_YOUTUBE_SETUP.md)**
