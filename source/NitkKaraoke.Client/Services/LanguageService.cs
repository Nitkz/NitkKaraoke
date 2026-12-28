using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Microsoft.JSInterop;

namespace NitkKaraoke.Client.Services;

/// <summary>
/// Provides Thai ("th", default) and English ("en") localization with SSR-safe localStorage persistence.
/// </summary>
public sealed class LanguageService
{
    public const string StorageKey = "nitk:lang";
    public const string DefaultLanguage = "th";

    private static readonly Dictionary<string, string> ThaiStrings = LoadStrings("th", BuildThaiFallback());
    private static readonly Dictionary<string, string> EnglishStrings = LoadStrings("en", BuildEnglishFallback());

    private readonly IJSRuntime _js;
    private bool _initialized;

    public LanguageService(IJSRuntime js)
    {
        _js = js;
    }

    public string CurrentLanguage { get; private set; } = DefaultLanguage;

    public bool IsThai => string.Equals(CurrentLanguage, "th", StringComparison.OrdinalIgnoreCase);

    public event Action? OnLanguageChanged;

    /// <summary>
    /// Reads the persisted language from localStorage. Must be called from OnAfterRenderAsync (SSR-safe).
    /// </summary>
    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;

        try
        {
            var stored = await _js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            if (!string.IsNullOrWhiteSpace(stored))
            {
                var normalized = NormalizeLanguage(stored);
                if (!string.Equals(normalized, CurrentLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    CurrentLanguage = normalized;
                    OnLanguageChanged?.Invoke();
                }
            }
        }
        catch
        {
            // Ignore JS interop errors during SSR prerender or restricted storage
        }
    }

    public string T(string key, params object[] args)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        var primary = IsThai ? ThaiStrings : EnglishStrings;
        var secondary = IsThai ? EnglishStrings : ThaiStrings;

        if (!primary.TryGetValue(key, out var template) &&
            !secondary.TryGetValue(key, out template))
        {
            return key;
        }

        if (args.Length == 0)
        {
            return template;
        }

        try
        {
            return string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public async Task SetLanguageAsync(string lang)
    {
        var normalized = NormalizeLanguage(lang);
        var changed = !string.Equals(CurrentLanguage, normalized, StringComparison.OrdinalIgnoreCase);
        CurrentLanguage = normalized;

        try
        {
            await _js.InvokeVoidAsync("localStorage.setItem", StorageKey, normalized);
        }
        catch
        {
            // Ignore storage quota or SSR interop errors
        }

        if (changed)
        {
            OnLanguageChanged?.Invoke();
        }
    }

    public Task ToggleLanguageAsync()
    {
        var next = IsThai ? "en" : "th";
        return SetLanguageAsync(next);
    }

    private static string NormalizeLanguage(string? lang)
    {
        return string.Equals(lang?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "th";
    }

    private static Dictionary<string, string> LoadStrings(string lang, Dictionary<string, string> fallback)
    {
        var result = new Dictionary<string, string>(fallback, StringComparer.Ordinal);

        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var suffix = $".Resources.Strings.{lang}.json";
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

            if (resourceName is not null)
            {
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream is not null)
                {
                    var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                    if (parsed is not null)
                    {
                        foreach (var kv in parsed)
                        {
                            if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                            {
                                result[kv.Key] = kv.Value;
                            }
                        }
                    }
                }
            }
        }
        catch
        {
            // Fall back to static dictionary when embedded resource is absent
        }

        return result;
    }

