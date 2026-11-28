using LightWeaver.Localization;
using LightWeaver.Player;
using LightWeaver.Settings;
using LightWeaver.ViewModels;
using LightWeaver.Jellyfin;
using LightWeaver.Threading;
using System.Reflection;

L.Initialize("en");
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
    checks++;
}

var vm = new PlayerViewModel();
var changed = new List<string?>();
vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
var settings = new AppSettings { RtxVsrDefault = true, RtxHdrDefault = false };

vm.ApplyRtxDefaults(settings);
Check(vm.RtxVsrEnabled && !vm.RtxHdrEnabled, "the toggles take the saved defaults");
Check(changed.SequenceEqual([nameof(PlayerViewModel.RtxVsrEnabled)]), "only the toggle that changed notifies the bar");

changed.Clear();
vm.ApplyRtxDefaults(settings);
Check(changed.Count == 0, "saving another setting leaves the RTX state, and so the video filters, alone");

settings.RtxVsrDefault = false;
settings.RtxHdrDefault = true;
vm.ApplyRtxDefaults(settings);
Check(!vm.RtxVsrEnabled && vm.RtxHdrEnabled, "a change saved from the bar or the Settings page reaches the player");
Check(changed.Contains(nameof(PlayerViewModel.RtxVsrEnabled)) && changed.Contains(nameof(PlayerViewModel.RtxHdrEnabled)), "both toggles redraw");

Check(vm.RtxAvailable, "without a player nothing rules RTX out yet");

changed.Clear();
settings.RtxHdrMaxLumaNits = 1500;
vm.ApplyRtxDefaults(settings);
Check(changed.Count == 0, "a peak-only change leaves the toggles as they are");

var peak = new AppSettings();
Check(peak.RtxHdrAutoPeak, "RTX HDR peak auto-detection defaults to on");
Check(peak.RtxHdrMaxLumaNits == 1000, "the RTX HDR peak defaults to 1000 nits");
peak.RtxHdrMaxLumaNits = 1234;
Check(peak.RtxHdrMaxLumaNits == 1234, "a typed peak inside the range is kept to the nit");
peak.RtxHdrMaxLumaNits = 5000;
Check(peak.RtxHdrMaxLumaNits == AppSettings.MaxRtxHdrMaxLumaNits, "a peak above the range is bounded to the maximum");
peak.RtxHdrMaxLumaNits = 0;
Check(peak.RtxHdrMaxLumaNits == AppSettings.MinRtxHdrMaxLumaNits, "a peak below the range is bounded to the minimum");

// --- Display HDR capability detection & effective RTX HDR peak -------------------------------------
var hdr1400 = new DisplayTarget(Hdr: true, TenBit: true, PeakNits: 1400.4f, SdrWhiteNits: 0);
var hdrLow = new DisplayTarget(Hdr: true, TenBit: true, PeakNits: 320f, SdrWhiteNits: 0);
var hdrExtreme = new DisplayTarget(Hdr: true, TenBit: true, PeakNits: 2600f, SdrWhiteNits: 0);
var hdrNoPeak = new DisplayTarget(Hdr: true, TenBit: true, PeakNits: 0f, SdrWhiteNits: 0);
var hdrNaN = new DisplayTarget(Hdr: true, TenBit: true, PeakNits: float.NaN, SdrWhiteNits: 0);
var hdrOff = new DisplayTarget(Hdr: false, TenBit: false, PeakNits: 80f, SdrWhiteNits: 0);
Check(hdr1400.DetectedHdrPeakNits == 1400, "an active HDR display reports its rounded peak nits");
Check(hdrOff.DetectedHdrPeakNits is null, "a display with Windows HDR off reports no HDR peak");
Check(hdrNoPeak.DetectedHdrPeakNits is null && hdrNaN.DetectedHdrPeakNits is null, "zero or non-finite peak metadata is ignored");

