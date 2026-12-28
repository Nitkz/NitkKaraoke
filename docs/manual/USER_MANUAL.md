# Nitk Karaoke — User & Host Manual

Welcome to **Nitk Karaoke** — a free, real-time YouTube karaoke room web application built for living room TVs, parties, and mobile remotes. No app installation or account sign-up is required.

---

## Table of Contents
1. [Quick Start (3 Steps)](#1-quick-start-3-steps)
2. [Home Page & Room Setup](#2-home-page--room-setup)
3. [TV / PC Karaoke Screen](#3-tv--pc-karaoke-screen)
4. [Mobile Remote Control](#4-mobile-remote-control)
5. [Smart TV 6-Digit Pairing (`/tv`)](#5-smart-tv-6-digit-pairing-tv)
6. [Song Search, Curated Playlists & Queue Management](#6-song-search-curated-playlists--queue-management)
7. [Host PIN Permissions & Room Library](#7-host-pin-permissions--room-library)
8. [Playback Controls, Shortcuts & Party FX](#8-playback-controls-shortcuts--party-fx)
9. [Power Saving, Privacy & Troubleshooting](#9-power-saving-privacy--troubleshooting)

---

## 1. Quick Start (3 Steps)

```mermaid
flowchart LR
    A["1. Open Room on TV / PC"] --> B["2. Friends Scan QR on Phone"]
    B --> C["3. Search & Queue Songs Together"]
    C --> D["4. Sing! Auto-Advances Queue"]
```

1. **Open a Room on TV / PC:** Visit the home page and click **Create Karaoke Room** (or open `/tv` on a Smart TV to pair from your phone).
2. **Scan the QR Code:** Guests scan the QR code on the right rail of the TV screen (or enter the 6-character room code on `/`).
3. **Queue & Sing:** Everyone searches songs, picks from curated playlists, or pastes YouTube links from their phones. Songs play automatically back-to-back on the TV.

---

## 2. Home Page & Room Setup

**Route:** `/`

![Home Page & Room Setup](../design/mockups/ref-home.jpg)

```text
+-------------------------------------------------------------------+
| [Mic] Nitk Karaoke              [TH|EN]   [TV Mode]   [Sign In]   |
+-------------------------------------------------------------------+
|                    (Glowing Mic Emblem)                           |
|                        Nitk Karaoke                               |
|        Open on TV • Scan QR • Queue YouTube Songs Together        |
|                                                                   |
|  +---------------------------+   +-----------------------------+  |
|  |  1. OPEN TV / PC SCREEN   |   |  2. JOIN FROM PHONE         |  |
|  |  [1.Genre] [2.PIN] [3.Go] |   |  Room Code: [ K7M9P2      ] |  |
|  |  [Thai Hits][Rock][Pop]   |   |  PIN (opt): [ ____        ] |  |
|  |  Optional PIN: [ ____ ]   |   |                             |  |
|  |  [ Create Karaoke Room ]  |   |  [   Join Room Remote    ]  |  |
|  +---------------------------+   +-----------------------------+  |
|                                                                   |
|  YOUR RECENT ROOMS (Up to 5 saved locally or via Google Sign-In)  |
|  [ K7M9P2 | Screen | Remote ]  [ B4N8X1 | Screen | Remote ]       |
+-------------------------------------------------------------------+
```

### Features on Home
- **1-Click Room Creation:** Skip the genre wizard anytime and launch a fresh room immediately.
- **3-Step Taste Profile Wizard:** Optionally choose your favorite genres/moods so playlists are sorted for your group.
- **Optional 4-Digit Host PIN:** Protect queue reordering, Play Next, Shuffle, and Clear Queue while still letting guests add songs freely.
- **Recent Rooms:** Up to 5 recent rooms are remembered automatically in your browser (or synced across devices if you sign in with Google).

---

## 3. TV / PC Karaoke Screen

**Route:** `/screen/{RoomCode}`

![TV / PC Karaoke Screen](../design/mockups/ref-screen.jpg)

```text
+------------------------------------------------------------------------+
| [Mic] K7M9P2 | LIVE: Bohemian Rhapsody | UP NEXT: Shape of You | 21:45 |
+-------------------------------------------------+----------------------+
|                                                 |  +----------------+  |
|                                                 |  |  [ QR CODE ]   |  |
|            16:9 YouTube Karaoke Player          |  |  ROOM K7M9P2   |  |
|           (100% Unobstructed Lyrics Area)       |  +----------------+  |
|                                                 |  Floating Stickers   |
|                                                 |  (Heart, Cheers...)  |
|                                                 |  ------------------  |
|                                                 |  UP NEXT (4)         |
|                                                 |  1. Shape of You     |
|                                                 |  2. Counting Stars   |
+-------------------------------------------------+----------------------+
| =====o------------------------------------------  02:14 / 05:55        |
| [Play/Pause] [Fade Stop] [Restart] [Next]  Vol [===o] Tempo [-100%+] [F]|
+------------------------------------------------------------------------+
```

### Screen Highlights
- **Unobstructed Video Stage:** Lyrics at the bottom of YouTube videos are never covered by popups, stickers, or QR overlays.
- **Collapsible Sidebar & Corner QR:** Toggle the right sidebar anytime; when collapsed, a compact corner QR badge stays available for late-arriving guests.
- **Auto-Reclaim on Refresh:** Your `HostKey` is stored locally, so refreshing the TV browser reconnects to the same room without losing the queue.
- **Up Next Banner:** Appears 12 seconds before a song ends so the next singer can grab the mic.

---

## 4. Mobile Remote Control

**Route:** `/remote/{RoomCode}`

![Mobile Remote Control](../design/mockups/ref-remote.jpg)

```text
+--------------------------------------+
| Nitk Karaoke  K7M9P2  (o) Connected  |
+--------------------------------------+
| [O] Bohemian Rhapsody    [V-][M][V+] |
|     by Mint              [||][>>][S] |
+--------------------------------------+
| Search | Playlists | Remote | Queue  |
+--------------------------------------+
| LIVE STICKERS (Tap to cheer on TV!)  |
| [Heart][Cheers][Clap][Flower][Wow]   |
+--------------------------------------+
| DJ SOUND EFFECTS   SFX Vol [====o]   |
| [Applause]  [Airhorn]   [Rimshot]    |
| [Laugh]     [Drumroll]  [Stop All]   |
+--------------------------------------+
| [ Paste YouTube URL or Video ID... ] |
| [  + Add to Queue  ] [  Play Next  ] |
+--------------------------------------+
```

### Remote Highlights
- **Auto-Reconnect:** If your phone screen locks or Wi-Fi drops briefly, the status pill switches to `Reconnecting` and automatically rejoins the room once online.
- **Display Name Memory:** Enter your nickname once; every song and sticker you send is tagged with your name.
- **Zero-Quota Direct URLs:** Paste any `youtube.com/watch?v=...`, `youtu.be/...`, `shorts/...`, or 11-character video ID — the server auto-resolves the song title instantly.

---

## 5. Smart TV 6-Digit Pairing (`/tv`)

**Route:** `/tv`

![Smart TV 6-Digit Pairing Flow](./assets/manual-tv-pairing.svg)

### How to Cast a Room to a Smart TV
1. Open the Smart TV's built-in browser and navigate to **`https://your-domain/tv`**.
2. A large **6-digit pairing code** (e.g., `482 915`) appears on the TV screen.
3. On your phone or laptop inside your karaoke room, tap **Send to TV**, enter the 6-digit code, and tap **Send to TV**.
4. The TV immediately opens `/screen/{RoomCode}` in full karaoke screen mode.
5. Tap **Switch This Phone to Remote** on your phone so audio only plays through the TV.

*No browser on your TV?* The **Send to TV** dialog also includes quick guides for **Apple AirPlay**, **Android Smart View / Cast**, and **Chrome / Windows Cast (Win + K)**.

---

## 6. Song Search, Curated Playlists & Queue Management

![Song Search, Curated Playlists & Smart Queue](./assets/manual-search-queue.svg)

### Library-First Search (Fast & Quota-Safe)
- **3 Search Modes:**
  - **Karaoke:** Prioritizes instrumental / karaoke versions.
  - **All Videos:** Searches all YouTube videos.
  - **Listen:** Finds original tracks with vocals for background music.
- **Library-First Flow:** Searches match the built-in curated catalog instantaneously (0 YouTube delay). If you don't see your track, tap **Search more on YouTube** to query live YouTube results. Blocked/non-embeddable videos are automatically filtered out.
- **Curated Playlists:** Browse categories (`Thai Hits`, `Luk Thung`, `90s/2000s`, `Rock`, `Pop`, `Acoustic`, `K-Pop/Inter`) and use **Add All to Queue** or **Shuffle 10** to fill the queue in one tap.

### Queue Controls
- **Play Next:** Inserts a song directly at position #1.
- **Play Now:** Immediately switches to that song (Host only when locked).
- **Shuffle Mode:** Picks the next song randomly while still honoring pinned **Play Next** songs.
- **Clear Queue & 1-Click Undo:** Accidentally deleted a song, bulk-added a playlist, or cleared the queue? Tap the **Undo** banner to restore it immediately.

---

## 7. Host PIN Permissions & Room Library

![4-Digit Host PIN Lock & Room Library](./assets/manual-host-pin-library.svg)

### 4-Digit Host PIN Lock
Keep big parties organized without locking guests out of the fun:

| Action | Open Room | Host-Locked Room (4-Digit PIN) |
| :--- | :---: | :---: |
| Add song to end of queue | Everyone | Everyone |
| Skip, Volume, Stickers, DJ SFX | Everyone | Everyone |
| **Play Next / Play Now** | Everyone | **Host / PIN Unlocked Only** |
| **Reorder, Shuffle, Clear Queue** | Everyone | **Host / PIN Unlocked Only** |

- **Unlock on a Phone:** Tap the lock icon and enter the room's 4-digit PIN.
- **Revoke Access:** Changing the 4-digit PIN immediately revokes previously unlocked phones.

### Room Library (`Favorites` / `History` / `Stats`)
- **Favorites:** Star songs you want to sing again later in the night.
- **History:** See every song played in the room along with repeat counts (`Played 3x`).
- **Party Stats:** View total songs played, top singers leaderboard, top genres, and most repeated tracks.

---

## 8. Playback Controls, Shortcuts & Party FX

![TV Playback Controls, Error Recovery & Party FX](./assets/manual-party-controls.svg)

### Keyboard Shortcuts (TV / PC Screen)
| Key | Action |
| :---: | :--- |
| `Space` | Play / Pause |
| `S` | **Fade-Out Stop** (smoothly fades volume to 0 over ~1.5s) |
| `R` | Restart current song from `0:00` |
| `N` | Skip to next song |
| `[` / `]` | Tempo slower / faster (reset to `100%` by clicking the value) |
| `M` | Mute / Unmute |
| `F` | Toggle Fullscreen |

### Smart Recovery Overlays
- **Autoplay Gate:** If a browser blocks unmuted video on the first song, a single large **Tap to Start** button appears to unlock audio for the rest of the session.
- **Unplayable Video Auto-Skip:** If a YouTube uploader disables embedding or deletes a video, an error card appears with a direct YouTube link and automatically skips to the next queued song after 5 seconds.
- **Skip Intro / Outro:** Skips dead silence at track boundaries with a 1-click **Start from beginning** undo button in the top ticker.

### Live Stickers, DJ SFX & Festive Countdown
- **Live Stickers:** Guests tap `Heart`, `Cheers`, `Clap`, `Flower`, `Wow`, or `Laugh` on their phones to float animations up the TV side rail with their name.
- **DJ Soundboard SFX:** Trigger overlapping sound effects (`Applause`, `Airhorn`, `Rimshot`, `Laugh`, `Drumroll`) with an independent **SFX Master Volume (0–150%)**, **Stop All**, and optional auto-trigger at the end of each song.
- **Festive / New Year Mode:** When enabled in `site.json`, shows fireworks, scrolling blessings above the video, and a 30-second midnight countdown synced to UTC+7 (preview anytime with `?ny=countdown`).

---

## 9. Power Saving, Privacy & Troubleshooting

### Wake Lock & Rest Mode
- While singing, the TV screen stays awake automatically (`Wake Lock`).
- After **3 minutes idle** (or switching tabs), **Rest Mode** pauses animations and background polling.
- After **30 minutes idle**, **Deep Rest** slows heartbeats and releases the wake lock until anyone queues a song or interacts with the page.

### Privacy & Accounts
- Guest mode stores only lightweight preferences (`DisplayName`, `HostKey`, `RecentRooms`, `Language`) in your browser's `localStorage`.
- Optional **Google Sign-In** uses only your name, email, and profile picture to sync your recent rooms. See `/privacy` for details and copyright/takedown info.

### Quick Troubleshooting
- **No sound on TV first song?** Click the **Tap to Start** Autoplay Gate overlay once.
- **Phone won't sync?** Check the top status pill (`Connected` vs. `Reconnecting`) and refresh if your Wi-Fi switched networks.
- **QR code won't scan in a dark room?** Increase TV brightness slightly or type the 6-character Room Code on the home page.
- **Video says unavailable?** Wait 5 seconds for auto-skip, then try another karaoke upload from the search results.
