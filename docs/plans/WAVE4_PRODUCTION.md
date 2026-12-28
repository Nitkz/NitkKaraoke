# Wave 4 — Accounts, Feedback, Automated Tests & Production Scaling (3 Parallel Agents)

**Prerequisite:** Wave 3 merged and `dotnet build source\NitkKaraoke.slnx` succeeds.

---

## Task 5A: Optional Persistence, Google Sign-In, Feedback & Legal Pages
- **Agent Role:** `Auth, Persistence & Compliance Engineer`
- **Owned Files:**
  - `source/NitkKaraoke/Data/KaraokeDbContext.cs` (new — EF Core SQLite/Postgres)
  - `source/NitkKaraoke/Endpoints/AuthAndFeedbackEndpoints.cs` (new)
  - `source/NitkKaraoke.Client/Components/FeedbackDialog.razor` (new)
  - `source/NitkKaraoke.Client/Pages/Privacy.razor` (new — route `/privacy`)
- **Scope:**
  1. **Optional Google Sign-In:** Verify Google Identity Services ID tokens (`/api/auth/google`, `/api/me`, `/api/auth/logout`) and sync up to 5 saved rooms per user — while keeping guest mode 100% functional without login.
  2. **Feedback & Song Request Modal:** Categorized feedback (`praise`, `bug`, `song`, `idea`, `other`) with `localStorage` draft saving, stored via `POST /api/feedback`, plus optional configurable support/PromptPay QR card driven by `site.json`.
  3. **Privacy & Copyright Page (`/privacy`):** Explain minimal data usage (name/email/avatar if signed in), YouTube IFrame attribution, and copyright/takedown contact info.
- **Done Criteria:** Guest mode works with zero DB config; when enabled, Google login syncs room history and feedback persists to SQLite/Postgres.

---

## Task 5B: Unit, Concurrency & SignalR Load Tests
- **Agent Role:** `QA & Performance Test Engineer`
- **Owned Files:**
  - `source/NitkKaraoke.Tests/NitkKaraoke.Tests.csproj` (new)
  - `source/NitkKaraoke.Tests/RoomManagerTests.cs` (new)
  - `source/NitkKaraoke.Tests/YouTubeUrlParserTests.cs` (new)
  - `source/NitkKaraoke.Tests/SignalRLoadTests.cs` (new)
  - `source/NitkKaraoke.slnx` (add test project)
- **Scope:**
  1. `xUnit` unit tests for `InMemoryRoomManager` (parallel `EnqueueSong`, `PlayNext`, `PlayNow`, `Undo`, `Shuffle`, 4-digit PIN unlock & revocation, 100-song cap, `CleanupExpiredRooms`).
  2. Unit tests for `YouTubeUrlParser` (`watch?v=`, `youtu.be/`, `shorts/`, `live/`, invalid inputs) and `YouTubeMetaService` caching.
  3. `WebApplicationFactory` integration + burst load test simulating 50+ concurrent rooms and 200+ SignalR remotes queuing songs simultaneously.
- **Done Criteria:** `dotnet test source\NitkKaraoke.slnx` passes 100% with no race conditions or deadlocks.

---

## Task 5C: Docker, Caddy/Cloudflare Hardening & Optional Redis Scaling
- **Agent Role:** `DevOps & High-Traffic Engineer`
- **Owned Files:**
  - `Dockerfile` (new)
  - `docker-compose.yml` (new)
  - `Caddyfile` (new)
  - `source/NitkKaraoke/Program.cs` (forwarded headers, CSP header, SignalR hub filter rate limiting, optional Redis backplane config)
- **Scope:**
  1. Multi-stage `.NET 10` `Dockerfile` (non-root user, `ASPNETCORE_URLS=http://+:8080`, healthcheck on `/health`).
  2. `docker-compose.yml` + `Caddyfile` for automatic HTTPS (`wss://`) and Cloudflare `X-Forwarded-For` / `X-Forwarded-Proto` via `UseForwardedHeaders`.
  3. Add a SignalR `IHubFilter` for per-connection method rate limiting (`EnqueueSong`, `SendReaction`, `TriggerSfx`) and strict `Content-Security-Policy` headers matching YouTube, Google Fonts, and optional Google Sign-In.
  4. Support optional `Redis:ConnectionString` to enable `AddStackExchangeRedis` SignalR backplane if scaling beyond a single node.
- **Done Criteria:** `docker compose up --build` starts cleanly, `/health` returns `200`, and SignalR WebSockets work over TLS behind Caddy/Cloudflare.
