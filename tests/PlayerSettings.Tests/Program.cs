using LightWeaver.Localization;
using LightWeaver.Player;
using LightWeaver.Settings;
using LightWeaver.ViewModels;
using LightWeaver.Jellyfin;
using LightWeaver.Threading;
using System.Reflection;

var settingsRoot = Path.Combine(Path.GetTempPath(), "lw-windows-settings-" + Guid.NewGuid().ToString("N"));
Environment.SetEnvironmentVariable("LIGHTWEAVER_TEST_APPDATA_ROOT", settingsRoot);
if (!string.Equals(LightWeaver.AppPaths.Root, Path.GetFullPath(settingsRoot), StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("The settings test requires an isolated Debug app-data directory.");
LightWeaver.WindowsPlatform.Configure();

L.Initialize("en");
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
    checks++;
}

Directory.CreateDirectory(settingsRoot);
var settingsFile = Path.Combine(settingsRoot, "settings.json");
File.WriteAllText(settingsFile,
    """{"SettingsVersion":2,"UiZoom":1.5,"RtxHdrMaxLumaNits":1400,"KeyBindings":{"Next":"N"}}""");
var upgraded = SettingsStore.Load<WindowsAppSettings>();
Check(upgraded.SettingsVersion == 3 && !upgraded.RtxHdrAutoPeak && upgraded.RtxHdrMaxLumaNits == 1400,
    "the Windows HDR migration preserves an existing manual peak");
Check(upgraded.UiZoom == 1.5 && upgraded.KeyBindings["Next"] == "N"
    && SettingsStore.Load<WindowsAppSettings>().KeyBindings["Next"] == "N",
    "Windows settings keep their saved names and values across the migration");

var v3Default = new WindowsAppSettings { RtxHdrMaxLumaNits = WindowsAppSettings.DefaultRtxHdrMaxLumaNits, RtxHdrAutoPeak = true };
RtxHdrPeak.MoveToVersion3(v3Default);
Check(v3Default.RtxHdrAutoPeak, "v3 migration keeps auto-detect on for an untouched 1000-nit default");
var v3Custom = new WindowsAppSettings { RtxHdrMaxLumaNits = 1400, RtxHdrAutoPeak = true };
RtxHdrPeak.MoveToVersion3(v3Custom);
Check(!v3Custom.RtxHdrAutoPeak && v3Custom.RtxHdrMaxLumaNits == 1400, "v3 migration preserves a previously customized manual peak");

// --- Which RTX change needs a new filter chain -----------------------------------------------------
var hdrAt1000 = new RtxRequest(Vsr: true, Hdr: true, MaxLumaNits: 1000);
Check(hdrAt1000.SameFilterAs(hdrAt1000 with { }), "the same request needs no new chain");
Check(!hdrAt1000.SameFilterAs(hdrAt1000 with { MaxLumaNits = 1500 }), "a peak-only change with RTX HDR on needs a new chain");
Check(new RtxRequest(true, false, 1000).SameFilterAs(new RtxRequest(true, false, 1500)), "the peak does not matter while RTX HDR is off");
Check(!hdrAt1000.SameFilterAs(hdrAt1000 with { Vsr = false }), "turning VSR off needs a new chain");
Check(!hdrAt1000.SameFilterAs(hdrAt1000 with { Hdr = false }), "turning RTX HDR off needs a new chain");

// --- A group mpv rejects is not recorded, and is tried again -----------------------------------------
var before = new WindowsAppSettings { VolumeNormalization = false };
var start = LiveSettings.Of(before);
var after = new WindowsAppSettings { VolumeNormalization = true, HardwareDecoding = !before.HardwareDecoding, SubtitleTextColor = "#FFFF00" };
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
var onA = new WindowsAppSettings { AudioDevice = "wasapi/{a}", VolumeNormalization = false };
var onB = new WindowsAppSettings { AudioDevice = "wasapi/{b}", VolumeNormalization = true };
var recorded = LiveSettings.Of(onA);
var partial = recorded.ApplyChanges(LiveSettings.Of(onB), group => group != LiveSettingGroups.Audio);
Check(partial.Dirty == LiveSettingGroups.Audio, "an audio apply that failed, perhaps after switching to B, marks audio dirty");
attempts.Clear();
var reverted = partial.ApplyChanges(LiveSettings.Of(onA), group => { attempts.Add(group); return true; });
Check(attempts.SequenceEqual([LiveSettingGroups.Audio]), "going back to A and no normalization applies audio again, though it equals the recorded values");
Check(reverted == LiveSettings.Of(onA) && reverted.Dirty == LiveSettingGroups.None, "success records A and clears the dirty mark");
attempts.Clear();
var unrelated = partial.ApplyChanges(LiveSettings.Of(new WindowsAppSettings { AudioDevice = "wasapi/{a}", VolumeNormalization = false, SubtitleTextColor = "#FFFF00" }), group => { attempts.Add(group); return group != LiveSettingGroups.Audio; });
Check(attempts.SequenceEqual([LiveSettingGroups.SubtitleStyle, LiveSettingGroups.Audio]) && unrelated.Dirty == LiveSettingGroups.Audio,
    "an unrelated save retries the dirty group, which stays dirty while it fails");

Check(StreamLink.Title(new Uri("https://cdn.example.org/master.m3u8?token=secret")) == ("cdn.example.org", null), "a link that names nothing plays under its host alone, never its query");
var tokenLink = new Uri("https://cdn.example.org/master.m3u8?token=secret");
Check(StreamLink.MediaTitle(tokenLink, "master.m3u8?token=secret") is null && StreamLink.MediaTitle(tokenLink, tokenLink.AbsoluteUri) is null, "a media-title carrying the address or its query is never shown");

var untouched = new WindowsAppSettings { SkipBackwardSeconds = 10, SkipForwardSeconds = 10, LargeSkipSeconds = 30 };
SkipPreferences.MoveToVersion2(untouched);
Check(untouched.SkipBackwardSeconds == 15 && untouched.SkipForwardSeconds == 15 && untouched.LargeSkipSeconds == 30, "skips still at the old defaults move to 15 s");
var chosen = new WindowsAppSettings { SkipBackwardSeconds = 5, SkipForwardSeconds = 10, LargeSkipSeconds = 60 };
SkipPreferences.MoveToVersion2(chosen);
Check(chosen.SkipBackwardSeconds == 5 && chosen.SkipForwardSeconds == 60 && chosen.LargeSkipSeconds == 60, "a chosen back skip and large jump stay, and the forward button keeps the value it had");

static MpvTrack Sub(int id, string? lang, string? title, bool forced = false) => new(id, "sub", title, lang, false, false, forced);
List<MpvTrack> nextFile = [Sub(1, "eng", "Signs", forced: true), Sub(2, "eng", null), Sub(3, "eng", "English (SDH)"), Sub(4, null, "Deutsch")];
Check(new SubtitleCarryOver(false, "en", "English (SDH)", false).Match(nextFile)?.Id == 3, "language and title find SDH, not the first English track");
Check(new SubtitleCarryOver(false, "eng", "Full", false).Match(nextFile)?.Id == 2, "without the title, the same language and forced flag");
Check(new SubtitleCarryOver(false, "eng", "Signs", true).Match(nextFile)?.Id == 1, "a forced track finds the forced one");
Check(new SubtitleCarryOver(false, "ger", "Deutsch", false).Match(nextFile)?.Id == 4, "a track that names no language is found by its title");
Check(new SubtitleCarryOver(false, "jpn", null, false).Match(nextFile) is null, "no counterpart leaves the file's own choice");
Check(SubtitleSelection.From(new SubtitleSelectionRequest(3, null, true, null, null, false)).Off, "Off is carried too");
var sdh = new SubtitleCarryOver(false, "eng", "English (SDH)", false);
Check(sdh.Match([Sub(9, "eng", null)])?.Id == 9 && sdh.Match([Sub(9, "eng", null), Sub(17, "eng", "English (SDH)")])?.Id == 17,
    "a late exact external subtitle supersedes the earlier language fallback");
var exactRequest = new SubtitleSelectionRequest(8, 17, false, "eng", "English (SDH)", false);
Check(SubtitleSelection.MatchExact(exactRequest, 8, [Sub(17, "eng", "English (SDH)")])?.Id == 17,
    "the current generation keeps its exact chosen track");
Check(SubtitleSelection.MatchExact(exactRequest, 9, [Sub(17, "eng", "English (SDH)")]) is null
    && SubtitleSelection.MatchExact(exactRequest, 8, [Sub(17, "eng", "English")]) is null
    && SubtitleSelection.MatchExact(exactRequest, 8, [Sub(17, "eng", "English (SDH)", forced: true)]) is null,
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
