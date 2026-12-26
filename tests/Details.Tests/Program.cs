using Jellyfin.Sdk.Generated.Models;
using LightWeaver.Details;
using LightWeaver.Jellyfin;
using LightWeaver.Localization;
using LightWeaver.Player;
using LightWeaver.ViewModels;

L.Initialize("en");
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
    checks++;
}

const long Minute = TimeSpan.TicksPerMinute;
MediaItem Item(BaseItemDto_Type type, string name = "Title") => new() { Id = Guid.NewGuid(), Name = name, Type = type };
MediaItem Episode(int number, bool played = false, long position = 0, Guid? seasonId = null) => new()
{
    Id = Guid.NewGuid(), Name = "Episode " + number, Type = BaseItemDto_Type.Episode, ParentIndexNumber = 1, IndexNumber = number,
    Played = played, ResumePositionTicks = position, SeasonId = seasonId,
};
MediaStreamChoice Stream(int index, string? language, bool isDefault = false) => new(index, index, language ?? "Unknown", language, null, isDefault, false);

// --- The preview's shape ---------------------------------------------------------------------------
bool Close(double? value, double expected) => value is { } v && Math.Abs(v - expected) < 1e-9;
Check(Close(DetailModel.KnownAspect(1920, 1080, null), 16.0 / 9), "the stored size gives the video's shape");
Check(DetailModel.KnownAspect(null, null, null) is null && DetailModel.KnownAspect(1920, null, null) is null, "no size, no shape");
Check(DetailModel.KnownAspect(1920, 0, null) is null && DetailModel.KnownAspect(0, 1080, null) is null, "a zero size is ignored");
Check(Close(DetailModel.KnownAspect(720, 576, "16:9"), 16.0 / 9), "an anamorphic PAL source takes Jellyfin's 16:9, not its 1.25:1 storage");
Check(Close(DetailModel.KnownAspect(720, 480, "4:3"), 4.0 / 3), "an NTSC 4:3 source takes 4:3, not its 1.5:1 storage");
Check(DetailModel.KnownAspect(720, 576, null) is null && DetailModel.KnownAspect(704, 480, null) is null, "a DVD frame without a display aspect is unknown, not 1.25:1 or 1.47:1");
Check(Close(DetailModel.KnownAspect(1440, 1080, "16:9"), 16.0 / 9), "an anamorphic HD source takes 16:9");
Check(Close(DetailModel.KnownAspect(1920, 804, "2.40:1"), 1920.0 / 804), "a square-pixel source keeps its exact shape over Jellyfin's rounded 2.40:1");
Check(Close(DetailModel.KnownAspect(1920, 1080, "1.78:1"), 16.0 / 9), "a rounded display aspect does not round the shape");
Check(Close(DetailModel.KnownAspect(1920, 1080, "0:1"), 16.0 / 9) && Close(DetailModel.KnownAspect(1920, 1080, "wide"), 16.0 / 9)
    && Close(DetailModel.KnownAspect(1920, 1080, "16:9:1"), 16.0 / 9), "a malformed display aspect falls back to the size");
Check(Close(DetailModel.KnownAspect(null, null, "2.35:1"), 2.35) && Close(DetailModel.KnownAspect(null, null, "1.85"), 1.85), "a display aspect alone gives the shape");

// --- Subtitles stay on the shown part of the buffer -----------------------------------------------
SubtitlePlacement Placed(double width, double height, double aspect, int basePosition = 100)
    => SubtitlePlacement.For(SurfaceFit.Of(width, height, 3840, 2160, aspect), height, 3840, 2160, aspect, basePosition);
Check(Placed(1296, 648, 2.0) == new SubtitlePlacement(false, 100),
    "a 2:1 preview crops the whole band of a 16:9 buffer, so subtitles, top and bottom, sit on the picture: " + Placed(1296, 648, 2.0));
Check(Placed(1296, 648, 2.0, 80).Position == 80, "and the user's position is taken across the picture");
Check(Placed(3840, 2160, 2.39) == new SubtitlePlacement(true, 100) && Placed(3840, 2160, 2.39, 80) == new SubtitlePlacement(true, 80),
    "on a surface of the buffer's shape subtitles keep mpv's own place in the band, at the user's position");
var wideWindow = Placed(1920, 1032, 2.39);
Check(wideWindow.UseMargins && wideWindow.Position == 97.8,
    "a window a little wider than the display crops less of the band than the margin: subtitles stay in it, lifted onto the shown part: " + wideWindow);