    private static Dictionary<string, string> BuildThaiFallback() => new(StringComparer.Ordinal)
    {
        ["Layout.AppTitle"] = "Nitk Karaoke",
        ["Layout.SyncBadge"] = "ซิงก์ห้องคาราโอเกะ YouTube",
        ["Layout.LangToggleLabel"] = "สลับภาษา (TH / EN)",

        ["Common.Back"] = "ย้อนกลับ",
        ["Common.Cancel"] = "ยกเลิก",
        ["Common.Clear"] = "ล้างค่า",
        ["Common.Close"] = "ปิด",
        ["Common.Confirm"] = "ยืนยัน",
        ["Common.Copy"] = "คัดลอก",
        ["Common.Copied"] = "คัดลอกแล้ว",
        ["Common.Delete"] = "ลบ",
        ["Common.Error"] = "เกิดข้อผิดพลาด",
        ["Common.Loading"] = "กำลังโหลด...",
        ["Common.Next"] = "ถัดไป",
        ["Common.Ok"] = "ตกลง",
        ["Common.Optional"] = "ไม่บังคับ",
        ["Common.Refresh"] = "รีเฟรช",
        ["Common.Remove"] = "นำออก",
        ["Common.Retry"] = "ลองใหม่",
        ["Common.Save"] = "บันทึก",
        ["Common.Search"] = "ค้นหา",
        ["Common.Send"] = "ส่ง",
        ["Common.JustNow"] = "เมื่อสักครู่",
        ["Common.MinutesAgo"] = "{0} นาทีที่แล้ว",
        ["Common.HoursAgo"] = "{0} ชม. ที่แล้ว",
        ["Common.DaysAgo"] = "{0} วันที่แล้ว",

        ["Home.PageTitle"] = "Nitk Karaoke | ห้องคาราโอเกะ YouTube",
        ["Home.HeroSubtitle"] = "เปิดเวทีบนทีวีหรือคอมพิวเตอร์ สแกน QR Code จากมือถือ แล้วเพิ่มเพลงคาราโอเกะ YouTube ด้วยกัน",
        ["Home.VibeTitle"] = "สไตล์ปาร์ตี้ & รสนิยมเพลง",
        ["Home.VibeSummary"] = "{0} แนว · {1} ยุค · {2} อารมณ์",
        ["Home.VibeOptional"] = "ไม่บังคับ — ช่วยจัดอันดับเพลย์ลิสต์แนะนำสำหรับห้องของคุณ",
        ["Home.HideWizard"] = "ซ่อนตัวช่วย",
        ["Home.EditVibe"] = "แก้ไขสไตล์",
        ["Home.CustomizeVibe"] = "ปรับแต่งสไตล์ (3 ขั้นตอน)",
        ["Home.SkipAndCreate"] = "ข้ามและสร้างห้องเลย",
        ["Home.StepGenres"] = "1. แนวเพลง",
        ["Home.StepEras"] = "2. ยุคเพลง",
        ["Home.StepMoods"] = "3. อารมณ์",
        ["Home.PickGenres"] = "เลือกแนวเพลงคาราโอเกะที่ชอบ:",
        ["Home.PickEras"] = "ยุคเพลงไหนที่ทุกคนร้องตามได้?",
        ["Home.PickMoods"] = "เลือกบรรยากาศสำหรับคืนนี้:",
        ["Home.Back"] = "ย้อนกลับ",
        ["Home.NextStep"] = "ถัดไป",
        ["Home.SaveAndRank"] = "บันทึกและจัดอันดับเพลย์ลิสต์",
        ["Home.Clear"] = "ล้างค่า",
        ["Home.CreateTitle"] = "1. สร้างห้องบนทีวี / พีซี",
        ["Home.RoomNameLabel"] = "ชื่อห้อง (ไม่บังคับ)",
        ["Home.RoomNamePlaceholder"] = "เช่น ทีวีห้องนั่งเล่น",
        ["Home.HostPinLabel"] = "รหัส PIN ผู้คุมห้อง (ไม่บังคับ)",
        ["Home.HostPinPlaceholder"] = "เว้นว่างเพื่อเปิดห้องสาธารณะ",
        ["Home.QuickSeedLabel"] = "เพลย์ลิสต์เริ่มต้น (ไม่บังคับ)",
        ["Home.QuickSeedNone"] = "ไม่เลือก (เริ่มด้วยคิวว่าง)",
        ["Home.PlaylistSongsRecommended"] = "★ {0} ({1} เพลง — แนะนำ)",
        ["Home.PlaylistSongs"] = "{0} ({1} เพลง)",
        ["Home.OpeningStage"] = "กำลังเปิดเวที...",
        ["Home.CreateRoomButton"] = "สร้างห้องคาราโอเกะ",
        ["Home.JoinTitle"] = "2. เข้าร่วมจากมือถือ",
        ["Home.RoomCodeLabel"] = "รหัสห้อง",
        ["Home.RoomCodePlaceholder"] = "เช่น AB12CD",
        ["Home.PinIfLockedLabel"] = "รหัส PIN (ถ้ามี)",
        ["Home.JoinRoomButton"] = "เชื่อมต่อรีโมทเข้าห้อง",
        ["Home.RecentRoomsTitle"] = "ห้องล่าสุด",
        ["Home.RecentRoomsSubtitle"] = "เข้าใช้งานล่าสุด {0} ห้องบนอุปกรณ์นี้",
        ["Home.OpenScreen"] = "เปิดหน้าจอทีวี",
        ["Home.OpenRemote"] = "เปิดรีโมท",
        ["Home.ErrorCreateFailed"] = "สร้างห้องไม่สำเร็จ",
        ["Home.ErrorEnterRoomCode"] = "กรุณากรอกรหัสห้อง",
        ["Home.ErrorJoinFailed"] = "ไม่สามารถเข้าห้องได้",

        ["TvPair.PageTitle"] = "จับคู่ทีวี | Nitk Karaoke",
        ["TvPair.Title"] = "จับคู่ทีวีเครื่องนี้",
        ["TvPair.Subtitle"] = "กรอกรหัส 6 หลักนี้จากมือถือหรือคอมพิวเตอร์ เพื่อเปิดห้องคาราโอเกะบนหน้าจอนี้",
        ["TvPair.StatusWaiting"] = "รอรับรหัสห้องจากมือถือ",
        ["TvPair.StatusConnecting"] = "กำลังเชื่อมต่อบริการจับคู่...",
        ["TvPair.StatusDisconnected"] = "ขาดการเชื่อมต่อ",
        ["TvPair.ExpiresIn"] = "หมดอายุใน",
        ["TvPair.ExpiredMessage"] = "รหัสจับคู่หมดอายุแล้ว กรุณาสร้างรหัสใหม่",
        ["TvPair.GeneratingCode"] = "กำลังสร้างรหัสจับคู่...",
        ["TvPair.GenerateNewCode"] = "สร้างรหัสใหม่",
        ["TvPair.BackHome"] = "กลับหน้าแรก",
        ["TvPair.Step1Title"] = "1. เปิดบนมือถือ",
        ["TvPair.Step1Desc"] = "เปิดห้องคาราโอเกะบนมือถือหรือคอมพิวเตอร์",
        ["TvPair.Step2Title"] = "2. แตะส่งขึ้นทีวี",
        ["TvPair.Step2Desc"] = "เลือก \"ส่งขึ้นทีวี\" แล้วกรอกรหัส 6 หลักด้านบน",
        ["TvPair.Step3Title"] = "3. เปิดอัตโนมัติ",
        ["TvPair.Step3Desc"] = "ทีวีจะเปลี่ยนเข้าสู่หน้าจอคาราโอเกะอัตโนมัติ",
        ["TvPair.ErrorConnect"] = "ไม่สามารถเชื่อมต่อบริการจับคู่ทีวีได้: {0}",
        ["TvPair.ErrorNotConnected"] = "ยังไม่ได้เชื่อมต่อบริการจับคู่ กรุณารีเฟรชหรือลองใหม่อีกครั้ง",
        ["TvPair.ErrorGenerate"] = "ไม่สามารถสร้างรหัสจับคู่ได้: {0}",

        ["Screen.PageTitle"] = "หน้าจอทีวี {0} | Nitk Karaoke",
        ["Screen.RoomLabel"] = "ห้อง {0}",
        ["Screen.StatusPaused"] = "พักอยู่",
        ["Screen.StatusLive"] = "กำลังเล่น",
        ["Screen.StageReady"] = "เวทีพร้อมแล้ว • รอเพิ่มเพลง",
        ["Screen.StartFromBeginning"] = "เริ่มตั้งแต่ต้น",
        ["Screen.NextLabel"] = "ถัดไป:",
        ["Screen.WaitingTitle"] = "รอเพิ่มเพลง",
        ["Screen.WaitingSubtitle"] = "สแกน QR Code จากมือถือเพื่อเพิ่มวิดีโอคาราโอเกะ YouTube",
        ["Screen.AutoplayBlocked"] = "เบราว์เซอร์หยุดการเล่นอัตโนมัติไว้เพื่อรอเสียง",
        ["Screen.TapToStart"] = "แตะเพื่อเริ่มเล่น",
        ["Screen.VideoUnavailable"] = "ไม่สามารถเล่นวิดีโอได้ (รหัส {0})",
        ["Screen.AutoSkipping"] = "กำลังข้ามไปเพลงถัดไปใน {0} วินาที...",
        ["Screen.AutoSkipCancelled"] = "ยกเลิกการข้ามอัตโนมัติแล้ว",
        ["Screen.OpenInYouTube"] = "เปิดใน YouTube",
        ["Screen.SkipNow"] = "ข้ามเลย",
        ["Screen.RoomCode"] = "รหัสห้อง",
        ["Screen.NowPlaying"] = "กำลังเล่น",
        ["Screen.UpNext"] = "เพลงถัดไป",
        ["Screen.UpNextCount"] = "คิวถัดไป ({0})",
        ["Screen.QueueEmpty"] = "ยังไม่มีเพลงในคิว สแกน QR Code เพื่อเพิ่มเพลง",
        ["Screen.QueueEmptySearch"] = "ยังไม่มีเพลงในคิว สลับไปที่แท็บค้นหาเพื่อเพิ่มเพลงได้เลย!",
        ["Screen.ScanToJoin"] = "สแกนเพื่อเข้าห้อง",
        ["Screen.ScanQrRemotes"] = "สแกน QR ด้วยมือถือ • เชื่อมต่อรีโมท {0} เครื่อง",
        ["Screen.Fullscreen"] = "เต็มจอ",
        ["Screen.ExitFullscreen"] = "ออกจากเต็มจอ",
        ["Screen.RestMode"] = "โหมดพักจอ",
        ["Screen.Play"] = "เล่น",
        ["Screen.Pause"] = "พัก",
        ["Screen.Restart"] = "เริ่มใหม่",
        ["Screen.FadeStop"] = "หรี่เสียงหยุด",
        ["Screen.Fading"] = "กำลังหรี่เสียง...",
        ["Screen.Next"] = "ถัดไป",
        ["Screen.NextSong"] = "ข้ามเพลง",
        ["Screen.IntroOutro"] = "ข้ามอินโทร/เอาท์โทร",
        ["Screen.Shortcuts"] = "คีย์ลัด: Space (เล่น/พัก) • R (เริ่มใหม่) • S (หรี่เสียงหยุด) • N (ถัดไป) • [ / ] (ความเร็ว) • F (เต็มจอ)",
        ["Screen.Replay"] = "เล่นซ้ำ",
        ["Screen.Volume"] = "ระดับเสียง",
        ["Screen.Mute"] = "ปิดเสียง",
        ["Screen.Unmute"] = "เปิดเสียง",
        ["Screen.RequestedBy"] = "ขอโดย {0}",
        ["Screen.Connected"] = "เชื่อมต่อแล้ว",
        ["Screen.Reconnecting"] = "กำลังเชื่อมต่อใหม่...",
        ["Screen.Disconnected"] = "ขาดการเชื่อมต่อ",
        ["Screen.YtError2"] = "รหัสวิดีโอ YouTube หรือพารามิเตอร์ไม่ถูกต้อง",
        ["Screen.YtError5"] = "ไม่สามารถเล่นวิดีโอนี้ในตัวเล่น HTML5 ได้",
        ["Screen.YtError100"] = "ไม่พบวิดีโอนี้ ถูกลบ หรือตั้งเป็นส่วนตัว",
        ["Screen.YtErrorEmbed"] = "เจ้าของวิดีโอไม่อนุญาตให้เล่นในตัวเล่นแบบฝัง (กรุณาเลือกเวอร์ชันอื่น)",
        ["Screen.YtErrorOther"] = "เกิดข้อผิดพลาดที่ไม่คาดคิดในการเล่นวิดีโอ YouTube",

        ["Search.Placeholder"] = "ค้นหาชื่อเพลง ศิลปิน หรือวางลิงก์ YouTube...",
        ["Search.Go"] = "ค้นหา",
        ["Search.ModeKaraoke"] = "คาราโอเกะ",
        ["Search.ModeAll"] = "ทั้งหมด",
        ["Search.ModeListen"] = "ฟังเพลง",
        ["Search.LocalLibrary"] = "คลังในเครื่อง",
        ["Search.BlockedCount"] = "ซ่อน {0} รายการ",
        ["Search.YouTubeLinkDetected"] = "ตรวจพบลิงก์ YouTube",
        ["Search.AddQueueShort"] = "+ คิว",
        ["Search.SearchMoreYouTube"] = "ค้นหาเพิ่มเติมบน YouTube",
        ["Search.LoadMore"] = "โหลดเพิ่มเติม",
        ["Search.NoMatches"] = "ไม่พบเพลงที่ตรงกัน ลองกด \"ค้นหาบน YouTube\" หรือวางลิงก์ YouTube",
        ["Search.SearchOnYouTube"] = "ค้นหาบน YouTube",
        ["Search.Failed"] = "ค้นหาไม่สำเร็จ: {0}",
        ["Search.PlayingNext"] = "เล่นถัดไป: {0}",
        ["Search.Queued"] = "เพิ่มเข้าคิวแล้ว: {0}",
        ["Search.AddedPlayNext"] = "เพิ่มเป็นเพลงถัดไปแล้ว!",
        ["Search.AddedQueue"] = "เพิ่มเข้าคิวแล้ว!",
        ["Search.QueueFailed"] = "เพิ่มเพลงเข้าคิวไม่สำเร็จ",

        ["Remote.PageTitle"] = "รีโมท {0} | Nitk Karaoke",
        ["Remote.YourName"] = "ชื่อของคุณ",
        ["Remote.YourNamePlaceholder"] = "กรอกชื่อเล่นของคุณ",
        ["Remote.SearchPlaceholder"] = "ค้นหาเพลงคาราโอเกะ หรือวางลิงก์ YouTube...",
        ["Remote.SearchButton"] = "ค้นหา",
        ["Remote.AddToQueue"] = "เพิ่มเข้าคิว",
        ["Remote.PlayNext"] = "เล่นถัดไป",
        ["Remote.QueueTab"] = "คิวเพลง",
        ["Remote.CatalogTab"] = "คลังเพลง",
        ["Remote.PartyTab"] = "ปาร์ตี้ & เอฟเฟกต์",
        ["Remote.Controls"] = "ควบคุมการเล่น",
        ["Remote.SendToTv"] = "ส่งขึ้นทีวี",
        ["Remote.Reactions"] = "ส่งสติกเกอร์",
        ["Remote.Soundboard"] = "ซาวด์บอร์ด DJ",
        ["Remote.SfxVolume"] = "เสียงเอฟเฟกต์",
        ["Remote.StopAllSfx"] = "หยุดเสียงทั้งหมด",
        ["Remote.MoveUp"] = "เลื่อนขึ้น",
        ["Remote.MoveDown"] = "เลื่อนลง",
        ["Remote.RemoveSong"] = "ลบเพลง",
        ["Remote.AddedToQueue"] = "เพิ่ม \"{0}\" เข้าคิวแล้ว",
        ["Remote.PinRequired"] = "ห้องนี้ล็อกด้วยรหัส PIN",
        ["Remote.EnterPin"] = "กรอกรหัส PIN",
        ["Remote.HostOpen"] = "เปิดสาธารณะ",
        ["Remote.HostUnlocked"] = "ปลดล็อกผู้คุมห้อง",
        ["Remote.HostLocked"] = "ล็อกผู้คุมห้อง",
        ["Remote.NothingPlaying"] = "ยังไม่มีเพลงกำลังเล่น — เลือกเพิ่มเพลงด้านล่างได้เลย!",
        ["Remote.Back10s"] = "ย้อนหลัง 10 วิ",
        ["Remote.PlayPause"] = "เล่น / พัก",
        ["Remote.Forward10s"] = "ไปข้างหน้า 10 วิ",
        ["Remote.VolumeDown"] = "ลดเสียง",
        ["Remote.MuteUnmute"] = "ปิด / เปิดเสียง",
        ["Remote.VolumeUp"] = "เพิ่มเสียง",
        ["Remote.PlaylistsTab"] = "เพลย์ลิสต์",
        ["Remote.QueueCountTab"] = "คิว ({0})",
        ["Remote.RemoteTab"] = "รีโมท",
        ["Remote.PartyShortTab"] = "ปาร์ตี้",
        ["Remote.LibraryTab"] = "คลังเพลง",
        ["Remote.ModeLabel"] = "โหมด:",
        ["Remote.DetectedYouTubeId"] = "ตรวจพบรหัส YouTube:",
        ["Remote.Trending"] = "ยอดนิยม:",
        ["Remote.FromLocalLibrary"] = "จากคลังในเครื่อง (ไม่เสียโควตา)",
        ["Remote.Cached"] = " • แคช",
        ["Remote.HiddenVideos"] = "ซ่อน {0} วิดีโอที่ไม่รองรับการฝัง",
        ["Remote.NoMatches"] = "ไม่พบเพลงที่ตรงกัน",
        ["Remote.PlaylistTracks"] = "{0} • {1} เพลง",
        ["Remote.AddAll"] = "เพิ่มทั้งหมด",
        ["Remote.Shuffle10"] = "สุ่ม 10 เพลง",
        ["Remote.QueueModified"] = "แก้ไขคิวแล้ว",
        ["Remote.Undo"] = "เลิกทำ",
        ["Remote.EstWaitTime"] = "เวลารอโดยประมาณ: {0}",
        ["Remote.Shuffle"] = "สุ่มคิว",
        ["Remote.ClearQueue"] = "ล้างคิว",
        ["Remote.PlayNow"] = "เล่นเลย",
        ["Remote.QueueEmpty"] = "คิวเพลงยังว่างอยู่",
        ["Remote.StageTransport"] = "ควบคุมเวที",
        ["Remote.SkipToNext"] = "ข้ามไปเพลงถัดไป",
        ["Remote.QuickAddTitle"] = "เพิ่มด่วนด้วยลิงก์ / รหัส YouTube",
        ["Remote.YouTubeUrlLabel"] = "ลิงก์ YouTube หรือรหัสวิดีโอ",
        ["Remote.SongTitleLabel"] = "ชื่อเพลง (ดึงอัตโนมัติหากเว้นว่าง)",
        ["Remote.ResolvingTitle"] = "กำลังดึงชื่อเพลงจาก YouTube...",
        ["Remote.HostControlsUnlocked"] = "ปลดล็อกสิทธิ์ผู้คุมห้องแล้ว",
        ["Remote.UnlockHostControls"] = "ปลดล็อกสิทธิ์ผู้คุมห้อง",
        ["Remote.PinLockedDesc"] = "กรอกรหัส PIN 4 หลักเพื่อเปิดใช้ เล่นถัดไป, เล่นเลย, จัดลำดับ, สุ่มคิว และล้างคิว",
        ["Remote.PinUnlockedDesc"] = "ตอนนี้ไม่ได้ล็อกห้อง สามารถตั้งรหัส PIN 4 หลักเพื่อป้องกันการแก้ไขคิวได้",
        ["Remote.FourDigitPin"] = "รหัส PIN 4 หลัก",
        ["Remote.UnlockHost"] = "ปลดล็อก",
        ["Remote.UpdatePin"] = "อัปเดต PIN",
        ["Remote.SetPin"] = "ตั้งรหัส PIN",
        ["Remote.PinChangedToast"] = "รหัส PIN ผู้คุมห้องเปลี่ยนแล้ว กรุณากรอก PIN ใหม่เพื่อควบคุมคิว",
        ["Remote.AddedPlaylistTracks"] = "เพิ่มเพลงจาก {0} แล้ว!",
        ["Remote.HostUnlockedToast"] = "ปลดล็อกสิทธิ์ผู้คุมห้องแล้ว!",
        ["Remote.PinUpdatedToast"] = "อัปเดตรหัส PIN แล้ว",
        ["Remote.HistoryClearedToast"] = "ล้างประวัติการเล่นแล้ว",

        ["Reaction.Heart"] = "รักเลย",
        ["Reaction.Like"] = "ถูกใจ",
        ["Reaction.Wow"] = "ว้าว",
        ["Reaction.Flower"] = "ดอกไม้",
        ["Reaction.Cheers"] = "ชนแก้ว",
        ["Reaction.Clap"] = "ปรบมือ",
        ["Reaction.Laugh"] = "ฮ่าๆ",

        ["Sfx.Title"] = "ซาวด์บอร์ด DJ",
        ["Sfx.StopAll"] = "หยุดเสียงทั้งหมด",
        ["Sfx.Fade"] = "เฟด",
        ["Sfx.Punch"] = "กระแทก",
        ["Sfx.MasterVolume"] = "ความดังเสียงเอฟเฟกต์",
        ["Sfx.AutoMilestones"] = "เล่นเอฟเฟกต์อัตโนมัติตามช่วงเพลง",
        ["Sfx.MilestoneStart"] = "เริ่มเพลง (ติ๊ง)",
        ["Sfx.MilestoneFinale"] = "ช่วงไคลแมกซ์ (เชียร์)",
        ["Sfx.MilestoneEnd"] = "จบเพลง (ปรบมือ)",
        ["Sfx.Applause"] = "ปรบมือ",
        ["Sfx.Airhorn"] = "แตรลม",
        ["Sfx.Rimshot"] = "กลองมุก",
        ["Sfx.Boom"] = "ตูม",
        ["Sfx.Ding"] = "ติ๊ง",
        ["Sfx.Cheer"] = "เฮเชียร์",

        ["Library.Favorites"] = "รายการโปรด",
        ["Library.History"] = "ประวัติ",
        ["Library.Stats"] = "สถิติ",
        ["Library.NoFavorites"] = "ยังไม่มีเพลงโปรด",
        ["Library.NoFavoritesDesc"] = "กดติดดาวที่เพลงที่ชอบเพื่อเก็บไว้เปิดซ้ำได้ทันที",
        ["Library.RemoveFavorite"] = "นำออกจากรายการโปรด",
        ["Library.QueueBtn"] = "คิว",
        ["Library.NoHistory"] = "ยังไม่มีประวัติการเล่น",
        ["Library.NoHistoryDesc"] = "เพลงที่เล่นแล้วจะแสดงที่นี่พร้อมจำนวนครั้งที่เล่น",
        ["Library.UniqueTracks"] = "เล่นแล้ว {0} เพลง",
        ["Library.ClearAllConfirm"] = "ล้างประวัติทั้งหมด?",
        ["Library.ClearHistory"] = "ล้างประวัติ",
        ["Library.PlayedCount"] = "เล่นแล้ว {0} ครั้ง",
        ["Library.TotalSongsPlayed"] = "เล่นไปแล้วทั้งหมด",
        ["Library.ActiveMembers"] = "ผู้ร่วมห้องที่ออนไลน์",
        ["Library.TopSingers"] = "นักร้องยอดนิยม",
        ["Library.SongsCount"] = "{0} เพลง",
        ["Library.NoSingers"] = "ยังไม่มีข้อมูลนักร้อง",
        ["Library.TopGenres"] = "แนวเพลงยอดนิยม",
        ["Library.NoGenres"] = "ยังไม่มีข้อมูลแนวเพลง",
        ["Library.MostRepeated"] = "เพลงที่ร้องซ้ำบ่อยสุด",
        ["Library.NoRepeated"] = "ยังไม่มีเพลงที่เล่นซ้ำ",

        ["Dialog.SendToTvTitle"] = "ส่งห้องขึ้นทีวี",
        ["Dialog.SendToTvPrompt"] = "กรอกรหัส 6 หลักที่แสดงบนหน้าจอทีวี (/tv)",
        ["Dialog.SendToTvCodeLabel"] = "รหัสจับคู่ทีวี",
        ["Dialog.SendToTvSuccess"] = "ส่งห้องขึ้นทีวีสำเร็จ!",
        ["Dialog.PinTitle"] = "ยืนยันรหัส PIN",
        ["Dialog.PinSubmit"] = "ปลดล็อก",

        ["Error.Network"] = "เกิดข้อผิดพลาดในการเชื่อมต่อเครือข่าย",
        ["Error.RoomNotFound"] = "ไม่พบห้องนี้",
        ["Error.InvalidPin"] = "รหัส PIN ไม่ถูกต้อง",
        ["Error.InvalidYouTubeUrl"] = "ลิงก์หรือรหัส YouTube ไม่ถูกต้อง",
        ["Error.Unexpected"] = "เกิดข้อผิดพลาดที่ไม่คาดคิด"
    };

