using Jellyfin.Sdk.Generated.Models;
using LightWeaver.Downloads;
using LightWeaver.Jellyfin;
using LightWeaver.Localization;

// Store failures are logged under AppPaths; keep those logs out of an app's real profile.
var appData = Path.Combine(Path.GetTempPath(), "lw-downloads-tests-" + Guid.NewGuid().ToString("N"));
Environment.SetEnvironmentVariable("LIGHTWEAVER_TEST_APPDATA_ROOT", appData);
if (!string.Equals(LightWeaver.AppPaths.Root, Path.GetFullPath(appData), StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine($"Refusing to run: app data resolves to {LightWeaver.AppPaths.Root}, not the test folder. "
        + "Only Debug builds honour LIGHTWEAVER_TEST_APPDATA_ROOT; run this test without -c Release.");
    return 1;
}
L.Initialize("en");
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
    checks++;
}

const long MB = 1024 * 1024;
const long GB = 1024 * MB;
var now = DateTimeOffset.UtcNow;
var original = new DownloadOption("1080p", "src", true, null, null, 3 * GB, "mkv", "Original");
var hour = TimeSpan.FromHours(1).Ticks;
var movie = new MediaItem { Id = Guid.NewGuid(), Name = "Harbor Lights", Type = BaseItemDto_Type.Movie, ProductionYear = 2019 };
var whole = DownloadsModel.BuildItem(movie, original, "https://tower", @"C:\dl", includeSourceId: true, DateTimeOffset.UtcNow);
Check(whole.FilePath.EndsWith(".mkv", StringComparison.Ordinal) && whole.MediaSourceId == "src" && whole.Subtitle == "2019" && whole.TotalBytes == 3 * GB, "an original download keeps the container and source");
var hostile = DownloadsModel.BuildItem(movie, original with { Container = @"mp4\..\..\outside.cmd" }, "https://tower", @"C:\dl", includeSourceId: true, DateTimeOffset.UtcNow);
Check(Path.GetDirectoryName(Path.GetFullPath(hostile.FilePath)) == @"C:\dl" && hostile.FilePath.EndsWith(".mkv", StringComparison.Ordinal), "a container naming a path falls back to mkv: " + hostile.FilePath);
Check(DownloadStore.FileExtension("mov,mp4,m4a") == "mov" && DownloadStore.FileExtension(" ts ") == "ts" && DownloadStore.FileExtension(null) == "mkv", "the extension is the container's first token");
Check(DownloadStore.FileExtension("mp4/../x") == "mkv" && DownloadStore.FileExtension("averyverylongname") == "mkv", "an extension with separators or too long is refused");
Check(DownloadManager.IsCanonicalFilePath(@"C:\dl\a_b.mkv") && DownloadManager.IsCanonicalFilePath("D:/Media/a.mkv"), "a plain absolute path is canonical");
Check(!DownloadManager.IsCanonicalFilePath(@"C:\dl\a.mp4\..\..\outside.cmd") && !DownloadManager.IsCanonicalFilePath(@"dl\a.mkv") && !DownloadManager.IsCanonicalFilePath(""), "dot segments and relative paths are not");

var english = new DownloadTrack(3, 0, "English", "eng", null, "aac", false, false, true);
var german = new DownloadTrack(9, 1, "German commentary", "deu", "Commentary", "aac", false, false, false);
var textSubtitle = new DownloadTrack(14, 0, "English subtitles", "eng", null, "srt", false, true, false);
var pictureSubtitle = new DownloadTrack(18, 1, "German PGS", "deu", null, "pgs", false, false, false);
var externalSubtitle = new DownloadTrack(25, -1, "English external", "eng", "External", "srt", true, true, false);
var trackSource = original with { AudioTracks = [english, german], SubtitleTracks = [textSubtitle, pictureSubtitle, externalSubtitle], SourceHeight = 1080 };
var trackCap = DownloadsModel.Resolve(DownloadQuality.ById("720p-4")!, trackSource, 1080, hour);
Check(DownloadTracks.DefaultAudio(trackSource, "de") == 2 && DownloadTracks.DefaultSubtitle(trackSource, "en") == 2, "track defaults match language aliases");
var allowed = DownloadTracks.Allow(trackSource, trackCap, 0, 3, false, "de");
Check(!allowed.AudioAllowed[0] && allowed.Audio == 2 && !allowed.SubtitleAllowed[3] && allowed.Subtitle == 0,
    "transcode disables all audio and embedded PGS, resetting unsupported choices");
var selection = DownloadTracks.Select(trackSource, trackCap, DownloadTracks.Allow(trackSource, trackCap, 2, 2, false, "en"), "en");
var trackDownload = DownloadTracks.Build(movie, selection, "https://tower", @"C:\dl", now);
Check(trackDownload.MediaSourceId == "src" && trackDownload.AudioStreamIndex == 9 && trackDownload.PreferredAudioOrdinal == 0
    && trackDownload.PreferredSubtitleFileIndex == 14 && trackDownload.SubtitleFiles.Single().StreamIndex == 14,
    "transcode persists source stream identities and an extracted subtitle sidecar");