Check(Placed(1920, 1032, 2.39, 50).Position == 50, "half way down the shown part is half way down the buffer here, as the crop is even");
var authored = SubtitlePlacement.For(SurfaceFit.Of(1920, 1032, 3840, 2160, 2.39), 1032, 3840, 2160, 2.39, 100, authoredMargins: true);
Check(authored == new SubtitlePlacement(false, 100),
    "an ASS track sets its own margins, which may be smaller than the 48 cropped rows, so the same shallow crop puts it on the picture: " + authored);
Check(SubtitlePlacement.For(SurfaceFit.Of(1920, 1080, 3840, 2160, 2.39), 1080, 3840, 2160, 2.39, 100, authoredMargins: true).UseMargins,
    "an ASS track on a surface of the buffer's shape keeps the bands");
Check(!SubtitlePlacement.For(SurfaceFit.Of(3840, 2158, 3840, 2160, 2.39), 2158, 3840, 2160, 2.39, 100, authoredMargins: true).UseMargins,
    "one physical row cropped at each edge is a crop for an ASS track");
Check(SubtitlePlacement.HasAuthoredMargins([new MpvTrack(1, "sub", null, null, true, false, false, "ass"), new MpvTrack(2, "sub", null, null, false, false, false, "subrip")])
    && !SubtitlePlacement.HasAuthoredMargins([new MpvTrack(1, "sub", null, null, false, false, false, "ass"), new MpvTrack(2, "sub", null, null, true, false, false, "subrip")]),
    "only the selected subtitle track's format counts");
Check(Placed(800, 600, 4.0 / 3) == new SubtitlePlacement(true, 100), "a surface cropping the buffer only at the sides leaves subtitles where they are");
Check(SubtitlePlacement.Uncropped(130).Position == 100, "a position past the bottom would put subtitles under the shown edge, so it stops there");

var card = new LayerRect(312, 540, 160, 240);
var window = new LayerRect(0, 0, 1920, 1032);

var preview = new LayerRect(16, 68, 1180, 664);

bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

var poster = new LayerContent(2.0 / 3);

var videoShape = new LayerContent(16.0 / 9);

var tallWindow = new LayerRect(0, 0, 1920, 1200);
var widePreview = new LayerRect(16, 68, 1120, 630);

var times = LayerMotion.SampleTimes(0);
Check(times.Count == LayerMotion.Samples + 1 && times[0] == 0 && times[^1] == 1, "keyframes run from the start to exactly the end");
var rest = LayerMotion.SampleTimes(0.6, 4);
Check(rest.Count == 5 && Near(rest[0], 0.6) && Near(rest[2], 0.8) && rest[^1] == 1, "a retarget samples only the time left");
var samples = times.Select(t => LayerMotion.At(card, window, t)).ToList();
var worst = 0.0;
for (var i = 0; i + 1 < times.Count; i++)
    for (var j = 1; j < 8; j++)
    {
        var t = times[i] + (times[i + 1] - times[i]) * j / 8;
        var k = j / 8.0;
        var linear = samples[i].Width + (samples[i + 1].Width - samples[i].Width) * k;
        worst = Math.Max(worst, Math.Abs(linear - LayerMotion.At(card, window, t).Width));
    }
Check(worst < 0.5, $"between keyframes the compositor's straight line is within {worst:0.00} px of the curve");

// --- Retargeting at any moment: every plan is one the compositor takes -----------------------------
bool CompositionKeys(MotionPlan plan)
{
    var keys = plan.Keys;
    var increasing = Enumerable.Range(1, keys.Count - 1).All(i => keys[i] > keys[i - 1]);
    return keys.Count == plan.Times.Count && keys.Count >= 2 && keys[0] == 0 && keys[^1] == 1 && increasing
        && keys.All(float.IsFinite) && plan.Times.All(double.IsFinite) && plan.Times[^1] == 1
        && plan.Remaining >= TimeSpan.FromMilliseconds(1) && plan.Remaining >= LayerMotion.SnapBelow;
}
var fromStart = LayerMotion.Plan(0, LayerMotion.Duration)!;
Check(CompositionKeys(fromStart) && fromStart.Keys.Count == LayerMotion.Samples + 1 && fromStart.Remaining == LayerMotion.Duration && fromStart.Times[0] == 0,
    "the first run: 61 keys from 0 to 1 over the whole 180 ms");