Check(RtxHdrPeak.Resolve(autoPeak: true, manualNits: 1000, hdr1400) == 1400, "auto-detect uses the active HDR display peak");
Check(RtxHdrPeak.Resolve(autoPeak: true, manualNits: 1000, hdrLow) == AppSettings.MinRtxHdrMaxLumaNits, "auto-detect clamps a low HDR peak to the RTX minimum");
Check(RtxHdrPeak.Resolve(autoPeak: true, manualNits: 1000, hdrExtreme) == AppSettings.MaxRtxHdrMaxLumaNits, "auto-detect clamps a high HDR peak to the RTX maximum");
Check(RtxHdrPeak.Resolve(autoPeak: true, manualNits: 1250, hdrOff) == 1250, "auto-detect falls back to the manual value when HDR is off");
Check(RtxHdrPeak.Resolve(autoPeak: true, manualNits: 1250, hdrNoPeak) == 1250, "auto-detect falls back to the manual value when peak metadata is missing");
Check(RtxHdrPeak.Resolve(autoPeak: true, manualNits: 1250, null) == 1250, "auto-detect falls back to the manual value without a display probe");
Check(RtxHdrPeak.Resolve(autoPeak: false, manualNits: 1250, hdr1400) == 1250, "manual mode ignores the detected display peak");

var v3Default = new AppSettings { RtxHdrMaxLumaNits = AppSettings.DefaultRtxHdrMaxLumaNits, RtxHdrAutoPeak = true };
RtxHdrPeak.MoveToVersion3(v3Default);
Check(v3Default.RtxHdrAutoPeak, "v3 migration keeps auto-detect on for an untouched 1000-nit default");
var v3Custom = new AppSettings { RtxHdrMaxLumaNits = 1400, RtxHdrAutoPeak = true };
RtxHdrPeak.MoveToVersion3(v3Custom);
Check(!v3Custom.RtxHdrAutoPeak && v3Custom.RtxHdrMaxLumaNits == 1400, "v3 migration preserves a previously customized manual peak");

changed.Clear();
var autoSettings = new AppSettings { RtxHdrDefault = true, RtxHdrAutoPeak = true, RtxHdrMaxLumaNits = 1100 };
vm.ApplyRtxDefaults(autoSettings);
Check(vm.EffectiveRtxMaxLumaNits == 1100, "without a display probe the view model uses the fallback peak");
vm.SetDisplay(hdr1400);
Check(vm.EffectiveRtxMaxLumaNits == 1400 && changed.Count == 0, "moving to an HDR display updates the effective peak without toggling bar controls");
vm.SetDisplay(hdrOff);
Check(vm.EffectiveRtxMaxLumaNits == 1100, "turning Windows HDR off reverts to the manual fallback");
autoSettings.RtxHdrAutoPeak = false;
vm.ApplyRtxDefaults(autoSettings);
vm.SetDisplay(hdr1400);
Check(vm.EffectiveRtxMaxLumaNits == 1100, "with auto-detect off, changing displays keeps the manual peak");

// --- Which RTX change needs a new filter chain -----------------------------------------------------
var hdrAt1000 = new RtxRequest(Vsr: true, Hdr: true, MaxLumaNits: 1000);
Check(hdrAt1000.SameFilterAs(hdrAt1000 with { }), "the same request needs no new chain");
Check(!hdrAt1000.SameFilterAs(hdrAt1000 with { MaxLumaNits = 1500 }), "a peak-only change with RTX HDR on needs a new chain");
Check(new RtxRequest(true, false, 1000).SameFilterAs(new RtxRequest(true, false, 1500)), "the peak does not matter while RTX HDR is off");
Check(!hdrAt1000.SameFilterAs(hdrAt1000 with { Vsr = false }), "turning VSR off needs a new chain");
Check(!hdrAt1000.SameFilterAs(hdrAt1000 with { Hdr = false }), "turning RTX HDR off needs a new chain");

