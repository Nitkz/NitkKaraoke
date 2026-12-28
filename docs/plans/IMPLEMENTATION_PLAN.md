# NitkKaraoke — Master Implementation Plan

This is the master index for distributing `NitkKaraoke` development across multiple agents. Detailed specs and non-overlapping file ownership for each wave live in separate documents under `docs/`.

## Current Baseline (Phase 1 — Completed)
- Solution at [NitkKaraoke.slnx](file:///c:/OtherProjects/Longkaraoke/source/NitkKaraoke.slnx) (`.NET 10`, Blazor `InteractiveWebAssembly`, MudBlazor, SignalR, QRCoder).
- Implemented: room creation/join, offline SVG QR, YouTube IFrame playback + auto-advance, `GET /api/yt/meta` (24h oEmbed cache), `Play Next`, remote volume/mute, fullscreen & shortcuts (`Space`, `N`, `F`), 12s "Up Next" banner, `HostKey` reclaim, `DisplayName` persistence, `RoomCleanupService`, rate limiting, compression, and `/health`.

---

## Wave Overview

| Wave | Spec Document | Parallel Tasks | Focus |
| :--- | :--- | :--- | :--- |
| **Wave 1** | [WAVE1_CORE_UX.md](./WAVE1_CORE_UX.md) | `2A`, `2B`, `2C`, `2D` (4 agents) | Full playback controls, error recovery, curated playlists, Home wizard, PWA & Wake Lock / Rest mode |
| **Wave 2** | [WAVE2_QUEUE_SEARCH_TV.md](./WAVE2_QUEUE_SEARCH_TV.md) | `3A`, `3B`, `3C`, `3D` (4 agents) | Shuffle/Play Now/Undo, 4-digit Host PIN unlock, Favorites/History/Stats, Search modes + autocomplete, `/tv` 6-digit pairing |
| **Wave 3** | [WAVE3_PARTY_SOCIAL.md](./WAVE3_PARTY_SOCIAL.md) | `4A`, `4B`, `4C`, `4D` (4 agents) | Live side-rail stickers, DJ Soundboard SFX, Festive/Countdown theme, Thai/English (`TH / EN`) i18n |
| **Wave 4** | [WAVE4_PRODUCTION.md](./WAVE4_PRODUCTION.md) | `5A`, `5B`, `5C` (3 agents) | Optional DB + Google Sign-In + Feedback + `/privacy`, `xUnit` + SignalR load tests, Docker/Caddy/Cloudflare & Redis scaling |

---

## Coordination Rules for Multi-Agent Execution
0. **Follow the Visual Design System:** Every UI task must follow [DESIGN_SYSTEM.md](../design/DESIGN_SYSTEM.md) ("Midnight Neon Stage" palette, `Mitr` / `Bai Jamjuree` / `Kanit` fonts, and the reference mockups in `docs/design/mockups/`).
1. **Run waves sequentially, tasks within a wave in parallel** (e.g., `2A`–`2D` run simultaneously; merge and verify `dotnet build source\NitkKaraoke.slnx` before starting Wave 2).
2. **Respect Owned Files** listed in each task spec; if a shared contract change is needed across tasks in the same wave, land the shared contract first or coordinate via the coordinator.
3. **Never block YouTube lyrics:** Stickers, QR rail, and notifications live in side rails or top/bottom bars rather than covering active video captions.
4. **Protect YouTube API quota & Auth config:** Follow [GOOGLE_YOUTUBE_SETUP.md](../guides/GOOGLE_YOUTUBE_SETUP.md) for 2-tier persistent search caching, multi-key rotation, quota-free fallback search, and optional Google OAuth setup.