var halfway = LayerMotion.Plan(0.5, LayerMotion.Duration)!;
Check(CompositionKeys(halfway) && halfway.Remaining == TimeSpan.FromMilliseconds(90) && Near(halfway.Times[0], 0.5) && halfway.Times[^1] == 1,
    "a retarget mid-way: keys still from 0 to 1, over the 90 ms left, sampling from where it is");
Check(LayerMotion.Plan(-0.2, LayerMotion.Duration) is { } early && CompositionKeys(early) && early.Remaining == LayerMotion.Duration,
    "a retarget before it starts runs the whole animation");
var lastFrame = 1 - LayerMotion.SnapBelow / LayerMotion.Duration;
Check(LayerMotion.Plan(lastFrame - 0.01, LayerMotion.Duration) is { } late && CompositionKeys(late),
    "a retarget with just over a frame left still animates, with valid keys");
Check(LayerMotion.Plan(lastFrame + 0.01, LayerMotion.Duration) is null && LayerMotion.Plan(0.999, LayerMotion.Duration) is null,
    "less than a frame left: no animation, the end state is set at once");
var stalled = (57.6 + 185.6) / LayerMotion.Duration.TotalMilliseconds;
Check(LayerMotion.Plan(stalled, LayerMotion.Duration) is null, "a shrink started before a 185 ms window change has nothing left to animate when the UI thread comes back, which is why it waits for the window");
Check(LayerMotion.Plan(1, LayerMotion.Duration) is null && LayerMotion.Plan(1.7, LayerMotion.Duration) is null,
    "after the 180 ms but before it lands (the crash: 61 keys all at 1 over 1 ms): it snaps instead");
Check(LayerMotion.Plan(double.NaN, LayerMotion.Duration) is null, "a time that is not a number snaps too");
var everyPlan = true;
for (var step = 0; step <= 1000; step++)
    if (LayerMotion.Plan(step / 1000.0, LayerMotion.Duration) is { } any) everyPlan &= CompositionKeys(any);
Check(everyPlan, "every retarget moment gives strictly increasing keys from 0 to 1, finite times and at least a frame's duration");

Check(new LayerRect(0, 0, 10, 10).IsUsable, "a rect with a size is usable");
Check(!new LayerRect(0, 0, 0, 10).IsUsable && !new LayerRect(0, 0, 10, -1).IsUsable && !new LayerRect(double.NaN, 0, 10, 10).IsUsable
    && !new LayerRect(0, 0, double.PositiveInfinity, 10).IsUsable, "a zero-size, negative, NaN or infinite rect from a window between sizes is not");

var shapes = new[] { poster, videoShape, LayerContent.Stretched, new LayerContent(16.0 / 9, Covers: true), new LayerContent(0) };
var pairs = new[] { (card, window), (window, preview), (tallWindow, widePreview), (new LayerRect(5, 5, 1, 1), window), (window, new LayerRect(0, 0, 1, 1)) };
var everyFrame = true;
foreach (var (a, b) in pairs)
    foreach (var shape in shapes)
        foreach (var startT in new[] { 0, 0.3, 0.9 })
            foreach (var t in LayerMotion.Plan(startT, LayerMotion.Duration)!.Times)
                everyFrame &= LayerMotion.Frame(LayerMotion.At(a, b, t), b, shape, 8).IsValid;
Check(everyFrame, "every keyframe of every grow and shrink, from any retarget moment, has finite values, a positive scale and clip, and corners within the clip");
var roundest = LayerMotion.Frame(new LayerRect(0, 0, 10, 6), window, LayerContent.Stretched, 8);
Check(roundest.IsValid && Near(roundest.RadiusX * roundest.ScaleX, 5) && Near(roundest.RadiusY * roundest.ScaleY, 3),
    "an 8 px radius on a 10x6 rect is held at half of it on screen");
Check(LayerMotion.Frame(card, window, poster, double.NaN) is { RadiusX: 0, RadiusY: 0 } nanCorners && nanCorners.IsValid
    && LayerMotion.Frame(card, window, poster, -4) is { RadiusX: 0 } negative && negative.IsValid, "a NaN or negative radius draws square corners");