// --- Which settings groups a save re-applies ---------------------------------------------------------
var live = new AppSettings { VolumeNormalization = true };
var applied = LiveSettings.Of(live);
live.RtxVsrDefault = !live.RtxVsrDefault;
live.RtxHdrMaxLumaNits = 1500;
live.MaxStreamingBitrateMbps = 4;
Check(LiveSettings.Of(live).ChangedFrom(applied) == LiveSettingGroups.None, "an RTX or quality save re-applies no audio, subtitle, buffer or decoding option");
live.VolumeNormalization = false;
Check(LiveSettings.Of(live).ChangedFrom(applied) == LiveSettingGroups.Audio, "normalization re-applies audio only");
live = new AppSettings();
applied = LiveSettings.Of(live);
Check(!live.BorderlessFullscreen, "full screen keeps growing to the window first until borderless is switched on");
live.BorderlessFullscreen = true;
Check(LiveSettings.Of(live).ChangedFrom(applied) == LiveSettingGroups.None, "switching the full screen version re-applies nothing to mpv; the next full screen uses it");
live = new AppSettings();
applied = LiveSettings.Of(live);
live.AudioPassthrough = true;
Check(LiveSettings.Of(live).ChangedFrom(applied) == LiveSettingGroups.Audio, "passthrough re-applies audio");
live = new AppSettings();
applied = LiveSettings.Of(live);
live.AudioDevice = "wasapi/{device}";
Check(LiveSettings.Of(live).ChangedFrom(applied) == LiveSettingGroups.Audio, "an output device re-applies audio");
live = new AppSettings();
applied = LiveSettings.Of(live);
live.SubtitleTextColor = "#FFFF00";
live.VideoBufferMiB = applied.VideoBufferMiB == 64 ? 128 : 64;
live.HardwareDecoding = !live.HardwareDecoding;
Check(LiveSettings.Of(live).ChangedFrom(applied) == (LiveSettingGroups.SubtitleStyle | LiveSettingGroups.VideoBuffer | LiveSettingGroups.HardwareDecoding),
    "subtitle style, buffer and decoding each re-apply on their own");

// --- A group mpv rejects is not recorded, and is tried again -----------------------------------------
var before = new AppSettings { VolumeNormalization = false };
var start = LiveSettings.Of(before);
var after = new AppSettings { VolumeNormalization = true, HardwareDecoding = !before.HardwareDecoding, SubtitleTextColor = "#FFFF00" };
var attempts = new List<LiveSettingGroups>();
var reported = new List<LiveSettingGroups>();
var result = start.ApplyChanges(LiveSettings.Of(after), group =>
{
    attempts.Add(group);
    if (group == LiveSettingGroups.HardwareDecoding) throw new MpvException("set hwdec: error");
    return group != LiveSettingGroups.Audio;
}, (group, _) => reported.Add(group));
Check(attempts.SequenceEqual([LiveSettingGroups.SubtitleStyle, LiveSettingGroups.Audio, LiveSettingGroups.HardwareDecoding]), "every changed group is attempted, past a failure");
Check(result.SubtitleStyle == LiveSettings.Of(after).SubtitleStyle, "a group that applied is recorded");
Check(result.Audio == start.Audio, "a group whose apply reports failure is not recorded");
Check(result.HardwareDecoding == start.HardwareDecoding && reported.SequenceEqual([LiveSettingGroups.HardwareDecoding]), "a group whose apply throws is reported and not recorded");
attempts.Clear();
var retried = result.ApplyChanges(LiveSettings.Of(after), group => { attempts.Add(group); return true; });
Check(attempts.SequenceEqual([LiveSettingGroups.Audio, LiveSettingGroups.HardwareDecoding]), "the next save tries the failed groups again, and only those");
Check(retried == LiveSettings.Of(after), "once they apply, everything is recorded");

// --- A half-applied group is retried even when the request goes back to the recorded values ---------
var onA = new AppSettings { AudioDevice = "wasapi/{a}", VolumeNormalization = false };
var onB = new AppSettings { AudioDevice = "wasapi/{b}", VolumeNormalization = true };
var recorded = LiveSettings.Of(onA);
var partial = recorded.ApplyChanges(LiveSettings.Of(onB), group => group != LiveSettingGroups.Audio);
Check(partial.Dirty == LiveSettingGroups.Audio, "an audio apply that failed, perhaps after switching to B, marks audio dirty");
attempts.Clear();
var reverted = partial.ApplyChanges(LiveSettings.Of(onA), group => { attempts.Add(group); return true; });
Check(attempts.SequenceEqual([LiveSettingGroups.Audio]), "going back to A and no normalization applies audio again, though it equals the recorded values");
Check(reverted == LiveSettings.Of(onA) && reverted.Dirty == LiveSettingGroups.None, "success records A and clears the dirty mark");
attempts.Clear();
var unrelated = partial.ApplyChanges(LiveSettings.Of(new AppSettings { AudioDevice = "wasapi/{a}", VolumeNormalization = false, SubtitleTextColor = "#FFFF00" }), group => { attempts.Add(group); return group != LiveSettingGroups.Audio; });
Check(attempts.SequenceEqual([LiveSettingGroups.SubtitleStyle, LiveSettingGroups.Audio]) && unrelated.Dirty == LiveSettingGroups.Audio,
    "an unrelated save retries the dirty group, which stays dirty while it fails");