Check(trackDownload.PlaybackMetadata == movie && trackDownload.RuntimeTicks == movie.RuntimeTicks, "download stores local playback metadata");
var restoredDownload = System.Text.Json.JsonSerializer.Deserialize<DownloadItem>(System.Text.Json.JsonSerializer.Serialize(trackDownload))!;
Check(restoredDownload.AudioStreamIndex == 9 && restoredDownload.PreferredSubtitleFileIndex == 14
    && restoredDownload.SubtitleFiles.Single().FilePath == trackDownload.SubtitleFiles.Single().FilePath, "track selections survive the download index round trip");
var changedSelection = selection with { Audio = english };
Check(DownloadTracks.Build(movie, changedSelection, "https://tower", @"C:\dl", now).FilePath != trackDownload.FilePath,
    "different track selections never reuse partial bytes");
var nextSource = trackSource with { MediaSourceId = "episode-source", AudioTracks = [german with { Index = 17, TypeOrdinal = 0 }, english with { Index = 2, TypeOrdinal = 1 }], SubtitleTracks = [textSubtitle with { Index = 30 }] };
var nextQuality = DownloadsModel.Resolve(DownloadQuality.ById("720p-4")!, nextSource, 1080, hour);
var resolvedSelection = DownloadTracks.ForTitle(selection, nextQuality);
Check(resolvedSelection?.Audio?.Index == 17 && resolvedSelection.Subtitle?.Index == 30 && resolvedSelection.Quality.MediaSourceId == "episode-source",
    "batch matching follows language and title rather than the previous episode's stream indices");
Check(DownloadTracks.ForTitle(selection, nextQuality with { AudioTracks = [english] }) is null,
    "a batch episode without the explicitly selected audio is skipped");
var forcedSubtitle = textSubtitle with { Index = 41, TypeOrdinal = 1, IsForced = true };
var fullSubtitle = textSubtitle with { Index = 40, TypeOrdinal = 0, IsDefault = true };
var forcedQuality = trackCap with { SubtitleTracks = [fullSubtitle, forcedSubtitle] };
var forcedSelection = selection with { Quality = forcedQuality, Subtitle = forcedSubtitle };
var episodeForced = forcedSubtitle with { Index = 61, TypeOrdinal = 0 };
var episodeFull = fullSubtitle with { Index = 60, TypeOrdinal = 1 };
var forcedEpisode = nextQuality with { SubtitleTracks = [episodeFull, episodeForced] };
Check(DownloadTracks.ForTitle(forcedSelection, forcedEpisode)?.Subtitle == episodeForced,
    "batch forced subtitles match forced with equal language codec and no title, even when full is default and first");
Check(DownloadTracks.ForTitle(forcedSelection with { Subtitle = fullSubtitle }, forcedEpisode)?.Subtitle == episodeFull,
    "batch full subtitles never map to an equally named forced track");
Check(DownloadTracks.ForTitle(forcedSelection, forcedEpisode with { SubtitleTracks = [episodeFull] }) is null,
    "a batch episode with only full subtitles skips a forced selection");
var ambiguousForced = forcedEpisode with { SubtitleTracks = [episodeForced, episodeForced with { Index = 62, TypeOrdinal = 2, IsDefault = true }] };
Check(DownloadTracks.ForTitle(forcedSelection, ambiguousForced) is null,
    "same-identity forced subtitle candidates are ambiguous despite different defaults indices and ordinals");
Check(DownloadTracks.ForTitle(forcedSelection with { Subtitle = fullSubtitle }, forcedEpisode with
    { SubtitleTracks = [episodeFull, episodeFull with { Index = 63, TypeOrdinal = 2, IsDefault = false }] }) is null,
    "same-identity full subtitle candidates are skipped rather than picked by default");
var unknownSubtitle = forcedSubtitle with { Language = null };
Check(DownloadTracks.ForTitle(forcedSelection with { Subtitle = unknownSubtitle }, forcedEpisode with
    { SubtitleTracks = [unknownSubtitle with { Index = 70 }, unknownSubtitle with { Index = 71, TypeOrdinal = 5 }] }) is null,
    "unknown-language candidates cannot use the previous episode's ordinal to break an identity tie");
var forcedDownload = DownloadTracks.Build(movie, forcedSelection, "https://tower", @"C:\dl", now);
var restoredForced = System.Text.Json.JsonSerializer.Deserialize<DownloadItem>(System.Text.Json.JsonSerializer.Serialize(forcedDownload))!;
Check(restoredForced.SubtitleTracks.Single(t => t.Index == forcedSubtitle.Index).IsForced
    && restoredForced.SubtitleFiles.Single().IsForced, "download index preserves forced flags on tracks and subtitle sidecars");
