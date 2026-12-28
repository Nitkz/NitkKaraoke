# Wave 3 — Party Effects, Festive Mode & Localization (4 Parallel Agents)

**Prerequisite:** Wave 2 merged and `dotnet build source\NitkKaraoke.slnx` succeeds.

---

## Task 4A: Live Animated Stickers / Reactions Side Rail
- **Agent Role:** `Realtime Reactions Engineer`
- **Owned Files:**
  - `source/NitkKaraoke.Client/Components/ReactionBar.razor` (new)
  - `source/NitkKaraoke.Client/Components/ReactionRail.razor` (new)
  - `source/NitkKaraoke/wwwroot/css/reactions.css` (new)
  - `source/NitkKaraoke/Hubs/KaraokeHub.cs` (add `SendReaction(roomCode, stickerKey, senderName)`)
- **Scope:**
  1. Build a mobile sticker pad (`heart`, `like`, `wow`, `flower`, `cheers`, `clap`, `laugh`) that supports rapid tapping with per-connection flood throttling.
  2. Render animated SVG stickers (`float`, `pop`, `rain`, `clink`, `burst`) with sender name inside a **non-overlapping side rail** next to the YouTube video on `Screen.razor` so lyrics are never obstructed.
  3. Respect `prefers-reduced-motion` and `body.rest`.
- **Done Criteria:** Tapping stickers on any mobile remote animates them live in the TV side rail without covering the video player.

---

## Task 4B: DJ Soundboard SFX (Web Audio API)
- **Agent Role:** `Audio & SFX Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/wwwroot/js/sfx-engine.js` (new)
  - `source/NitkKaraoke/wwwroot/sfx/` (royalty-free / synthesized or CC0 `.mp3` clips + manifest)
  - `source/NitkKaraoke.Client/Components/SfxPad.razor` (new)
  - `source/NitkKaraoke/Hubs/KaraokeHub.cs` (add `TriggerSfx` & `StopAllSfx`)
- **Scope:**
  1. Preload audio buffers via Web Audio API so rapid taps overlap cleanly without clipping; support smooth fade-in on long sounds (applause, airhorn) and instant attack on punchy sounds (rimshot, boom, ding).
  2. Add **SFX Master Volume (0–150%)** independent of YouTube music volume, plus **Stop All SFX**.
  3. Support per-sound customization (volume, label, icon) and optional **auto-trigger milestones** (song start / finale / song end) stored in room settings.
- **Done Criteria:** Triggering an SFX from mobile plays with low latency on the TV screen and shows a brief sound badge in the side rail.

---

## Task 4C: Seasonal / Festive Countdown Theme
- **Agent Role:** `Festive Theme Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/wwwroot/site.json` (new)
  - `source/NitkKaraoke/wwwroot/js/festive-fx.js` (new)
  - `source/NitkKaraoke.Client/Components/FestiveOverlay.razor` (new)
- **Scope:**
  1. Drive seasonal mode from `site.json` (`enabled`, target year, wishes, blessings, sound trigger) so it can be toggled without rebuilding.
  2. Render an optional fireworks canvas, scrolling wishes ticker above the video (never overlapping lyrics), and a 30-second midnight countdown synced to UTC+7 (with `?ny=countdown` preview query param for testing).
  3. Automatically pause canvas rendering when `body.rest` is active or `prefers-reduced-motion` is set.
- **Done Criteria:** `?ny=countdown` runs the 30-second countdown, fireworks, and wishes cleanly; setting `enabled: false` disables it completely.

---

## Task 4D: Thai / English Localization (`TH / EN`)
- **Agent Role:** `Localization Engineer`
- **Owned Files:**
  - `source/NitkKaraoke.Client/Services/LanguageService.cs` (new)
  - `source/NitkKaraoke.Client/Resources/Strings.th.json` (new)
  - `source/NitkKaraoke.Client/Resources/Strings.en.json` (new)
  - `source/NitkKaraoke.Client/Layout/MainLayout.razor`
  - `source/NitkKaraoke.Client/Pages/*.razor` (string key binding)
- **Scope:**
  1. Implement `LanguageService` with Thai (`th`) default and instant `EN` / `TH` toggle in `MainLayout.razor`, persisted in `localStorage`.
  2. Externalize UI copy across `Home`, `Screen`, `Remote`, `TvPair`, dialogs, and error messages.
- **Done Criteria:** Toggling `TH / EN` updates all visible UI text immediately and persists across page reloads.