Check(!new LayerFrame(1, 1, 0, 0, 0, 0, 10, 10, 6, 1).IsValid && !new LayerFrame(1, double.NaN, 0, 0, 0, 0, 10, 10, 1, 1).IsValid
    && !new LayerFrame(1, 1, 0, 0, 5, 0, 5, 10, 0, 0).IsValid, "a corner past half the clip, a NaN or an empty clip is not valid");

// --- Full screen without a presenter switch -------------------------------------------------------
const long OverlappedWindow = 0x00CF0000, ClipChildren = 0x02000000, Minimize = 0x20000000;
var maximized = OverlappedWindow | FullscreenStyle.Visible | FullscreenStyle.Maximize | ClipChildren;
var borderless = FullscreenStyle.Borderless(maximized);
Check(FullscreenStyle.Frame == FullscreenStyle.ThickFrame, "full screen takes off only the sizing border");
Check((borderless & FullscreenStyle.ThickFrame) == 0, "full screen has no sizing frame");
Check((borderless & (FullscreenStyle.Caption | FullscreenStyle.SystemMenu | FullscreenStyle.MinimizeBox | FullscreenStyle.MaximizeBox))
    == (FullscreenStyle.Caption | FullscreenStyle.SystemMenu | FullscreenStyle.MinimizeBox | FullscreenStyle.MaximizeBox),
    "but keeps the caption and its buttons' bits, so the Windows App SDK keeps its caption buttons window");
Check(borderless == ((OverlappedWindow & ~FullscreenStyle.ThickFrame) | FullscreenStyle.Visible | ClipChildren), "and is not maximized, which Windows keeps the taskbar over, but keeps visible and clipping");
Check(FullscreenStyle.Restored(borderless, maximized) == maximized, "leaving puts the exact style back: maximized again");
var restored = OverlappedWindow | FullscreenStyle.Visible;
Check(FullscreenStyle.Restored(FullscreenStyle.Borderless(restored), restored) == restored, "a restored window leaves restored");
var minimizedMeanwhile = borderless | Minimize;
Check(FullscreenStyle.Restored(minimizedMeanwhile, maximized) == ((maximized & ~FullscreenStyle.Maximize) | Minimize), "a window minimized in full screen gets its frame back and stays minimized, not also maximized");

Check(FullscreenStyle.Exit(minimizedNow: false, restored) == FullscreenExit.MoveBack, "a restored or snapped window goes back to its exact rect in one move");
Check(FullscreenStyle.Exit(minimizedNow: false, maximized) == FullscreenExit.Remaximize, "a maximized window goes back maximized at its exact rect, with its restored rect");
Check(FullscreenStyle.Exit(minimizedNow: true, restored) == FullscreenExit.SavedPlacement && FullscreenStyle.Exit(true, maximized) == FullscreenExit.SavedPlacement,
    "minimized in full screen: the saved placement goes back, so restoring later is not monitor-sized");
Check(FullscreenStyle.MinimizedPlacementFlags(maximized) == FullscreenStyle.RestoreToMaximized && FullscreenStyle.MinimizedPlacementFlags(restored) == 0,
    "and a window that was maximized restores maximized");
const uint NoZOrder = 0x0004, NoActivate = 0x0010;
Check(FullscreenStyle.FillingFlags(FullscreenStyle.NoMove | FullscreenStyle.NoSize | NoZOrder | NoActivate) == (NoZOrder | NoActivate),
    "a move of the content in full screen always takes the window's whole client area, whatever it meant to keep");
Check(FullscreenStyle.HiddenFlags(FullscreenStyle.ShowWindow | FullscreenStyle.NoMove | NoZOrder | NoActivate) == (FullscreenStyle.NoMove | NoZOrder | NoActivate),
    "a move of the caption buttons in full screen never shows them, and keeps everything else it asked for");
var secondWork = new ScreenRect(3840, 340, 6400, 1732);
Check(WindowFrame.MaximizedClient(new ScreenRect(3840, 343, 6400, 1732), secondWork) == secondWork,
    "maximized on a 100% monitor next to a 150% one, the client starts at the work area's top, not 3 px below it");
Check(WindowFrame.MaximizedClient(new ScreenRect(0, -3, 3840, 2088), new ScreenRect(0, 0, 3840, 2088)).Top == 0,
    "nor above it on a monitor at a higher scale than the main one");

