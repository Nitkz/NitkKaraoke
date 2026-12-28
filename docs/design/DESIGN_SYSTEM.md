# NitkKaraoke — Theme & Visual Design System ("Midnight Neon Stage")

This document defines the unified visual theme, color tokens, typography, MudBlazor configuration, and layout guidelines for all `NitkKaraoke` pages (`Home`, `Screen`, `Remote`, `TvPair`).

## 1. Visual Concept
**"Midnight Neon Stage"** — designed for dim living rooms and party environments:
- **Zero-glare deep navy base** (`#0B0E17`) instead of harsh pure black, keeping TV screens comfortable to watch for hours.
- **High-energy stage accents:** Vibrant Rose-Magenta (`#FF3B6B`) for primary actions & live status, Electric Cyan (`#22D3EE`) for room codes, QR highlights & secondary actions, and Stage Amber (`#FBBF24`) for Host PIN, favorites & festive moments.
- **Unobstructed Lyrics Rule:** On `Screen.razor`, the YouTube video player occupies its own clean 16:9 container. Ticker bars, QR codes, live stickers, and SFX badges live in dedicated top/bottom/side rails and never overlap lyrics.

---

## 2. Color Tokens

| Token | Hex | Usage |
| :--- | :--- | :--- |
| `--nk-bg` | `#0B0E17` | Page background (`body`, `PaletteDark.Background`) |
| `--nk-surface` | `#141928` | Cards, panels, dialogs (`PaletteDark.Surface`) |
| `--nk-surface-hover` | `#1C2338` | Hover state for queue rows, catalog items, SFX pads |
| `--nk-appbar` | `#0F1322` | Top app bar & TV ticker (`PaletteDark.AppbarBackground`) |
| `--nk-border` | `rgba(255, 255, 255, 0.08)` | Subtle glass card borders |
| `--nk-primary` | `#FF3B6B` | Primary CTA ("Create Room", "+ Queue", Play/Live tag) |
| `--nk-secondary` | `#22D3EE` | Room code, QR accent, "Play Next", active cyan outline |
| `--nk-amber` | `#FBBF24` | Host Lock PIN, Favorites star, Festive/Countdown highlights |
| `--nk-success` | `#34D399` | Connected SignalR pill, success toasts |
| `--nk-danger` | `#FB7185` | Delete, Clear Queue, Disconnected pill |
| `--nk-text-primary` | `#F8FAFC` | Primary headings & song titles |
| `--nk-text-secondary` | `#94A3B8` | Artist names, singer attribution, helper text |

### MudBlazor `PaletteDark` Configuration (`MainLayout.razor`)
```csharp
private readonly MudTheme _theme = new()
{
    PaletteDark = new PaletteDark
    {
        Primary = "#FF3B6B",
        Secondary = "#22D3EE",
        Tertiary = "#FBBF24",
        Success = "#34D399",
        Warning = "#FBBF24",
        Error = "#FB7185",
        Background = "#0B0E17",
        Surface = "#141928",
        AppbarBackground = "#0F1322",
        DrawerBackground = "#0F1322",
        TextPrimary = "#F8FAFC",
        TextSecondary = "#94A3B8",
        LinesDefault = "rgba(255,255,255,0.08)",
        Divider = "rgba(255,255,255,0.08)"
    },
    LayoutProperties = new LayoutProperties
    {
        DefaultBorderRadius = "12px"
    }
};
```

---

## 3. Typography (Thai + Latin Native)
- **Display & Headings:** `Mitr` (`500`, `600`, `700`) — rounded, warm, legible on TV from 3+ meters.
- **Body & Controls:** `Bai Jamjuree` (`400`, `500`, `600`, `700`) — crisp Thai/Latin readability on mobile and desktop.
- **Timers, Clock & Room Codes:** `Kanit` (`600`, `700`) with `font-variant-numeric: tabular-nums` so countdowns and seek timers never jitter horizontally.

---

## 4. Layout Blueprints & Reference Screenshots
Reference UI mockups are stored in `docs/design/mockups/`:
1. **Home Landing (`Home.razor`):** [ref-home.jpg](./mockups/ref-home.jpg)
   - Subtle ambient top stage glow (`radial-gradient` magenta/cyan at 12% opacity).
   - Two balanced action cards (`Create TV/PC Room` + `Join from Phone`) and a 3–5 card `Recent Rooms` strip below.
2. **TV / Desktop Screen (`Screen.razor`):** [ref-screen.jpg](./mockups/ref-screen.jpg)
   - Top slim ticker: `Brand + Room Code` | `LIVE: Now Playing` | `UP NEXT` | `Elapsed/Remaining + Clock`.
   - Center-left `75%`: Clean 16:9 YouTube player (unobstructed).
   - Right `25%` side rail: High-contrast QR badge (`#FFFFFF` quiet zone) + Live Sticker animation lane + compact `Up Next` queue.
   - Bottom transport dock: Seekbar, Play/Pause, Fade Stop (`S`), Restart (`R`), Next (`N`), Volume, Tempo (`100%`), Cast/TV, Fullscreen (`F`).
3. **Mobile Remote (`Remote.razor`):** [ref-remote.jpg](./mockups/ref-remote.jpg)
   - Sticky top header with Room Code + emerald `Connected` chip + Host Lock chip.
   - Compact `Now Playing` deck with quick transport & volume buttons.
   - 5-tab bar: `Search` | `Playlists` | `Remote` | `Queue` | `Library`.
   - Tactile 44px+ touch targets for Stickers, 2×3 DJ SFX pad, and `+ Queue` / `Play Next` buttons.

---

## 5. Accessibility & TV / Low-Power Rules
- **TV Focus Ring:** Visible `3px solid #22D3EE` focus outline for Smart TV D-pad / keyboard navigation.
- **Reduced Motion & Rest Mode:** When `prefers-reduced-motion: reduce` or `body.rest` is active, pause sticker particles, fireworks canvas, and ambient glow animations.
- **QR Contrast:** Always render SVG QR codes with `#000000` modules on `#FFFFFF` quiet zones inside a rounded white card (`padding: 8px`) so phone cameras scan instantly in dark rooms.
