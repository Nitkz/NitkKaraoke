# NitkKaraoke Documentation Hub

Welcome to the documentation for **NitkKaraoke** (`source/NitkKaraoke.slnx`).

## Folder Structure

### 1. Task Plans & Archived Roadmap (`docs/plans/`)
- [IMPLEMENTATION_PLAN.md](./plans/IMPLEMENTATION_PLAN.md) — Master roadmap status (Phases 1–4 completed & archived)
- [WAVE1_CORE_UX.md](./plans/archive/WAVE1_CORE_UX.md) — `2A`–`2D`: Player controls, curated playlists, Home wizard, PWA & Wake Lock / Rest mode
- [WAVE2_QUEUE_SEARCH_TV.md](./plans/archive/WAVE2_QUEUE_SEARCH_TV.md) — `3A`–`3D`: Queue/Undo/Host PIN, Room Library, Library-First Search, `/tv` 6-digit pairing
- [WAVE3_PARTY_SOCIAL.md](./plans/archive/WAVE3_PARTY_SOCIAL.md) — `4A`–`4D`: Live side-rail stickers, DJ Soundboard SFX, Festive Countdown, Thai/English i18n
- [WAVE4_PRODUCTION.md](./plans/archive/WAVE4_PRODUCTION.md) — `5A`–`5C`: Optional Google Sign-In/DB/Feedback/`/privacy`, `xUnit` + load tests, Docker/Caddy/Redis

### 2. User & Host Manual (`docs/manual/`)
- [USER_MANUAL.md](./manual/USER_MANUAL.md) — Complete user & host guide with wireframes, shortcuts, permissions, and troubleshooting
- `docs/manual/assets/` — Vector SVG feature wireframes (`manual-tv-pairing.svg`, `manual-search-queue.svg`, `manual-host-pin-library.svg`, `manual-party-controls.svg`)

### 3. Theme & Visual Design (`docs/design/`)
- [DESIGN_SYSTEM.md](./design/DESIGN_SYSTEM.md) — "Midnight Neon Stage" color tokens, MudBlazor `PaletteDark`, Thai/Latin typography, and TV layout rules
- `docs/design/mockups/` — High-res page mockups (`ref-home.jpg`, `ref-screen.jpg`, `ref-remote.jpg`)

### 4. Setup & Operations Guides (`docs/guides/`)
- [GOOGLE_YOUTUBE_SETUP.md](./guides/GOOGLE_YOUTUBE_SETUP.md) — YouTube Data API v3 multi-key rotation, 2-tier search caching, fallback search, and optional Google Sign-In setup
- [DOCKER_DEPLOYMENT.md](./guides/DOCKER_DEPLOYMENT.md) — Build and push ready-to-run Linux container images via `.NET` SDK (`dotnet publish /t:PublishContainer`) and deploy on Ubuntu
