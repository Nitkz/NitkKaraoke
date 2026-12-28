# NitkKaraoke — Master Implementation Plan (Completed & Archived)

All four implementation waves and post-wave fixes have been completed and verified. The detailed wave specification documents are archived under [`docs/plans/archive/`](./archive/).

## Completed Milestones

| Phase / Wave | Spec Document | Status | Summary |
| :--- | :--- | :--- | :--- |
| **Phase 1 (Baseline)** | — | Completed | Solution (`source/NitkKaraoke.slnx`, `.NET 10`, Blazor `InteractiveWebAssembly`, SignalR, MudBlazor, QRCoder), room creation/join, YouTube IFrame playback, `HostKey` reclaim, rate limiting, compression, `/health` |
| **Wave 1** | [WAVE1_CORE_UX.md](./archive/WAVE1_CORE_UX.md) | Completed & Archived | Full transport controls (seek, restart, fade-out stop, tempo, intro/outro skip), error recovery & auto-skip, curated playlists (`playlists.json`), Home vibe wizard, PWA & Wake Lock / Rest mode |
| **Wave 2** | [WAVE2_QUEUE_SEARCH_TV.md](./archive/WAVE2_QUEUE_SEARCH_TV.md) | Completed & Archived | Queue shuffle/Play Now/Undo, 4-digit Host PIN unlock, Room Library/Stats, Library-First + quota-safe YouTube search (`Karaoke` / `All` / `Listen`), `/tv` 6-digit pairing |
| **Wave 3** | [WAVE3_PARTY_SOCIAL.md](./archive/WAVE3_PARTY_SOCIAL.md) | Completed & Archived | Live side-rail stickers (`ReactionRail`), DJ Soundboard SFX (`SfxPad`), Festive/Countdown overlay, Thai/English (`TH / EN`) i18n (`LanguageService`) |
| **Wave 4** | [WAVE4_PRODUCTION.md](./archive/WAVE4_PRODUCTION.md) | Completed & Archived | Optional SQLite/Google Sign-In/Feedback/`/privacy`, `xUnit` + SignalR load tests, Docker/Caddy/Cloudflare & Redis backplane support |
| **Post-Wave Fixes** | — | Completed | Fixed hidden YouTube player (`yt-player-host` Blazor wrapper), added Screen sidebar search & `/api/yt/blocked/{videoId}` filtering, embedded `Strings.*.json` i18n resources + Screen/Search TH/EN keys, replaced placeholder Thai Hits & Luk Thung YouTube IDs in `playlists.json`, ignored `App_Data/` |

---

## Reference Docs
- [DESIGN_SYSTEM.md](../design/DESIGN_SYSTEM.md) — "Midnight Neon Stage" palette, typography, and layout rules
- [GOOGLE_YOUTUBE_SETUP.md](../guides/GOOGLE_YOUTUBE_SETUP.md) — YouTube API key rotation, 2-tier search cache, and optional Google OAuth setup
- [USER_MANUAL.md](../manual/USER_MANUAL.md) — Complete user & host guide
