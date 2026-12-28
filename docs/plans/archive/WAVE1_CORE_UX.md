# Wave 1 — Core Player, Playlists, Home & PWA (4 Parallel Agents)

**Prerequisite:** Phase 1 baseline builds cleanly (`dotnet build source\NitkKaraoke.slnx`).

---

## Task 2A: Advanced Player Controls, Error Recovery & Fade-Stop
- **Agent Role:** `Player & Screen Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/wwwroot/js/youtube-player.js`
  - `source/NitkKaraoke.Client/Pages/Screen.razor`
  - `source/NitkKaraoke.Shared/Contracts/IKaraokeHubContracts.cs` (only playback/seek/tempo hub methods if needed — coordinate with `3A` in Wave 2)
- **Scope:**
  1. **Seekbar, Progress & Live Clock:** Display elapsed time, progress bar, remaining time (`-0:00`), interactive seek slider, and live wall clock in the TV ticker.
  2. **Restart (`R`) & ±10s Jump:** Restart current track from `0:00` (`R` shortcut) and expose `seekRelative(-10 / +10)` and `seekTo(seconds)` in `youtube-player.js`.
  3. **Tempo / Playback Speed:** Slower (`[`), faster (`]`), and reset (`100%`) via YouTube `setPlaybackRate`.
  4. **Smooth Fade-Out Stop (`S`):** Ramp volume to 0 over ~1.5s, pause/stop, and restore prior volume on next play.
  5. **Autoplay Gate:** Detect browser-blocked autoplay on `YT.Player` and display a clickable "Tap to Start" overlay.
  6. **Unplayable Video Error Card & Auto-Skip:** Handle YouTube `onError` (codes `2`, `5`, `100`, `101`, `150`), show an error card with an "Open in YouTube" link, and auto-advance after 5 seconds.
  7. **Auto Skip Intro / Outro:** Optional intro/outro skip hook with a top-bar `"Start from beginning"` undo button.
- **Done Criteria:** All shortcuts (`Space`, `S`, `R`, `N`, `F`, `[`, `]`), seekbar, autoplay gate, and error auto-skip work on `Screen.razor` and build cleanly.

---

## Task 2B: Curated Multi-Genre Catalog & Bulk Actions
- **Agent Role:** `Catalog & Discovery Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/wwwroot/data/playlists.json` (new)
  - `source/NitkKaraoke/Services/CatalogService.cs`
  - `source/NitkKaraoke.Shared/Models/KaraokeModels.cs` (playlist/category DTOs)
- **Scope:**
  1. Create `playlists.json` with curated categories (Thai Hits, Luk Thung, 90s/2000s, Rock, Pop, Acoustic, K-Pop/Inter) including estimated duration per track.
  2. Load and cache `playlists.json` in `CatalogService` and expose `GET /api/catalog` and `GET /api/playlists` with `OutputCache`.
  3. Support batch track payloads so clients can perform **"Add all to queue"** and **"Shuffle 10 songs"** cleanly without hammering SignalR with 50 single-song calls.
- **Done Criteria:** `/api/catalog` and `/api/playlists` serve categorized JSON playlists with zero external API calls.

---

## Task 2C: Home Taste Profile Wizard & Recent Rooms
- **Agent Role:** `Home & Onboarding Engineer`
- **Owned Files:**
  - `source/NitkKaraoke.Client/Pages/Home.razor`
  - `source/NitkKaraoke.Client/Services/TasteProfileService.cs` (new)
- **Scope:**
  1. **Recent Rooms (up to 5):** Persist recently created/joined rooms in `localStorage` (`nitk:recentrooms`) with 1-click **Open Screen**, **Open Remote**, and **Remove** buttons.
  2. **3-Step Taste Profile Wizard:** Optional quick genre/era/mood picker (with a prominent "Skip & Create Room Now" button) saved in `localStorage` to rank/recommend playlists on room creation.
  3. **Quick-Seed Option:** Allow pre-filling a newly created room with a chosen curated playlist.
- **Done Criteria:** Users can create a room in 1 click or via the 3-step wizard, and returning users see up to 5 recent rooms on `/`.

---

## Task 2D: PWA Manifest, Wake Lock & Idle/Rest Mode
- **Agent Role:** `PWA & Performance Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/wwwroot/manifest.webmanifest` (new)
  - `source/NitkKaraoke/wwwroot/js/rest-mode.js` (new)
  - `source/NitkKaraoke/Components/App.razor`
  - `source/NitkKaraoke/wwwroot/app.css`
- **Scope:**
  1. Add `manifest.webmanifest`, `<link rel="manifest">`, `theme-color`, and standalone mobile polish in `app.css`.
  2. Implement **Screen Wake Lock** (`navigator.wakeLock`) while a song is actively playing on TV/PC.
  3. Implement **Rest Mode (`rest-mode.js`)**:
     - **Resting (3 min idle or hidden tab):** Add `body.rest` class to pause CSS animations and non-essential UI polling.
     - **Deep Rest (30 min idle):** Release wake lock and notify Blazor to slow down heartbeat interval.
     - Wake immediately on pointer/key activity or incoming song event.
- **Done Criteria:** App is recognized as an installable PWA, keeps screen awake during playback, and enters `rest` / `rest-deep` when idle.