var monitor = new ScreenRect(0, 0, 3840, 2160);
var work = new ScreenRect(0, 0, 3840, 2088);
var secondary = new ScreenRect(3840, 0, 5760, 1080);
Check(FullscreenStyle.Covers(borderless, monitor, monitor), "a borderless window on the monitor's exact rect is full screen");
Check(!FullscreenStyle.Covers(borderless, work, monitor), "the work area is not: the taskbar stays");
Check(!FullscreenStyle.Covers(borderless, monitor with { Bottom = 2159 }, monitor) && !FullscreenStyle.Covers(borderless, new ScreenRect(-1, 0, 3840, 2160), monitor),
    "one pixel short or over is not");
Check(!FullscreenStyle.Covers(borderless | FullscreenStyle.Maximize, monitor, monitor), "a maximized window on the monitor's rect is not");
Check(!FullscreenStyle.Covers(borderless | FullscreenStyle.ThickFrame, monitor, monitor), "nor one with a sizing frame");
Check(FullscreenStyle.Covers(borderless | FullscreenStyle.Caption, monitor, monitor), "the kept caption does not keep it from being full screen");
Check(!FullscreenStyle.Covers(borderless, monitor, secondary) && FullscreenStyle.Covers(borderless, secondary, secondary),
    "it covers the monitor it is on, in that monitor's own pixels");

// --- Plays that wait for a lookup ------------------------------------------------------------------
var requests = new PlayRequests();
var shuffleA = requests.Claim();
var playB = requests.Claim();
Check(!requests.IsLatest(shuffleA), "a Shuffle whose lookup returns first does not start once a newer Play was asked for");
Check(requests.IsLatest(playB), "the newer Play still starts when its lookup returns after the older Shuffle's");

// --- No frame of the previous file ----------------------------------------------------------------
var gate = new FirstFrameGate();
Check(!gate.IsHeld && !gate.TryRelease(1, 1), "nothing held, nothing to release");
gate.Hold(3);
Check(gate.IsHeld && !gate.TryRelease(3, 3), "a seek in the file that was playing when the title was asked for does not show the video");
Check(!gate.TryRelease(4, 5), "nor does a load that a newer one has replaced");
Check(gate.TryRelease(5, 5) && !gate.IsHeld, "the newest load's first frame shows it");
gate.Hold(5);
gate.Hold(5);
Check(gate.TryRelease(6, 6), "asking twice before the load (window, then controller) waits for the same first frame");
gate.Hold(6);
gate.Clear();
Check(!gate.IsHeld && !gate.TryRelease(7, 7), "a stop clears the hold");
gate.Hold(7);
Check(!gate.TryRelease(7, 7) && gate.IsHeld, "a request the SyncPlay group takes over makes no new load, so only a cancel can end its hold");
gate.Clear();
Check(!gate.IsHeld, "and the cancel shows the video that kept playing");

// --- Next episode to play in this show ----------------------------------------------------------
Check(DetailModel.NextEpisode([]) is null, "no episodes, no next episode");
var fresh = new[] { Episode(1), Episode(2), Episode(3) };
Check(DetailModel.NextEpisode(fresh) == fresh[0], "nothing watched starts at the first episode");
var started = new[] { Episode(1), Episode(2, position: 10 * Minute), Episode(3) };
Check(DetailModel.NextEpisode(started) == started[1], "nothing watched but one started resumes it");
var midway = new[] { Episode(1, played: true), Episode(2, played: true), Episode(3), Episode(4) };
Check(DetailModel.NextEpisode(midway) == midway[2], "the first unwatched one after the last watched");
var gap = new[] { Episode(1), Episode(2, played: true), Episode(3, played: true), Episode(4) };
Check(DetailModel.NextEpisode(gap) == gap[3], "a skipped early episode does not pull the show back");
var caughtUpWithGap = new[] { Episode(1), Episode(2, played: true) };
Check(DetailModel.NextEpisode(caughtUpWithGap) == caughtUpWithGap[0], "past the last watched, the remaining unwatched one");
var done = new[] { Episode(1, played: true), Episode(2, played: true) };
Check(DetailModel.NextEpisode(done) == done[0], "a finished show starts over");

