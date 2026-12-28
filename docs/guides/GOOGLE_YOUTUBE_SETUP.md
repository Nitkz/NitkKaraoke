# Google & YouTube API Configuration Guide

`NitkKaraoke` is designed **guest-first and zero-config**: playback (YouTube IFrame API), URL title lookup (`/api/yt/meta` via oEmbed), curated playlists, QR codes, and SignalR room sync all work with **zero API keys**.

Configure the optional keys below when enabling **official YouTube Data API v3 Search** (Wave 2 — `Task 3C`) and **Google Sign-In** (Wave 4 — `Task 5A`).

---

## 1. Configuration Schema (`appsettings.json` & Environment Variables)

```json
{
  "YouTube": {
    "ApiKeys": [
      ""
    ],
    "DailyQuotaLimitPerKey": 9500,
    "SearchCacheHours": 24,
    "EnableFallbackSearch": true
  },
  "GoogleAuth": {
    "ClientId": ""
  }
}
```

For production (Docker / VPS / systemd), never commit secrets — set environment variables instead:

```bash
YouTube__ApiKeys__0="AIzaSy...key1"
YouTube__ApiKeys__1="AIzaSy...key2"
YouTube__EnableFallbackSearch="true"
GoogleAuth__ClientId="1234567890-xxxx.apps.googleusercontent.com"
```

---

## 2. YouTube Data API v3 Setup & High-Traffic Quota Strategy

### Creating Keys in Google Cloud Console
1. Open [Google Cloud Console](https://console.cloud.google.com/) and create/select a project.
2. Go to **APIs & Services → Library** and enable **YouTube Data API v3**.
3. Go to **APIs & Services → Credentials → Create Credentials → API key**.
4. Under **API restrictions**, restrict the key to **YouTube Data API v3** only (and optionally restrict to your server's IP address).

### Why Caching + Fallback Matters
- Default YouTube Data API v3 quota is **10,000 units/day** per project.
- Each `search.list` call costs **100 units** (~100 uncached searches/day per key).
- To survive peak holiday/New Year traffic without breaking search, `Task 3C` uses a 4-layer strategy:
  1. **Curated Playlists (`playlists.json`) & Direct URL Paste:** 0 quota.
  2. **2-Tier Persistent Cache (`IMemoryCache` + SQLite/Redis, 24–72h TTL):** Popular karaoke queries (e.g., Thai hits) are resolved once and served to thousands of rooms at 0 quota.
  3. **Multi-Key Rotation (`YouTube:ApiKeys`):** Automatically rotates to the next key when a key returns `403 quotaExceeded` or hits `DailyQuotaLimitPerKey`.
  4. **Quota-Free Fallback (`EnableFallbackSearch`):** Falls back to `YoutubeExplode` / Innertube search (and finally curated catalog filter) if all official keys are exhausted or unset.

---

## 3. Google Sign-In Setup (Optional — Wave 4 `Task 5A`)

1. In Google Cloud Console, go to **APIs & Services → OAuth consent screen**:
   - Choose **External**, set App Name to `Nitk Karaoke`, and request only basic scopes (`openid`, `email`, `profile`).
2. Go to **APIs & Services → Credentials → Create Credentials → OAuth client ID** (**Web application**).
3. Add **Authorized JavaScript origins**:
   - Local development: `http://localhost:5280`
   - Production: `https://your-domain.com`
4. Copy the **Client ID** into `GoogleAuth:ClientId` (exposed safely to the client to render Google's Sign-In button; the server verifies the signed JWT `credential` via `Google.Apis.Auth.GoogleJsonWebSignature.ValidateAsync` with `Audience = [ClientId]`).
5. Ensure your CSP header (`Program.cs` in `Task 5C`) allows:
   - `script-src`: `https://accounts.google.com/gsi/client`
   - `frame-src`: `https://accounts.google.com/gsi/`
   - `connect-src`: `https://accounts.google.com/gsi/`
   - `img-src`: `https://lh3.googleusercontent.com`
