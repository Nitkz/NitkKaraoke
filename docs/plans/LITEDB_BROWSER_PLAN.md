# Plan: Browsing & Inspecting LiteDB Data

## 1. Current LiteDB Databases in `App_Data/`

NitkKaraoke stores local persistence in two LiteDB (`v5.0.21`) files under `source/NitkKaraoke/App_Data/`:

| File | Owner Service | Collections | Purpose |
| :--- | :--- | :--- | :--- |
| `search-cache.db` | `PersistentSearchCache` | `search_entries`, `popular_queries`, `blocked_videos` | L2 YouTube search response cache (24–72h TTL), autocomplete/trending counts, and blocked video IDs (7d TTL). |
| `feedback.db` | `OptionalPersistenceService` | `feedbacks` | Fallback storage for user feedback when SQLite (`KaraokeDbContext`) is not configured. |

> **Important Concurrency Note:** Both services open their `.db` files with `ConnectionType.Direct` as singletons. While `NitkKaraoke` is running, the OS holds an exclusive file lock on `search-cache.db` and `feedback.db`, so external tools cannot open the live files directly without stopping the server or copying the `.db` file first.

---

## 2. Approaches to Browse LiteDB Data

### Option A: External GUI / CLI (Zero Code Changes, Offline)
Best for quick ad-hoc inspection on a developer machine:
1. **LiteDB Studio** (Windows desktop GUI):
   - Stop `NitkKaraoke` (or copy `App_Data/*.db` to a temp file).
   - Open `search-cache.db` or `feedback.db` in LiteDB Studio.
   - Run queries such as:
     ```sql
     SELECT $ FROM popular_queries ORDER BY Count DESC LIMIT 20
     SELECT _id, ExpiresAtUtc, Response.Query, Response.Provider FROM search_entries
     SELECT $ FROM blocked_videos
     SELECT $ FROM feedbacks ORDER BY CreatedAtUtc DESC
     ```
2. **LiteDB.Shell** (CLI):
   - `dotnet tool` / standalone shell to query or export collections to JSON.

---

### Option B: Built-in Live DB Browser (`/admin/db`, Recommended for Ongoing Ops)
Best when you want to inspect or clean up data **while the app is running** without file-lock conflicts, because queries go through the already-open singleton `LiteDatabase` instances.

#### Step 1: Add Read/Maintenance Methods to Services
- **`PersistentSearchCache`**:
  - `GetCollectionStats()` → returns counts for `search_entries`, `popular_queries`, `blocked_videos` (plus expired count).
  - `BrowseSearchEntries(int skip, int limit, string? filter)` → returns lightweight metadata (`Id`, `Query`, `Mode`, `Provider`, `ItemCount`, `ExpiresAtUtc`).
  - `BrowsePopularQueries(int skip, int limit)` → returns `PopularQueryDocument` sorted by `Count DESC`.
  - `BrowseBlockedVideos(int skip, int limit)` → returns `BlockedVideoDocument` sorted by `ExpiresAtUtc DESC`.
  - `UnblockVideo(string videoId)` / `PurgeExpiredAsync()` → safe cleanup actions.
- **`OptionalPersistenceService`**:
  - `BrowseFeedbacksAsync(int skip, int limit, CancellationToken ct)` → reads from `KaraokeDbContext` if configured, otherwise from `feedback.db` (`feedbacks` collection) sorted by `CreatedAtUtc DESC`.
  - `DeleteFeedbackAsync(string id, CancellationToken ct)` → optional cleanup for test entries.

#### Step 2: Add Admin Endpoints (`Endpoints/LiteDbAdminEndpoints.cs`)
Register under `/api/admin/litedb`:
- `GET /api/admin/litedb/stats` — database file sizes + document counts per collection.
- `GET /api/admin/litedb/search-entries?skip=0&limit=50&q=`
- `GET /api/admin/litedb/popular-queries?skip=0&limit=50`
- `GET /api/admin/litedb/blocked-videos?skip=0&limit=50`
- `GET /api/admin/litedb/feedbacks?skip=0&limit=50`
- `POST /api/admin/litedb/search-entries/purge-expired`
- `DELETE /api/admin/litedb/blocked-videos/{videoId}`

#### Step 3: Guard Access (Security)
Because `feedbacks` may contain `UserEmail` and `search-cache.db` should not be tampered with by guests on the LAN:
- Gate `/api/admin/litedb/*` and `/admin/db` behind **either**:
  1. `app.Environment.IsDevelopment()` **and** loopback IP check (`HttpContext.Connection.RemoteIpAddress` is `127.0.0.1` / `::1`), **or**
  2. An explicit `Admin:Key` header/query check (`X-Admin-Key`) configured in `appsettings` / environment variables.

#### Step 4: Add Blazor Admin Viewer (`NitkKaraoke.Client/Pages/AdminDb.razor`)
- Route: `@page "/admin/db"`
- UI using MudBlazor (`MudTabs` + `MudTable`):
  - **Overview bar**: File sizes of `search-cache.db` & `feedback.db`, document counts, and **Purge Expired** button.
  - **Tab 1 — Search Cache (`search_entries`)**: Searchable table of cached queries, provider (`youtube` / `innertube`), item count, and TTL remaining.
  - **Tab 2 — Popular Queries (`popular_queries`)**: Ranked table of top searches & counts.
  - **Tab 3 — Blocked Videos (`blocked_videos`)**: Table of blocked video IDs, expiration, and **Unblock** button.
  - **Tab 4 — Feedback (`feedbacks`)**: Table of category, message, room code, user email, and timestamp.

---

## 3. Verification Plan
1. Unit tests in `NitkKaraoke.Tests` for pagination, filtering, and purge/unblock methods on `PersistentSearchCache` and `OptionalPersistenceService`.
2. Endpoint authorization test verifying non-local / unauthorized requests to `/api/admin/litedb/*` return `401`/`403` when an admin key is required or outside Development loopback.
3. Manual check of `/admin/db` in the browser showing live counts and paginated rows.
