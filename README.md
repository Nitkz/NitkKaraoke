# Nitk Karaoke

A real-time, high-traffic-ready YouTube karaoke room web application built with **.NET 10**, **Blazor WebAssembly**, **SignalR**, and **MudBlazor**.

Open a karaoke screen on your TV or PC, scan the QR code or enter a 6-digit TV pairing code from any phone, and queue songs together — no app installation or account required.

![Nitk Karaoke TV Screen](docs/design/mockups/ref-screen.jpg)

---

## Features
- **TV / PC Karaoke Screen (`/screen/{RoomCode}` & `/tv`):**
  - Unobstructed 16:9 YouTube IFrame Player with auto-advance, seek bar, restart, smooth fade-out stop, tempo (`0.75x`–`1.5x`), and 8s intro/outro auto-skip
  - Autoplay gate overlay ("Tap to Start") and unavailable-video auto-skip with blocked-video reporting (`/api/yt/blocked/{videoId}`)
  - Offline SVG QR code (`QRCoder`) + collapsible sidebar with **Search** and **Up Next** tabs
  - 6-digit TV pairing (`/tv`) to hand off a room from any phone directly to a TV browser
  - Keyboard shortcuts (`Space` Play/Pause, `R` Restart, `S` Fade Stop, `N` Next, `[` / `]` Tempo, `F` Fullscreen)
  - `HostKey` persisted in `localStorage` to automatically reclaim the screen on refresh
- **Mobile Remote Control (`/remote/{RoomCode}`):**
  - Library-first + quota-safe YouTube search (`Karaoke` / `All` / `Listen` modes, autocomplete suggestions, or direct YouTube URL/ID)
  - **Add to Queue**, **Play Next**, **Play Now**, shuffle, undo, reorder, remove, and skip
  - 4-digit Host PIN lock/unlock, Room Library & Stats, and **Send to TV**
  - Remote **Volume / Mute / Play / Pause** synced via SignalR
- **Party, Social & Localization:**
  - Live non-blocking side-rail sticker reactions (`ReactionRail`) & DJ Soundboard (`SfxPad`)
  - Festive / New Year countdown overlay (`FestiveOverlay`)
  - Thai / English (`TH | EN`) UI localization (`LanguageService` with embedded `Strings.th.json` / `Strings.en.json`)
  - Home Vibe & Taste Profile wizard ranking 7 curated playlists (42 tracks in `wwwroot/data/playlists.json`)
- **Production, Persistence & Testing:**
  - Thread-safe `InMemoryRoomManager` with per-room locking, 100-song queue cap, and 6-hour `RoomCleanupService`
  - LiteDB persistence (`App_Data/feedback.db` & `App_Data/search-cache.db`), optional Google Sign-In, feedback endpoint (`/api/feedback`), and `/privacy` page
  - Fixed-window rate limiting (`/api/*`), Brotli/Gzip response compression, `OutputCache`, `/health`, `.NET` SDK container deployment, and `xUnit` + SignalR load tests

---

## Tech Stack
- **.NET 10** (`net10.0`) — ASP.NET Core + Blazor `InteractiveWebAssembly`
- **SignalR** — Real-time room, queue, pairing, and party synchronization (`/hubs/karaoke`, `/hubs/tv-pairing`)
- **MudBlazor** — "Midnight Neon Stage" dark UI theme
- **QRCoder** — Pure C# offline SVG QR code generation

---

## Project Structure

```text
├── source/
│   ├── NitkKaraoke.slnx              # .NET 10 solution
│   ├── NitkKaraoke/                  # ASP.NET Core server, SignalR Hubs, APIs, Search & Catalog
│   ├── NitkKaraoke.Client/           # Blazor WebAssembly UI (Home, Screen, Remote, TvPair, i18n)
│   ├── NitkKaraoke.Shared/           # Shared models, SignalR contracts, QR & URL parser
│   └── NitkKaraoke.Tests/            # xUnit unit, integration & SignalR load tests
└── docs/
    ├── README.md                     # Documentation hub
    ├── plans/                        # Master plan index + archive/ (completed Waves 1–4)
    ├── manual/                       # User & Host Manual + feature wireframes
    ├── design/                       # Midnight Neon Stage design system & mockups
    └── guides/                       # Google/YouTube API & Docker deployment guides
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
1. Click **Create Karaoke Room** to open the TV/PC screen (or open `/tv` on a TV and pair from your phone).
2. Scan the QR code on your phone (or open `/remote/{RoomCode}`) to search and queue songs.

### Build & Test
```bash
dotnet build source/NitkKaraoke.slnx
dotnet test source/NitkKaraoke.slnx
```

---

## Documentation
- **[Documentation Hub](docs/README.md)**
- **[User & Host Manual](docs/manual/USER_MANUAL.md)**
- **[Design System ("Midnight Neon Stage")](docs/design/DESIGN_SYSTEM.md)**
- **[Implementation Plan (Completed & Archived)](docs/plans/IMPLEMENTATION_PLAN.md)**
- **[Google & YouTube API Setup](docs/guides/GOOGLE_YOUTUBE_SETUP.md)**
- **[Docker Deployment Guide](docs/guides/DOCKER_DEPLOYMENT.md)**
