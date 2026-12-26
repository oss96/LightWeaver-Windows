using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LightWeaver.Settings;

/// <summary>Seals a small secret with the app's user data protection.</summary>
internal static class UserSecret
{
    public static string? Protect(string value)
        => value.Length == 0 ? null
            : Convert.ToBase64String(UserDataProtection.Protect(Encoding.UTF8.GetBytes(value)));

    public static string Unprotect(string? sealedValue)
    {
        if (string.IsNullOrEmpty(sealedValue))
            return "";
        try
        {
            return Encoding.UTF8.GetString(UserDataProtection.Unprotect(Convert.FromBase64String(sealedValue)));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return "";
        }
    }
}

/// <summary>What the Next/Previous transport controls do (Phase 7 M17) — the SMTC
/// media keys and the overlay next/prev pair follow the same mapping.</summary>
public enum TransportAction
{
    QueueStep,     // next/previous queue entry (with the Up Next fallback on next)
    ChapterStep,   // next/previous chapter
    Seek,          // seek +-TransportSeekSeconds
}

/// <summary>
/// Player settings persisted as JSON. Defaults are the shipped behavior;
/// unknown fields survive a load and save.
/// </summary>
public class AppSettings
{
    /// <summary>UI culture code. Empty follows the system language; applied immediately.</summary>
    public string UiLanguage { get; set; } = "";
    /// <summary>Client-only library aliases keyed by server URL plus library ID, then culture.</summary>
    public Dictionary<string, Dictionary<string, string>> LibraryNameTranslations { get; set; } = new();
    // Schema
    /// <summary>Schema marker for one-off default migrations (see <see cref="SettingsStore"/>).
    /// <b>Defaults to 0 on purpose</b> — every file written before the marker existed lacks the
    /// property and therefore deserializes to 0, which is exactly how an unmigrated file is
    /// recognised. Do not "tidy" this to the current version: that silently disables every
    /// migration for the files it exists to catch.</summary>
    public int SettingsVersion { get; set; }

    [JsonInclude, JsonExtensionData]
    internal Dictionary<string, JsonElement>? UnrecognizedSettings { get; set; }

    protected internal virtual int CurrentSettingsVersion => 2;

    protected internal virtual void Migrate(int fromVersion)
    {
        if (fromVersion < 1 && SkipForwardSeconds == 30)
            SkipForwardSeconds = 10;
        if (fromVersion < 2)
            SkipPreferences.MoveToVersion2(this);
    }

    // Playback
    public bool HardwareDecoding { get; set; } = true;
    /// <summary>Bitrate cap for server playback in Mbps; 0 = unlimited (direct play).
    /// Exceeding sources are transcoded server-side (HLS).</summary>
    public int MaxStreamingBitrateMbps { get; set; }
    private int _videoBufferMiB = 128;
    /// <summary>Network read-ahead packet budget. Values from older or edited files are bounded.</summary>
    public int VideoBufferMiB
    {
        get => _videoBufferMiB;
        set => _videoBufferMiB = Math.Clamp(value, 32, 1024);
    }
    // Subtitles
    /// <summary>Scales image subs (and multiplies text subs); font size below is the
    /// primary lever for text subs.</summary>
    public double SubtitleScale { get; set; } = 1.0;
    /// <summary>ISO 639 code (e.g. "eng", "ger"); empty = leave mpv's default selection.</summary>
    public string PreferredSubtitleLanguage { get; set; } = "";
    /// <summary>Font family for text subs; empty = mpv's default (sans-serif).</summary>
    public string SubtitleFontFamily { get; set; } = "";
    /// <summary>mpv sub-font-size (default 38).</summary>
    public int SubtitleFontSize { get; set; } = 38;
    /// <summary>"#RRGGBB"; empty = mpv default (white).</summary>
    public string SubtitleTextColor { get; set; } = "";
    /// <summary>"#RRGGBB"; empty = mpv default (black).</summary>
    public string SubtitleBorderColor { get; set; } = "";
    /// <summary>mpv sub-border-size (default 3).</summary>
    public double SubtitleBorderSize { get; set; } = 3.0;
    /// <summary>mpv sub-shadow-offset (default 0 = no shadow).</summary>
    public double SubtitleShadowOffset { get; set; }
    /// <summary>Resting vertical position of subtitles, in percent of the shown video's
    /// height (100 = bottom).</summary>
    public int SubtitleBasePosition { get; set; } = 100;

    // Audio
    public string PreferredAudioLanguage { get; set; } = "";
    /// <summary>mpv audio-device name ("auto" = system default).</summary>
    public string AudioDevice { get; set; } = "auto";
    /// <summary>Bitstream compressed audio to the device (audio-spdif). Mutually
    /// exclusive with volume normalization (passthrough bypasses filters).</summary>
    public bool AudioPassthrough { get; set; }
    /// <summary>dynaudnorm audio filter.</summary>
    public bool VolumeNormalization { get; set; }

    // External metadata
    /// <summary>OMDB API key (omdbapi.com) for IMDb/Rotten Tomatoes/Metacritic scores on
    /// the detail view. Empty = the external ratings row is silently skipped. Never written in
    /// plain text; see <see cref="OmdbApiKeyProtected"/>.</summary>
    [JsonIgnore]
    public string OmdbApiKey { get; set; } = "";

