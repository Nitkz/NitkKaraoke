# Wave 2 — Queue Engine, Permissions, Library, Search & TV Pairing (4 Parallel Agents)

**Prerequisite:** Wave 1 merged and `dotnet build source\NitkKaraoke.slnx` succeeds.

---

## Task 3A: Queue Engine, Shuffle, Play Now, Undo & 4-Digit Host PIN
- **Agent Role:** `Backend Room & Permissions Engineer`
- **Owned Files:**
  - `source/NitkKaraoke.Shared/Enums/KaraokeEnums.cs`
  - `source/NitkKaraoke.Shared/Contracts/IKaraokeHubContracts.cs`
  - `source/NitkKaraoke/Services/IRoomManager.cs`
  - `source/NitkKaraoke/Services/InMemoryRoomManager.cs`
  - `source/NitkKaraoke/Hubs/KaraokeHub.cs`
- **Scope:**
  1. **Queue Actions:** Add `EnqueueBatch` (bulk playlist add), `PlayNow(songId)` (interrupt current song), `ClearQueue`, `ToggleShuffle(bool)` (respecting pinned/PlayNext tracks), and `UndoLastAction` (restores last deleted song, cleared queue, or reverts last bulk add).
  2. **Estimated Wait Time:** Include `DurationSeconds` on `SongItem` and expose total queued duration on `KaraokeRoomInfo`.
  3. **4-Digit Host PIN Unlock Flow:**
     - Match `longkaraoke.com` semantics: guests can always **add to end of queue, skip, adjust volume, and trigger SFX/stickers**.
     - When Host Lock is enabled with a 4-digit PIN, **Play Next, Play Now, Reorder, Shuffle, and Clear Queue** require either the TV Screen host or a remote connection that called `UnlockHost(roomCode, pin)`.
     - Changing/rotating the 4-digit PIN immediately revokes all previously unlocked remote connections.
- **Done Criteria:** All queue mutations and PIN unlock/revocation rules are thread-safe and enforced server-side.

---

## Task 3B: Room Library — Favorites, Play History & Party Stats
- **Agent Role:** `Library & Analytics Engineer`
- **Owned Files:**
  - `source/NitkKaraoke.Shared/Models/LibraryModels.cs` (new)
  - `source/NitkKaraoke/Services/RoomLibraryTracker.cs` (new — composed into `InMemoryRoomManager`)
  - `source/NitkKaraoke.Client/Components/LibraryPanel.razor` (new)
- **Scope:**
  1. **Favorites:** Toggle favorite songs per room (`ToggleFavorite`) with quick re-queue button.
  2. **Play History:** Record every played song with play count (`played N times`) and a confirmed `ClearHistory` action.
  3. **Party Stats:** Track total songs played, top singers leaderboard, top genres, most repeated songs, and active member count.
  4. Render a clean 3-tab MudBlazor `LibraryPanel` (`Favorites` / `History` / `Stats`) embeddable in both `Screen.razor` and `Remote.razor`.
- **Done Criteria:** Playing songs updates History and Stats in real time across connected devices.

---

## Task 3C: Quota-Safe YouTube Search, Modes & Autocomplete
- **Agent Role:** `Search & Caching Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/Services/IYouTubeSearchProvider.cs` (new)
  - `source/NitkKaraoke/Services/YouTubeSearchService.cs` (new)
  - `source/NitkKaraoke/Services/PersistentSearchCache.cs` (new)
  - `source/NitkKaraoke/Program.cs`
  - `source/NitkKaraoke/appsettings.json`
  - `source/NitkKaraoke.Client/Pages/Remote.razor`
  - `source/NitkKaraoke.Client/Services/KaraokeClientService.cs`
- **Scope:**
  1. **3 Search Modes:** `karaoke` (appends karaoke keyword), `all` (all YouTube videos), and `listen` (original audio).
  2. **Library-First + "Search more on YouTube" Flow (Minimizes YouTube Calls & IP Throttling):**
     - **Stage 1 (Local Library First):** Default `GET /api/yt/search?q={query}&mode={mode}` searches the local curated catalog (`playlists.json`) first (0 external requests). If local matches are found, return them immediately with `fromLibrary: true` and show a **"Search more on YouTube"** button (`&more=1`) on the client.
     - **Stage 2 (External YouTube on Demand):** Triggered only when local matches are empty/insufficient or the user explicitly clicks **"Search more on YouTube"** (`&more=1`) or **"Load more"** (`&continuation=...`).
     - **Non-Embeddable Filtering:** Filter out non-embeddable videos when metadata is available and return `hiddenCount` so the UI can note skipped blocked videos.
  3. **High-Traffic Quota Strategy (see [GOOGLE_YOUTUBE_SETUP.md](../guides/GOOGLE_YOUTUBE_SETUP.md)):**
     - **2-Tier Persistent Cache:** Normalized query key (`{mode}:{normalizedQuery}:{page}`) checked in `IMemoryCache` first, then persistent SQLite/disk cache (or Redis if configured) with 24–72h TTL so restarts never re-spend quota.
     - **Multi-Key Pool Rotation (`YouTube:ApiKeys`):** Round-robin across configured YouTube Data API v3 keys; automatically mark a key as exhausted for the UTC day on HTTP `403 quotaExceeded` and rotate to the next key.
     - **Quota-Free Fallback Provider (`YouTube:EnableFallbackSearch`):** Implement pluggable `IYouTubeSearchProvider` (`OfficialApiProvider` -> optional `YoutubeExplode`/Innertube fallback provider with `continuation` support -> curated `playlists.json` search) so search continues working during New Year traffic spikes even when official API quota is exhausted or no API key is configured.
  4. **Endpoints:**
     - `GET /api/yt/search?q={query}&mode={mode}&more={0|1}&continuation={token}` (rate-limited, library-first, cached).
     - `GET /api/suggest?q={query}` for debounced autocomplete suggestions (curated + cached popular queries).
     - `GET /api/top` for trending/popular room searches.
  5. **Remote UI:** Upgrade `Remote.razor` with Search / Playlists / Queue / Remote / Library tabs, mode selector, autocomplete dropdown, **"Search more on YouTube"** / **"Load more"** buttons, playlist filter, ±10s jump, seekbar, tempo, Undo bar, and Host PIN unlock dialog.
- **Done Criteria:** Local catalog queries make 0 YouTube calls; clicking "Search more on YouTube" hits the 2-tier cache first and gracefully rotates/falls back when official API keys are missing or exhausted.

---

## Task 3D: Smart TV 6-Digit Pairing (`/tv`) & Cast Guides
- **Agent Role:** `TV Pairing Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/Services/TvPairingService.cs` (new)
  - `source/NitkKaraoke/Hubs/TvPairingHub.cs` (new)
  - `source/NitkKaraoke.Client/Pages/TvPair.razor` (new — route `/tv`)
  - `source/NitkKaraoke.Client/Components/SendToTvDialog.razor` (new)
- **Scope:**
  1. Opening `/tv` on a Smart TV browser generates a short-lived 6-digit numeric pairing code (10-minute TTL) and waits on `TvPairingHub`.
  2. From a phone or laptop (`SendToTvDialog`), entering the 6-digit code pushes the active `RoomCode` to the TV, which automatically navigates to `/screen/{RoomCode}`.
  3. Offer a 1-click **"Switch this device to Remote"** button after sending to TV, plus concise AirPlay / Android Smart View / Chrome Cast instructions for TVs without browsers.
- **Done Criteria:** Entering the 6-digit code from `/tv` redirects the TV browser into the target karaoke room immediately.