var legacyTrack = System.Text.Json.JsonSerializer.Deserialize<DownloadTrack>("""{"Index":1,"TypeOrdinal":0,"Display":"English","Language":"en","Title":null,"Codec":"srt","IsExternal":false,"IsText":true,"IsDefault":false}""")!;
Check(!legacyTrack.IsForced, "download records without a forced field remain readable");
var mpvTracks = new List<LightWeaver.Player.MpvTrack>
{
    new(5, "audio", null, "en", true, true, false),
    new(19, "audio", null, "de", false, false, false),
    new(8, "sub", null, "en", true, false, false),
    new(24, "sub", null, "de", false, false, false),
};
var originalSelection = selection with { Quality = trackSource, Subtitle = pictureSubtitle };
var originalDownload = DownloadTracks.Build(movie, originalSelection, "https://tower", @"C:\dl", now);
var playback = DownloadTracks.Playback(originalDownload, mpvTracks, "en", "en");
Check(playback.AudioId == 19 && playback.Subtitle == SubtitleStart.Track && playback.SubtitleId == 24,
    "original playback maps embedded ordinals onto actual mpv IDs");
var offDownload = DownloadTracks.Build(movie, originalSelection with { Subtitle = null }, "https://tower", @"C:\dl", now);
Check(DownloadTracks.Playback(offDownload, mpvTracks, "en", "de").Subtitle == SubtitleStart.Off,
    "explicit download None overrides preferred subtitle language");
Check(DownloadTracks.Playback(trackDownload, mpvTracks, "en", "en").Subtitle == SubtitleStart.Off,
    "an absent chosen sidecar never selects an unrelated embedded subtitle");
mpvTracks.Add(new(42, "sub", null, "en", false, false, false, ExternalFilename: trackDownload.SubtitleFiles.Single().FilePath));
Check(DownloadTracks.Playback(trackDownload, mpvTracks, "en", "de").SubtitleId == 42, "a chosen loaded sidecar is selected by its full filename");
var legacyPlayback = DownloadTracks.Playback(whole, mpvTracks, "de", "en");
Check(legacyPlayback.AudioId == 19 && legacyPlayback.SubtitleId == 8, "older downloads keep global language preference behavior");

var saved = originalDownload with
{
    MaxWidth = null,
    AudioTracks = [english, german],
    SubtitleTracks = [textSubtitle, pictureSubtitle with { IsForced = true }, externalSubtitle],
    SubtitleFiles = [new DownloadSubtitleFile(25, "srt", @"C:\dl\harbor.sub-25.srt", "External", "eng", false)],
};
var downloading = saved with { Status = DownloadStatus.Downloading, BytesDownloaded = 4 * MB, VideoCompleted = false };
var writing = downloading with { TotalBytes = 100 * MB, BytesDownloaded = 33 * MB };
Check(Math.Abs(DownloadsModel.ReachableSeconds(writing, 1000)!.Value - 200) < 0.001,
    "a seek reaches only as far as the padded bytes on disk, the partial stream's own start check");
Check(DownloadsModel.ReachableSeconds(writing with { BytesDownloaded = 4 * MB }, 1000) == 0
    && DownloadsModel.ReachableSeconds(writing with { Status = DownloadStatus.Completed }, 1000) == 1000
    && DownloadsModel.ReachableSeconds(writing with { TotalBytes = -1, EstimatedTotalBytes = -1 }, 1000) is null,
    "below the startup buffer nothing is reachable, a finished download all of it, an unknown size is unknown");
var converting = downloading with { TotalBytes = -1, EstimatedTotalBytes = 320 * MB, BytesDownloaded = 80 * MB };
Check(DownloadsModel.ProgressLine(converting, 4 * MB, offline: false) == "80 of about 320 MB · 4 MB/s · 1 min left"
    && DownloadsModel.DownloadedFraction(converting) == 0.25,
    "a converted download measures against its estimate and says so: " + DownloadsModel.ProgressLine(converting, 4 * MB, offline: false));
Check(DownloadsModel.ProgressLine(converting with { BytesDownloaded = 330 * MB }, 4 * MB, offline: false) == "330 MB · 4 MB/s"
    && DownloadsModel.DownloadedFraction(converting with { BytesDownloaded = 330 * MB }) == 0.99,
    "a converted download past its estimate stops naming a total and does not look finished");
Check(DownloadsModel.ProgressLine(converting with { TotalBytes = 160 * MB }, 4 * MB, offline: false).StartsWith("80 of 160 MB · ", StringComparison.Ordinal),
    "an exact size wins over the estimate");
Check(DownloadsModel.ResumeAfterPartialStream(612, 1452.1, 0) == 612,
    "a partial stream that ran out mid-film goes on from the server where it stopped");
Check(DownloadsModel.ResumeAfterPartialStream(1452.1, 1452.1, 30) == 30 && DownloadsModel.ResumeAfterPartialStream(0, 0, 30) == 30,
    "a stream that ended at once, with mpv at the end of the file or nowhere, starts where the playback began");
Console.WriteLine($"{checks} checks passed.");
if (Directory.Exists(appData)) Directory.Delete(appData, recursive: true);
return 0;