// --- Upcoming and missing episodes ---------------------------------------------------------------
var asOf = new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero);
MediaItem Virtual(int number, DateTimeOffset? airs) => new()
{
    Id = Guid.NewGuid(), Name = "Episode " + number, Type = BaseItemDto_Type.Episode, ParentIndexNumber = 1, IndexNumber = number,
    IsVirtual = true, PremiereDate = airs,
};
var upcoming = Virtual(5, asOf.AddDays(4));
var undated = Virtual(6, null);
var missing = Virtual(2, asOf.AddDays(-30));
Check(!upcoming.IsPlayable && !missing.IsPlayable, "an episode without media is not playable");
Check(upcoming.IsUpcoming(asOf) && undated.IsUpcoming(asOf) && !missing.IsUpcoming(asOf), "upcoming until it airs, missing after; undated counts as upcoming");
Check(!Episode(1).IsUpcoming(asOf), "an episode with media is never upcoming");

var caughtUp = new[] { Episode(1, played: true), Episode(2, played: true), upcoming };
Check(DetailModel.NextEpisode(caughtUp) == caughtUp[0], "Play never starts an upcoming episode");
Check(DetailModel.NextEpisode([upcoming, undated]) is null, "a season of upcoming episodes has nothing to play");
var season = new[] { Episode(1), missing, Episode(3), upcoming, undated };
Check(DetailModel.SeasonEpisodes(season, asOf).SequenceEqual([season[0], season[2], upcoming, undated]), "a season shows its upcoming episodes, not its missing ones");

Check(upcoming.WithUserData(true, false, 0, null).IsVirtual, "a user-data refresh keeps the item virtual");
Check(Virtual(7, asOf).IsUpcoming(asOf), "an episode stays upcoming through its air day");
var withMedia = new[] { Episode(1), Episode(2), Episode(4) };
var third = Virtual(3, asOf.AddDays(2));
var fifth = Virtual(5, asOf.AddDays(9));
var special = new MediaItem { Id = Guid.NewGuid(), Name = "Special", Type = BaseItemDto_Type.Episode, ParentIndexNumber = 0, IndexNumber = 4, IsVirtual = true, PremiereDate = asOf.AddDays(5) };
var merged = SeasonEpisodes.WithVirtual(withMedia, [withMedia[0], withMedia[1], third, withMedia[2], fifth, special, undated]);
Check(merged.SequenceEqual([withMedia[0], withMedia[1], third, withMedia[2], fifth, special, undated]),
    "a season's virtual episodes, specials included, take their place in the season's own order");
Check(SeasonEpisodes.WithVirtual(withMedia, [third, withMedia[0], withMedia[1], withMedia[2]]).SequenceEqual([third, .. withMedia]),
    "one the season lists first goes first");
Check(SeasonEpisodes.WithVirtual(withMedia, [withMedia[0], Episode(9)]).SequenceEqual(withMedia), "an episode with media the list lacks is not added");
Check(SeasonEpisodes.WithVirtual(merged, [withMedia[0], third, third]).Count == merged.Count, "a virtual episode the list already has is not added again");

// --- Shuffle -------------------------------------------------------------------------------------
var shuffled = DetailModel.ShuffleQueue(midway, new Random(7));
Check(shuffled.Count == 2 && shuffled.ToHashSet().SetEquals(midway[2..]), "Shuffle queues the unwatched episodes only");
Check(DetailModel.ShuffleQueue(done, new Random(7)).ToHashSet().SetEquals(done), "a finished show shuffles every episode");
Check(DetailModel.ShuffleQueue([Item(BaseItemDto_Type.Season)], new Random(7)).Count == 0, "nothing playable, nothing to shuffle");

// --- Default stream picks ------------------------------------------------------------------------
var audio = new[] { Stream(1, "eng", isDefault: true), Stream(2, "ger") };
Check(DetailModel.DefaultAudio(audio, "deu") == 2, "the preferred audio language wins (deu matches ger)");
Check(DetailModel.DefaultAudio(audio, "") == 1, "without a preference, the source default");
Check(DetailModel.DefaultAudio([Stream(1, "eng"), Stream(2, "fre")], "jpn") == 1, "no match and no default, the first track");
Check(DetailModel.DefaultAudio([], "eng") is null, "no audio, no pick");
var subtitles = new[] { Stream(3, "eng"), Stream(4, "ger") };
Check(DetailModel.DefaultSubtitle(subtitles, "ger") == 4, "the preferred subtitle language wins");
Check(DetailModel.DefaultSubtitle(subtitles, "") is null, "subtitles stay off without a preference or a default");
Check(DetailModel.DefaultSubtitle([Stream(3, "eng"), Stream(4, "ger", isDefault: true)], "") == 4, "the source's default subtitle is used");

Console.WriteLine($"{checks} checks passed.");
return 0;