    /// <summary>The OMDB key as settings.json stores it: sealed with the app's user data protection,
    /// base64. A value that does not unseal (another user's or machine's) reads as no key.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OmdbApiKeyProtected
    {
        get => UserSecret.Protect(OmdbApiKey);
        set => OmdbApiKey = UserSecret.Unprotect(value);
    }

    /// <summary>Reads the plain-text key earlier versions wrote, so it survives the upgrade and is
    /// written back sealed on the next save. Never written.</summary>
    [JsonPropertyName(nameof(OmdbApiKey))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyOmdbApiKey
    {
        get => null;
        set
        {
            if (value is not { Length: > 0 })
                return;
            ReadPlainTextOmdbKey = true;
            if (OmdbApiKey.Length == 0)
                OmdbApiKey = value;
        }
    }

    /// <summary>Whether the loaded file still held the key in plain text, so the store re-saves it
    /// sealed straight away.</summary>
    [JsonIgnore]
    internal bool ReadPlainTextOmdbKey { get; private set; }

    // Behavior
    public bool AutoSkipIntro { get; set; }
    public bool AutoSkipCredits { get; set; }
    private int _skipForwardSeconds = SkipPreferences.DefaultSeconds;
    /// <summary>The forward button and the Right key.</summary>
    public int SkipForwardSeconds
    {
        get => _skipForwardSeconds;
        set => _skipForwardSeconds = SkipPreferences.Clamp(value);
    }
    private int _skipBackwardSeconds = SkipPreferences.DefaultSeconds;
    /// <summary>The back button and the Left key.</summary>
    public int SkipBackwardSeconds
    {
        get => _skipBackwardSeconds;
        set => _skipBackwardSeconds = SkipPreferences.Clamp(value);
    }
    private int _largeSkipSeconds = SkipPreferences.DefaultLargeSeconds;
    /// <summary>The Ctrl+Left / Ctrl+Right large seek, one value for both directions.</summary>
    public int LargeSkipSeconds
    {
        get => _largeSkipSeconds;
        set => _largeSkipSeconds = SkipPreferences.ClampLarge(value);
    }
    public bool AutoPlayNextEpisode { get; set; } = true;
    private int _autoPlayCountdownSeconds = 10;
    public int AutoPlayCountdownSeconds
    {
        get => _autoPlayCountdownSeconds;
        set => _autoPlayCountdownSeconds = Math.Clamp(value,
            UpNextPreferences.MinimumCountdownSeconds, UpNextPreferences.MaximumCountdownSeconds);
    }
    private int _upNextLeadSeconds = UpNextPreferences.DefaultLeadSeconds;
    /// <summary>Seconds before the end the Up Next card appears when an episode has no credits
    /// marker. A credits marker always wins.</summary>
    public int UpNextLeadSeconds
    {
        get => _upNextLeadSeconds;
        set => _upNextLeadSeconds = UpNextPreferences.ClampLead(value);
    }
    private Dictionary<string, int> _showUpNextLeadSeconds = new();
    /// <summary>Per-show <see cref="UpNextLeadSeconds"/>, keyed by
    /// <see cref="UpNextPreferences.TryGetShowKey"/> (server, Jellyfin user, series). A missing
    /// entry inherits the global value.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(ShowLeadSecondsConverter))]
    public Dictionary<string, int> ShowUpNextLeadSeconds
    {
        get => _showUpNextLeadSeconds;
        set => _showUpNextLeadSeconds = value ?? new();
    }

    // Caches (Phase 7 M19; surfaced by the M21 cache UI)
    /// <summary>Image disk-cache cap in MB (LRU eviction).</summary>
    public int ImageCacheMaxMb { get; set; } = 500;
    /// <summary>Maximum items cached per library folder (default 5,000).</summary>
    public int FolderCacheMaxItems { get; set; } = 5000;

    // Downloads (Phase 7 M20)
    /// <summary>Where downloaded media lands; "" = %LOCALAPPDATA%\LightWeaver\downloads.
    /// The index stays at the default location so moving the directory never orphans it.</summary>
    public string DownloadDirectory { get; set; } = "";
    /// <summary>Simultaneous downloads; the rest wait as Queued.</summary>
    public int MaxParallelDownloads { get; set; } = 2;
    /// <summary>Resolution preselected in the download picker ("Original", "1080p", "720p",
    /// "480p"); the picker still shows so the size estimate is always visible.</summary>
    public string DefaultDownloadResolution { get; set; } = "Original";

    // Diagnostics
    /// <summary>Verbose logging: raises mpv's client log level from warn to v (written to
    /// <c>logs\mpv.log</c>) and adds the playback/session events that are otherwise breadcrumbs
    /// only to <c>logs\app.log</c>. Off by default — crash and playback-failure files are written
    /// either way, since those are the evidence you cannot go back and collect.</summary>
    public bool VerboseLogging { get; set; }

    // Transport mapping (Phase 7 M17): what Media Next/Previous (SMTC keys + the
    // overlay next/prev pair) do. Serialized as enum NUMBERS by System.Text.Json.
    public TransportAction MediaNextAction { get; set; } = TransportAction.QueueStep;
    public TransportAction MediaPrevAction { get; set; } = TransportAction.QueueStep;
    /// <summary>Seconds for the Seek transport action.</summary>
    public int TransportSeekSeconds { get; set; } = 10;

}