// --- What a link plays as, and what a drop would play ----------------------------------------------
Check(StreamLink.Title(new Uri("https://media.example.com/films/harbor-lights.mp4")) == ("harbor-lights", "media.example.com"), "a file link plays under its name without the extension, the host under it");
Check(StreamLink.Title(new Uri("https://media.example.com/live/channel-4/index.m3u8")) == ("channel-4", "media.example.com"), "a generic file name gives way to the folder above it");
Check(StreamLink.Title(new Uri("https://cdn.example.org/master.m3u8?token=secret")) == ("cdn.example.org", null), "a link that names nothing plays under its host alone, never its query");
Check(StreamLink.Title(new Uri("http://192.0.2.10:8096/live/stream/")) == ("192.0.2.10:8096", null), "every generic folder is skipped, and the port stays with the host");
Check(StreamLink.Title(new Uri("https://media.example.com/films/Harbor%20Lights.mkv")).Title == "Harbor Lights", "the name is unescaped");
var tokenLink = new Uri("https://cdn.example.org/master.m3u8?token=secret");
Check(StreamLink.MediaTitle(new Uri("https://media.example.com/films/harbor-lights.mp4"), "Harbor Lights") == "Harbor Lights", "mpv's media-title replaces the guess");
Check(StreamLink.MediaTitle(new Uri("https://media.example.com/films/harbor-lights.mp4"), "harbor-lights.mp4") is null, "mpv's fallback to the file name is no title");
Check(StreamLink.MediaTitle(tokenLink, "master.m3u8?token=secret") is null && StreamLink.MediaTitle(tokenLink, tokenLink.AbsoluteUri) is null, "a media-title carrying the address or its query is never shown");
Check(StreamLink.MediaTitle(tokenLink, " ") is null, "an empty media-title keeps the guess");
Check(StreamLink.HasCredentials("https://user:pw@media.example.com/a.mp4") && !StreamLink.HasCredentials("rtsp://camera.example.net/live"), "a user name or password gets its own error");
Check(DropPlay.Link(" https://media.example.com/films/harbor-lights.mp4?sig=1#t=5 \r\n") == new DropPlay("https://media.example.com/films/harbor-lights.mp4?sig=1#t=5", "media.example.com/films/harbor-lights.mp4", true),
    "dropped link text plays its full address and shows its host and path only");
Check(DropPlay.Link("https://media.example.com/") is { Name: "media.example.com" }, "a bare host shows as the host");
Check(DropPlay.Link("rtsp://camera.example.net/live") is null && DropPlay.Link("harbor lights") is null && DropPlay.Link("https://user:pw@media.example.com/a.mp4") is null && DropPlay.Link(null) is null,
    "anything that is not a playable link is no drop");
Check(DropPlay.File(@"D:\Videos\Harbor Lights.mkv") == new DropPlay(@"D:\Videos\Harbor Lights.mkv", "Harbor Lights.mkv", false) && DropPlay.File("") is null, "a dropped file shows its file name; one without a path is no drop");
var reads = new DragReads();
var slow = reads.Begin();
reads.End();
Check(!reads.IsCurrent(slow), "a read that finishes after the drag left or dropped does not show the overlay again");
var older = reads.Begin();
var newer = reads.Begin();
Check(!reads.IsCurrent(older) && reads.IsCurrent(newer), "only the newest enter's read applies");

Check(TimeInput.TryParse("83:45", out var typed) && typed == 83 * 60 + 45, "mm:ss may run past 59 minutes");
Check(TimeInput.TryParse(" 1:02:03 ", out typed) && typed == 3723, "hh:mm:ss, with the spaces around it trimmed");
Check(TimeInput.TryParse("90", out typed) && typed == 90, "a bare number is seconds");
Check(!TimeInput.TryParse("1:2:3:4", out _) && !TimeInput.TryParse("", out _) && !TimeInput.TryParse("1:", out _)
    && !TimeInput.TryParse("-5", out _) && !TimeInput.TryParse("1.5", out _) && !TimeInput.TryParse("1 :30", out _), "anything else seeks nowhere");