    private static Dictionary<string, string> BuildEnglishFallback() => new(StringComparer.Ordinal)
    {
        ["Layout.AppTitle"] = "Nitk Karaoke",
        ["Layout.SyncBadge"] = "YouTube Room Sync",
        ["Layout.LangToggleLabel"] = "Switch language (TH / EN)",

        ["Common.Back"] = "Back",
        ["Common.Cancel"] = "Cancel",
        ["Common.Clear"] = "Clear",
        ["Common.Close"] = "Close",
        ["Common.Confirm"] = "Confirm",
        ["Common.Copy"] = "Copy",
        ["Common.Copied"] = "Copied",
        ["Common.Delete"] = "Delete",
        ["Common.Error"] = "Error",
        ["Common.Loading"] = "Loading...",
        ["Common.Next"] = "Next",
        ["Common.Ok"] = "OK",
        ["Common.Optional"] = "Optional",
        ["Common.Refresh"] = "Refresh",
        ["Common.Remove"] = "Remove",
        ["Common.Retry"] = "Retry",
        ["Common.Save"] = "Save",
        ["Common.Search"] = "Search",
        ["Common.Send"] = "Send",
        ["Common.JustNow"] = "Just now",
        ["Common.MinutesAgo"] = "{0}m ago",
        ["Common.HoursAgo"] = "{0}h ago",
        ["Common.DaysAgo"] = "{0}d ago",

        ["Home.PageTitle"] = "Nitk Karaoke | YouTube Karaoke Room",
        ["Home.HeroSubtitle"] = "Open a stage on your TV or PC, scan the QR code from any phone, and queue YouTube karaoke together.",
        ["Home.VibeTitle"] = "Party Vibe & Taste Profile",
        ["Home.VibeSummary"] = "{0} genres · {1} eras · {2} moods",
        ["Home.VibeOptional"] = "Optional — ranks curated playlists for your room",
        ["Home.HideWizard"] = "Hide Wizard",
        ["Home.EditVibe"] = "Edit Vibe",
        ["Home.CustomizeVibe"] = "Customize Vibe (3 Steps)",
        ["Home.SkipAndCreate"] = "Skip & Create Room Now",
        ["Home.StepGenres"] = "1. Genres",
        ["Home.StepEras"] = "2. Eras",
        ["Home.StepMoods"] = "3. Moods",
        ["Home.PickGenres"] = "Pick your favorite karaoke genres:",
        ["Home.PickEras"] = "Which eras get everyone singing?",
        ["Home.PickMoods"] = "Choose the mood for tonight:",
        ["Home.Back"] = "Back",
        ["Home.NextStep"] = "Next Step",
        ["Home.SaveAndRank"] = "Save & Rank Playlists",
        ["Home.Clear"] = "Clear",
        ["Home.CreateTitle"] = "1. Create TV / PC Room",
        ["Home.RoomNameLabel"] = "Room Name (optional)",
        ["Home.RoomNamePlaceholder"] = "e.g. Living Room TV",
        ["Home.HostPinLabel"] = "Optional Host PIN",
        ["Home.HostPinPlaceholder"] = "Leave blank for open room",
        ["Home.QuickSeedLabel"] = "Quick-Seed Playlist (optional)",
        ["Home.QuickSeedNone"] = "None (Start with empty queue)",
        ["Home.PlaylistSongsRecommended"] = "★ {0} ({1} songs — Recommended)",
        ["Home.PlaylistSongs"] = "{0} ({1} songs)",
        ["Home.OpeningStage"] = "Opening Stage...",
        ["Home.CreateRoomButton"] = "Create Karaoke Room",
        ["Home.JoinTitle"] = "2. Join from Phone",
        ["Home.RoomCodeLabel"] = "Room Code",
        ["Home.RoomCodePlaceholder"] = "e.g. AB12CD",
        ["Home.PinIfLockedLabel"] = "PIN (if locked)",
        ["Home.JoinRoomButton"] = "Join Room Remote",
        ["Home.RecentRoomsTitle"] = "Recent Rooms",
        ["Home.RecentRoomsSubtitle"] = "Last {0} visited on this device",
        ["Home.OpenScreen"] = "Open Screen",
        ["Home.OpenRemote"] = "Open Remote",
        ["Home.ErrorCreateFailed"] = "Failed to create room.",
        ["Home.ErrorEnterRoomCode"] = "Please enter a room code.",
        ["Home.ErrorJoinFailed"] = "Unable to join room.",

        ["TvPair.PageTitle"] = "TV Pairing | Nitk Karaoke",
        ["TvPair.Title"] = "Pair This TV",
        ["TvPair.Subtitle"] = "Enter this 6-digit code from your phone or laptop to launch your karaoke room on this screen.",
        ["TvPair.StatusWaiting"] = "Waiting for room handoff",
        ["TvPair.StatusConnecting"] = "Connecting to pairing service...",
        ["TvPair.StatusDisconnected"] = "Disconnected",
        ["TvPair.ExpiresIn"] = "Expires in",
        ["TvPair.ExpiredMessage"] = "Pairing code expired. Generate a new code to continue.",
        ["TvPair.GeneratingCode"] = "Generating pairing code...",
        ["TvPair.GenerateNewCode"] = "Generate New Code",
        ["TvPair.BackHome"] = "Back Home",
        ["TvPair.Step1Title"] = "1. Open on Phone",
        ["TvPair.Step1Desc"] = "Open your karaoke room on a phone or laptop.",
        ["TvPair.Step2Title"] = "2. Tap Send to TV",
        ["TvPair.Step2Desc"] = "Choose \"Send to TV\" and enter the 6-digit code above.",
        ["TvPair.Step3Title"] = "3. Auto-Launch",
        ["TvPair.Step3Desc"] = "This TV switches into the karaoke screen automatically.",
        ["TvPair.ErrorConnect"] = "Unable to connect to TV pairing service: {0}",
        ["TvPair.ErrorNotConnected"] = "Not connected to the pairing service. Please refresh or try again.",
        ["TvPair.ErrorGenerate"] = "Could not generate pairing code: {0}",

        ["Screen.PageTitle"] = "TV Screen {0} | Nitk Karaoke",
        ["Screen.RoomLabel"] = "ROOM {0}",
        ["Screen.StatusPaused"] = "PAUSED",
        ["Screen.StatusLive"] = "LIVE",
        ["Screen.StageReady"] = "Stage Ready • Waiting for songs",
        ["Screen.StartFromBeginning"] = "Start from beginning",
        ["Screen.NextLabel"] = "NEXT:",
        ["Screen.WaitingTitle"] = "Waiting for songs",
        ["Screen.WaitingSubtitle"] = "Scan the QR code to queue a YouTube karaoke video from your phone.",
        ["Screen.AutoplayBlocked"] = "Browser paused autoplay for audio",
        ["Screen.TapToStart"] = "Tap to Start",
        ["Screen.VideoUnavailable"] = "Video Unavailable (Error {0})",
        ["Screen.AutoSkipping"] = "Auto-skipping to next song in {0} s...",
        ["Screen.AutoSkipCancelled"] = "Auto-skip cancelled.",
        ["Screen.OpenInYouTube"] = "Open in YouTube",
        ["Screen.SkipNow"] = "Skip Now",
        ["Screen.RoomCode"] = "ROOM CODE",
        ["Screen.NowPlaying"] = "Now Playing",
        ["Screen.UpNext"] = "UP NEXT",
        ["Screen.UpNextCount"] = "Up Next ({0})",
        ["Screen.QueueEmpty"] = "Queue is empty. Scan the QR code to add songs.",
        ["Screen.QueueEmptySearch"] = "Queue is empty. Switch to Search to add songs!",
        ["Screen.ScanToJoin"] = "Scan to Join",
        ["Screen.ScanQrRemotes"] = "Scan QR with phone • {0} remote(s) connected",
        ["Screen.Fullscreen"] = "Fullscreen",
        ["Screen.ExitFullscreen"] = "Exit Fullscreen",
        ["Screen.RestMode"] = "Rest Mode",
        ["Screen.Play"] = "Play",
        ["Screen.Pause"] = "Pause",
        ["Screen.Restart"] = "Restart",
        ["Screen.FadeStop"] = "Fade Stop",
        ["Screen.Fading"] = "Fading...",
        ["Screen.Next"] = "Next",
        ["Screen.NextSong"] = "Next Song",
        ["Screen.IntroOutro"] = "Intro/Outro",
        ["Screen.Shortcuts"] = "Shortcuts: Space (Play/Pause) • R (Restart) • S (Fade Stop) • N (Next) • [ / ] (Tempo) • F (Fullscreen)",
        ["Screen.Replay"] = "Replay",
        ["Screen.Volume"] = "Volume",
        ["Screen.Mute"] = "Mute",
        ["Screen.Unmute"] = "Unmute",
        ["Screen.RequestedBy"] = "by {0}",
        ["Screen.Connected"] = "Connected",
        ["Screen.Reconnecting"] = "Reconnecting...",
        ["Screen.Disconnected"] = "Disconnected",
        ["Screen.YtError2"] = "Invalid YouTube video ID or request parameter.",
        ["Screen.YtError5"] = "The video cannot be played in the HTML5 player.",
        ["Screen.YtError100"] = "This video was not found, removed, or marked private.",
        ["Screen.YtErrorEmbed"] = "The video owner does not allow playback in embedded players. Please choose another version.",
        ["Screen.YtErrorOther"] = "An unexpected YouTube playback error occurred.",

        ["Search.Placeholder"] = "Search song, artist, or paste YouTube URL...",
        ["Search.Go"] = "Go",
        ["Search.ModeKaraoke"] = "Karaoke",
        ["Search.ModeAll"] = "All",
        ["Search.ModeListen"] = "Listen",
        ["Search.LocalLibrary"] = "Local Library",
        ["Search.BlockedCount"] = "{0} blocked",
        ["Search.YouTubeLinkDetected"] = "YOUTUBE LINK DETECTED",
        ["Search.AddQueueShort"] = "+ Queue",
        ["Search.SearchMoreYouTube"] = "Search more on YouTube",
        ["Search.LoadMore"] = "Load more",
        ["Search.NoMatches"] = "No matches found. Try \"Search more on YouTube\" or paste a YouTube URL.",
        ["Search.SearchOnYouTube"] = "Search on YouTube",
        ["Search.Failed"] = "Search failed: {0}",
        ["Search.PlayingNext"] = "Playing next: {0}",
        ["Search.Queued"] = "Queued: {0}",
        ["Search.AddedPlayNext"] = "Added to Play Next!",
        ["Search.AddedQueue"] = "Added to queue!",
        ["Search.QueueFailed"] = "Failed to queue song.",

        ["Remote.PageTitle"] = "Remote {0} | Nitk Karaoke",
        ["Remote.YourName"] = "Your Name",
        ["Remote.YourNamePlaceholder"] = "Enter your nickname",
        ["Remote.SearchPlaceholder"] = "Search karaoke or paste YouTube URL...",
        ["Remote.SearchButton"] = "Search",
        ["Remote.AddToQueue"] = "Add to Queue",
        ["Remote.PlayNext"] = "Play Next",
        ["Remote.QueueTab"] = "Queue",
        ["Remote.CatalogTab"] = "Catalog",
        ["Remote.PartyTab"] = "Party & SFX",
        ["Remote.Controls"] = "Playback Controls",
        ["Remote.SendToTv"] = "Send to TV",
        ["Remote.Reactions"] = "Stickers",
        ["Remote.Soundboard"] = "DJ Soundboard",
        ["Remote.SfxVolume"] = "SFX Volume",
        ["Remote.StopAllSfx"] = "Stop All SFX",
        ["Remote.MoveUp"] = "Move Up",
        ["Remote.MoveDown"] = "Move Down",
        ["Remote.RemoveSong"] = "Remove",
        ["Remote.AddedToQueue"] = "Added \"{0}\" to queue",
        ["Remote.PinRequired"] = "This room is locked with a PIN",
        ["Remote.EnterPin"] = "Enter PIN",
        ["Remote.HostOpen"] = "Host Open",
        ["Remote.HostUnlocked"] = "Host Unlocked",
        ["Remote.HostLocked"] = "Host Locked",
        ["Remote.NothingPlaying"] = "Nothing playing right now — queue a track below!",
        ["Remote.Back10s"] = "Back 10s",
        ["Remote.PlayPause"] = "Play / Pause",
        ["Remote.Forward10s"] = "Forward 10s",
        ["Remote.VolumeDown"] = "Volume Down",
        ["Remote.MuteUnmute"] = "Mute / Unmute",
        ["Remote.VolumeUp"] = "Volume Up",
        ["Remote.PlaylistsTab"] = "Playlists",
        ["Remote.QueueCountTab"] = "Queue ({0})",
        ["Remote.RemoteTab"] = "Remote",
        ["Remote.PartyShortTab"] = "Party",
        ["Remote.LibraryTab"] = "Library",
        ["Remote.ModeLabel"] = "MODE:",
        ["Remote.DetectedYouTubeId"] = "Detected YouTube ID:",
        ["Remote.Trending"] = "Trending:",
        ["Remote.FromLocalLibrary"] = "From Local Library (0 quota)",
        ["Remote.Cached"] = " • Cached",
        ["Remote.HiddenVideos"] = "{0} non-embeddable video(s) hidden",
        ["Remote.NoMatches"] = "No matching tracks found.",
        ["Remote.PlaylistTracks"] = "{0} • {1} tracks",
        ["Remote.AddAll"] = "Add All",
        ["Remote.Shuffle10"] = "Shuffle 10",
        ["Remote.QueueModified"] = "Queue modified.",
        ["Remote.Undo"] = "Undo",
        ["Remote.EstWaitTime"] = "Est. Wait Time: {0}",
        ["Remote.Shuffle"] = "Shuffle",
        ["Remote.ClearQueue"] = "Clear Queue",
        ["Remote.PlayNow"] = "Play Now",
        ["Remote.QueueEmpty"] = "Queue is empty.",
        ["Remote.StageTransport"] = "Stage Transport",
        ["Remote.SkipToNext"] = "Skip to Next Song",
        ["Remote.QuickAddTitle"] = "Quick Add by YouTube URL / ID",
        ["Remote.YouTubeUrlLabel"] = "YouTube URL or Video ID",
        ["Remote.SongTitleLabel"] = "Song Title (auto-resolved if blank)",
        ["Remote.ResolvingTitle"] = "Resolving title from YouTube...",
        ["Remote.HostControlsUnlocked"] = "Host Controls Unlocked",
        ["Remote.UnlockHostControls"] = "Unlock Host Controls",
        ["Remote.PinLockedDesc"] = "Enter the 4-digit Host PIN to enable Play Next, Play Now, Reorder, Shuffle, and Clear Queue.",
        ["Remote.PinUnlockedDesc"] = "Host Lock is currently off. Optionally set a 4-digit PIN to protect queue controls.",
        ["Remote.FourDigitPin"] = "4-Digit PIN",
        ["Remote.UnlockHost"] = "Unlock Host",
        ["Remote.UpdatePin"] = "Update PIN",
        ["Remote.SetPin"] = "Set PIN",
        ["Remote.PinChangedToast"] = "Host PIN changed. Re-enter PIN for host controls.",
        ["Remote.AddedPlaylistTracks"] = "Added tracks from {0}!",
        ["Remote.HostUnlockedToast"] = "Host controls unlocked!",
        ["Remote.PinUpdatedToast"] = "Host PIN updated.",
        ["Remote.HistoryClearedToast"] = "Play history cleared.",

        ["Reaction.Heart"] = "Heart",
        ["Reaction.Like"] = "Like",
        ["Reaction.Wow"] = "Wow",
        ["Reaction.Flower"] = "Flower",
        ["Reaction.Cheers"] = "Cheers",
        ["Reaction.Clap"] = "Clap",
        ["Reaction.Laugh"] = "Laugh",

        ["Sfx.Title"] = "DJ Soundboard",
        ["Sfx.StopAll"] = "Stop All SFX",
        ["Sfx.Fade"] = "Fade",
        ["Sfx.Punch"] = "Punch",
        ["Sfx.MasterVolume"] = "SFX Master Volume",
        ["Sfx.AutoMilestones"] = "Auto-Trigger Milestones",
        ["Sfx.MilestoneStart"] = "Song Start (Ding)",
        ["Sfx.MilestoneFinale"] = "Finale / Climax (Cheer)",
        ["Sfx.MilestoneEnd"] = "Song End (Applause)",
        ["Sfx.Applause"] = "Applause",
        ["Sfx.Airhorn"] = "Airhorn",
        ["Sfx.Rimshot"] = "Rimshot",
        ["Sfx.Boom"] = "Boom",
        ["Sfx.Ding"] = "Ding",
        ["Sfx.Cheer"] = "Cheer",

        ["Library.Favorites"] = "Favorites",
        ["Library.History"] = "History",
        ["Library.Stats"] = "Stats",
        ["Library.NoFavorites"] = "No favorite tracks yet",
        ["Library.NoFavoritesDesc"] = "Star any song to save it here for instant re-queuing.",
        ["Library.RemoveFavorite"] = "Remove from Favorites",
        ["Library.QueueBtn"] = "Queue",
        ["Library.NoHistory"] = "No play history yet",
        ["Library.NoHistoryDesc"] = "Played songs will appear here with play counts.",
        ["Library.UniqueTracks"] = "{0} unique track(s) played",
        ["Library.ClearAllConfirm"] = "Clear all history?",
        ["Library.ClearHistory"] = "Clear History",
        ["Library.PlayedCount"] = "played {0} time(s)",
        ["Library.TotalSongsPlayed"] = "TOTAL SONGS PLAYED",
        ["Library.ActiveMembers"] = "ACTIVE MEMBERS",
        ["Library.TopSingers"] = "Top Singers",
        ["Library.SongsCount"] = "{0} song(s)",
        ["Library.NoSingers"] = "No singers recorded yet.",
        ["Library.TopGenres"] = "Top Genres",
        ["Library.NoGenres"] = "No genres recorded yet.",
        ["Library.MostRepeated"] = "Most Repeated",
        ["Library.NoRepeated"] = "No repeated songs yet.",

        ["Dialog.SendToTvTitle"] = "Send Room to TV",
        ["Dialog.SendToTvPrompt"] = "Enter the 6-digit code shown on the TV screen (/tv)",
        ["Dialog.SendToTvCodeLabel"] = "TV Pairing Code",
        ["Dialog.SendToTvSuccess"] = "Room sent to TV!",
        ["Dialog.PinTitle"] = "Enter Room PIN",
        ["Dialog.PinSubmit"] = "Unlock",

        ["Error.Network"] = "Network connection error",
        ["Error.RoomNotFound"] = "Room not found",
        ["Error.InvalidPin"] = "Invalid PIN",
        ["Error.InvalidYouTubeUrl"] = "Invalid YouTube URL or video ID",
        ["Error.Unexpected"] = "An unexpected error occurred"
    };
}