Check(TimeInput.Target(5000, 3600) == 3600 && TimeInput.Target(30, 0) == 30, "a position past the end seeks to the end; before the duration is known it is taken as typed");
Check(!TimeInput.TryParse("2147483648", out _) && !TimeInput.TryParse("1e3", out _) && !TimeInput.TryParse("NaN", out _), "overflow and floating-point syntax cannot seek");
var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
Check(TimeInput.TryParse("1:30", out typed) && typed == 90 && !TimeInput.TryParse("1,5", out _), "regional number syntax does not change typed times");
System.Globalization.CultureInfo.CurrentCulture = previousCulture;

var upNext = new AppSettings { UpNextLeadSeconds = 45 };
var (server, user, series) = ("https://media.example.com", Guid.NewGuid(), Guid.NewGuid());
var episode = new LightWeaver.Jellyfin.MediaItem { Id = Guid.NewGuid(), Name = "E1", Type = Jellyfin.Sdk.Generated.Models.BaseItemDto_Type.Episode, SeriesId = series };
Check(UpNextLead.For(upNext, server, user, episode) == 45, "a show without its own lead follows Settings");
Check(UpNextPreferences.TryGetShowKey(server, user, series, out var showKey), "a show on a server and user has a key");
UpNextPreferences.SetShowLead(upNext, showKey, 90);
Check(UpNextLead.For(upNext, server, user, episode) == 90, "the show's own lead wins");
Check(UpNextLead.For(upNext, "https://other.example.com", user, episode) == 45 && UpNextLead.For(upNext, server, Guid.NewGuid(), episode) == 45,
    "the show's lead belongs to its server and user");
Check(UpNextLead.For(upNext, server, user, new LightWeaver.Jellyfin.MediaItem { Id = Guid.NewGuid(), Name = "Film", SeriesId = series }) == 45, "a title that is not an episode follows Settings");
UpNextPreferences.SetShowLead(upNext, showKey, null);
Check(UpNextLead.For(upNext, server, user, episode) == 45, "Global puts the show back on Settings");
UpNextPreferences.SetShowLead(upNext, showKey, 900);
Check(UpNextLead.For(upNext, server, user, episode) == 300, "a show's custom lead is bounded at five minutes");
UpNextPreferences.SetShowLead(upNext, showKey, 0);
Check(UpNextLead.For(upNext, server, user, episode) == 5, "a show's custom lead has a five-second minimum");

var dispatcher = new ManualDispatcher();
UiDispatcher.Current = dispatcher;
var countdown = new PlayerViewModel();
var playedNext = 0;
countdown.UpNextPlayRequested += _ => playedNext++;
typeof(PlayerViewModel).GetField("_durationSeconds", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(countdown, 60d);
countdown.SetUpNext(episode, countdownSeconds: 120, leadSeconds: 45);
void Position(double seconds) => typeof(PlayerViewModel).GetMethod("UpdateUpNext", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(countdown, [seconds]);
Position(14.9);
Check(!countdown.UpNextVisible, "the custom lead does not show Up Next before its trigger");
Position(15);
Check(countdown.UpNextVisible && countdown.UpNextHasCountdown, "the custom lead shows Up Next at its trigger");
typeof(PlayerViewModel).GetMethod("HandleUpNextEndReached", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(countdown, null);
for (var i = 0; i < 119; i++) dispatcher.Tick();
Check(playedNext == 0 && countdown.UpNextVisible, "EOF preserves the full 120-second countdown");
dispatcher.Tick();
Check(playedNext == 1 && !countdown.UpNextVisible, "the next episode starts after all 120 countdown seconds");
countdown.SetUpNext(episode, countdownSeconds: 120, autoAdvance: false, leadSeconds: 45);
Position(15);
dispatcher.Tick();
Check(countdown.UpNextVisible && !countdown.UpNextHasCountdown && playedNext == 1, "manual mode uses the lead without auto-advancing");

var deletedNext = new LightWeaver.Jellyfin.MediaItem { Id = Guid.NewGuid(), Name = "Deleted" };
var keptPrevious = new LightWeaver.Jellyfin.MediaItem { Id = Guid.NewGuid(), Name = "Kept" };
var pruned = new PlayerViewModel();
pruned.SetUpNext(deletedNext);
pruned.SetEpisodeNeighbors(true, keptPrevious, deletedNext);
Check(pruned.ForgetItems(new HashSet<Guid> { deletedNext.Id }) && pruned.UpNextTitle == "" && !pruned.CanGoNext && pruned.CanGoPrevious,
    "a deleted Up Next and next episode are dropped, the previous episode stays");
Check(!pruned.ForgetItems(new HashSet<Guid> { Guid.NewGuid() }), "an unrelated deletion leaves Up Next alone");
var queue = new PlayQueue();
queue.Set([keptPrevious, episode, deletedNext, new LightWeaver.Jellyfin.MediaItem { Id = Guid.NewGuid(), Name = "Kept" }], 1);
queue.RemoveAll(new HashSet<Guid> { keptPrevious.Id, deletedNext.Id, episode.Id });
Check(queue.Count == 2 && queue.CurrentIndex == 0 && queue.Current == episode && queue.PeekNext()?.Name == "Kept",
    "deleted queue entries leave, the playing one stays current");
var deletedPlaying = new LightWeaver.Jellyfin.MediaItem { Id = Guid.NewGuid(), Name = "Playing, then deleted" };
var following = new LightWeaver.Jellyfin.MediaItem { Id = Guid.NewGuid(), Name = "Following" };
var advancing = new PlayQueue();
advancing.Set([deletedPlaying, following]);
advancing.RemoveAll(new HashSet<Guid> { deletedPlaying.Id });
Check(advancing.Current == deletedPlaying, "the deleted title keeps playing");
advancing.MoveNext();
advancing.RemoveAll(new HashSet<Guid> { deletedPlaying.Id });
Check(advancing.Current == following && advancing.PeekPrevious() is null && advancing.Count == 1,
    "once the next title starts, Previous cannot reach the deleted one");
var growing = new PlayerViewModel();
growing.SetKnownDuration(5400);
Check(growing.DurationSeconds == 5400, "a download still being written shows the title's full length");
growing.SetKnownDuration(60);
Check(growing.DurationSeconds == 5400, "a shorter known length never shortens the timeline");
growing.ResetFileGeometry();
Check(growing.DurationSeconds == 0, "the next file starts without the previous file's length");
var limited = new PlayerViewModel();
var asked = new List<double>();
limited.SeekLimit = target => { asked.Add(target); return target > 100; };
limited.Seek(50);
limited.Seek(200);
limited.JumpForward();
limited.JumpBack();
Check(asked.SequenceEqual([50d, 200d, 15d]), "seeks, chapter-style jumps and forward skips ask the limit; backward skips do not");

var fresh = new AppSettings();
Check(fresh.SkipBackwardSeconds == 15 && fresh.SkipForwardSeconds == 15 && fresh.LargeSkipSeconds == 30, "both skips start at 15 s and the Ctrl jump at 30 s");
fresh.SkipForwardSeconds = 0;
fresh.SkipBackwardSeconds = 100;
Check(fresh.SkipForwardSeconds == 1 && fresh.SkipBackwardSeconds == 99, "a typed skip stays within 1 to 99 s, so it fits the icon");
fresh.LargeSkipSeconds = 0;
var lowLarge = fresh.LargeSkipSeconds;
fresh.LargeSkipSeconds = 1000;
Check(lowLarge == 1 && fresh.LargeSkipSeconds == 600, "the large jump stays within 1 to 600 s");
var untouched = new AppSettings { SkipBackwardSeconds = 10, SkipForwardSeconds = 10, LargeSkipSeconds = 30 };
SkipPreferences.MoveToVersion2(untouched);
Check(untouched.SkipBackwardSeconds == 15 && untouched.SkipForwardSeconds == 15 && untouched.LargeSkipSeconds == 30, "skips still at the old defaults move to 15 s");
var chosen = new AppSettings { SkipBackwardSeconds = 5, SkipForwardSeconds = 10, LargeSkipSeconds = 60 };
SkipPreferences.MoveToVersion2(chosen);
Check(chosen.SkipBackwardSeconds == 5 && chosen.SkipForwardSeconds == 60 && chosen.LargeSkipSeconds == 60, "a chosen back skip and large jump stay, and the forward button keeps the value it had");

static MpvTrack Sub(int id, string? lang, string? title, bool forced = false) => new(id, "sub", title, lang, false, false, forced);
List<MpvTrack> nextFile = [Sub(1, "eng", "Signs", forced: true), Sub(2, "eng", null), Sub(3, "eng", "English (SDH)"), Sub(4, null, "Deutsch")];
Check(new SubtitleCarryOver(false, "en", "English (SDH)", false).Match(nextFile)?.Id == 3, "language and title find SDH, not the first English track");
Check(new SubtitleCarryOver(false, "eng", "Full", false).Match(nextFile)?.Id == 2, "without the title, the same language and forced flag");
Check(new SubtitleCarryOver(false, "eng", "Signs", true).Match(nextFile)?.Id == 1, "a forced track finds the forced one");
Check(new SubtitleCarryOver(false, "ger", "Deutsch", false).Match(nextFile)?.Id == 4, "a track that names no language is found by its title");
Check(new SubtitleCarryOver(false, "jpn", null, false).Match(nextFile) is null, "no counterpart leaves the file's own choice");
Check(SubtitleCarryOver.From(new SubtitleSelectionRequest(3, null, true, null, null, false)).Off, "Off is carried too");
var sdh = new SubtitleCarryOver(false, "eng", "English (SDH)", false);
Check(sdh.Match([Sub(9, "eng", null)])?.Id == 9 && sdh.Match([Sub(9, "eng", null), Sub(17, "eng", "English (SDH)")])?.Id == 17,
    "a late exact external subtitle supersedes the earlier language fallback");
var exactRequest = new SubtitleSelectionRequest(8, 17, false, "eng", "English (SDH)", false);
Check(SubtitleCarryOver.MatchExact(exactRequest, 8, [Sub(17, "eng", "English (SDH)")])?.Id == 17,
    "the current generation keeps its exact chosen track");
Check(SubtitleCarryOver.MatchExact(exactRequest, 9, [Sub(17, "eng", "English (SDH)")]) is null
    && SubtitleCarryOver.MatchExact(exactRequest, 8, [Sub(17, "eng", "English")]) is null
    && SubtitleCarryOver.MatchExact(exactRequest, 8, [Sub(17, "eng", "English (SDH)", forced: true)]) is null,
    "a reused id from another generation or descriptor cannot acknowledge current intent");
List<MediaStreamChoice> sourceSubs =
[
    new(21, 0, "Signs", "eng", "Signs", false, false, true),
    new(33, -1, "English (SDH)", "eng", "English (SDH)", false, true),
    new(40, 1, "English", "eng", "English", false, false),
];
Check(sdh.MatchSource(sourceSubs)?.Index == 33 && new SubtitleCarryOver(false, "eng", "Signs", true).MatchSource(sourceSubs)?.Index == 21,
    "negotiation resolves external and forced subtitles to the new source's stream indices");
Check(new SubtitleCarryOver(true, "eng", "English", false).MatchSource(sourceSubs) is null,
    "Off cannot resolve to an enabled source track");

var subtitleDispatcher = new ManualDispatcher();
var submitted = new List<ulong>();
var aborted = new List<ulong>();
var subtitleRequests = new SubtitleLoadRequests(subtitleDispatcher, (id, _) => { submitted.Add(id); return 0; }, aborted.Add);
var slowSubtitle = subtitleRequests.Start("sub-add", "slow.vtt");
var fastSubtitle = subtitleRequests.Start("sub-add", "fast.vtt");
Check(!slowSubtitle.IsCompleted && !fastSubtitle.IsCompleted && submitted.Count == 2,
    "subtitle requests return immediately and a slow load does not hold up another");
subtitleRequests.Complete(submitted[1], true);
Check(await fastSubtitle && !slowSubtitle.IsCompleted, "out-of-order subtitle replies complete only the matching request");
subtitleRequests.Complete(submitted[0], false);
Check(!await slowSubtitle, "HTTP and decoder failures leave a subtitle unavailable");
var abandoned = subtitleRequests.Start("sub-add", "old.vtt");
var oldId = submitted[^1];
subtitleRequests.CancelAll();
var currentSubtitle = subtitleRequests.Start("sub-add", "new.vtt");
subtitleRequests.Complete(oldId, true);
Check(!await abandoned && aborted.Contains(oldId) && !currentSubtitle.IsCompleted,
    "stop or replacement cancels the old request and its late reply cannot finish the new one");
subtitleDispatcher.Tick();
Check(!await currentSubtitle && aborted.Contains(submitted[^1]), "a stalled subtitle is aborted after its deadline");
subtitleRequests.Complete(submitted[^1], true);
Check(!await currentSubtitle, "a late success cannot reverse a timeout");
var rejectedRequests = new SubtitleLoadRequests(subtitleDispatcher, (_, _) => -1, _ => throw new Exception("nothing was queued"));
Check(!await rejectedRequests.Start("sub-add", "rejected.vtt"), "submission failure completes without waiting for a reply");
var availability = new PlayerViewModel();
availability.ResetExternalSubtitles(loading: true);
Check(availability.ExternalSubtitleStatus.Contains("not available yet", StringComparison.Ordinal), "subtitle metadata still loading has an unavailable status");
availability.SetExternalSubtitles([new("first.vtt", "English", "eng"), new("second.vtt", "Deutsch", "deu")]);
Check(availability.UnavailableSubtitles.Count == 2 && availability.UnavailableSubtitles.All(s => !s.Failed)
    && availability.UnavailableSubtitles[0].Display == "English \u00b7 Not available yet", "external rows start unavailable until native completion");
availability.CompleteExternalSubtitle("first.vtt", true);
availability.CompleteExternalSubtitle("second.vtt", false);
Check(availability.UnavailableSubtitles.Count == 1 && availability.UnavailableSubtitles[0].Failed
    && availability.UnavailableSubtitles[0].Display == "Deutsch \u00b7 Not available", "a ready subtitle leaves the disabled list while a failed one stays unavailable");
var toLoad = availability.SetExternalSubtitles([new("vobsub.vtt", "1", null, IsText: false), new("english.vtt", null, "eng"), new("english.vtt", null, "eng")]);
Check(toLoad.Count == 1 && toLoad[0].Url == "english.vtt" && availability.UnavailableSubtitles.Count == 2
    && availability.UnavailableSubtitles[0] is { Failed: true, Display: "1 · Not available" } && !availability.UnavailableSubtitles[1].Failed,
    "an image subtitle is listed as not available and never requested, and a repeated URL loads once");
availability.ResetExternalSubtitles();
availability.CompleteExternalSubtitle("second.vtt", false);
Check(availability.UnavailableSubtitles.Count == 0 && availability.ExternalSubtitleStatus == "", "a new playback clears unavailable rows and ignores missing completions");

// --- Windows stays awake while video plays, and only then -------------------------------------------
var power = new CountingPowerRequest();
var keepAwake = new KeepAwake(power);
keepAwake.Hold(true);
keepAwake.Hold(true);
Check(keepAwake.IsHeld && power.Count == 1, "playing holds the request once, however often mpv repeats it");
keepAwake.Hold(false);
keepAwake.Hold(false);
Check(!keepAwake.IsHeld && power.Count == 0, "pausing releases the request once");
power.Refuse = true;
keepAwake.Hold(true);
Check(!keepAwake.IsHeld, "a request Windows refused is not counted as held");
power.Refuse = false;
keepAwake.Hold(true);
Check(keepAwake.IsHeld && power.Count == 1, "the next play asks again");
keepAwake.Dispose();
Check(power.Count == 0 && power.Disposed, "closing the player while playing releases and closes the request");
keepAwake.Hold(true);
Check(power.Count == 0, "a closed player never holds Windows awake again");

Console.WriteLine($"PlayerSettings: {checks} checks passed");

sealed class CountingPowerRequest : IPowerRequest
{
    public int Count { get; private set; }
    public bool Refuse { get; set; }
    public bool Disposed { get; private set; }
    public bool Set()
    {
        if (Refuse) return false;
        Count++;
        return true;
    }
    public void Clear() => Count--;
    public void Dispose() => Disposed = true;
}

sealed class ManualDispatcher : IUiDispatcher
{
    private readonly List<ManualTimer> _timers = [];
    public bool HasThreadAccess => true;
    public void Post(Action action) => action();
    public IUiTimer CreateTimer(TimeSpan interval, Action tick, bool urgent = false)
    {
        var timer = new ManualTimer(interval, tick);
        _timers.Add(timer);
        return timer;
    }
    public void Tick()
    {
        foreach (var timer in _timers.ToList()) timer.Tick();
    }
}

sealed class ManualTimer(TimeSpan interval, Action tick) : IUiTimer
{
    private bool _running;
    public TimeSpan Interval { get; set; } = interval;
    public void Start() => _running = true;
    public void Stop() => _running = false;
    public void Tick() { if (_running) tick(); }
}
