namespace LightWeaver.Settings;

/// <summary>How a discovered signed update is handled.  All policies still check for updates;
/// only package staging and exit-time installation vary.</summary>
public enum UpdatePolicy
{
    ManualInstall,
    AutoDownload,
    AutoDownloadAndInstall,
}

public sealed class WindowsAppSettings : AppSettings
{
    protected internal override int CurrentSettingsVersion => 3;

    protected internal override void Migrate(int fromVersion)
    {
        base.Migrate(fromVersion);
        if (fromVersion < 3)
            Player.RtxHdrPeak.MoveToVersion3(this);
    }

    // Appearance
    private double _uiZoom = 1.0;
    /// <summary>App-wide UI zoom (Ctrl+Plus / Ctrl+Minus / Ctrl+wheel); 1.0 = 100%. Values from
    /// edited files are bounded to the range <see cref="Theme.UiZoom"/> supports.</summary>
    public double UiZoom
    {
        get => _uiZoom;
        set => _uiZoom = Theme.UiZoom.Clamp(value);
    }
    /// <summary>Stops the zoom at the largest level the window's screen shows every control at.
    /// Off, the zoom runs to 200% anywhere, and Settings warns that controls can be cut off.</summary>
    public bool LimitUiZoomToScreen { get; set; } = true;

    public bool RtxVsrDefault { get; set; }
    public bool RtxHdrDefault { get; set; }
    /// <summary>When on, RTX Video HDR follows the current monitor's reported HDR peak luminance
    /// (bounded to the RTX HDR range), falling back to <see cref="RtxHdrMaxLumaNits"/> when the
    /// display has no usable HDR peak.</summary>
    public bool RtxHdrAutoPeak { get; set; } = true;
    public const int MinRtxHdrMaxLumaNits = 400;
    public const int MaxRtxHdrMaxLumaNits = 2000;
    public const int DefaultRtxHdrMaxLumaNits = 1000;
    private int _rtxHdrMaxLumaNits = DefaultRtxHdrMaxLumaNits;
    /// <summary>Max luminance mpv tags RTX Video HDR output with, in nits. Used directly when
    /// <see cref="RtxHdrAutoPeak"/> is off, and as the fallback when auto-detect has no HDR peak.
    /// Values from older or edited files are bounded.</summary>
    public int RtxHdrMaxLumaNits
    {
        get => _rtxHdrMaxLumaNits;
        set => _rtxHdrMaxLumaNits = Math.Clamp(value, MinRtxHdrMaxLumaNits, MaxRtxHdrMaxLumaNits);
    }

    /// <summary>v2: Play on a detail page opens the video full screen instead of in the preview.</summary>
    public bool AutoFullscreen { get; set; }
    /// <summary>Full screen grows the video from the player straight to the whole screen, and shrinks it
    /// back on leaving, instead of growing it to the window before the window covers the screen.</summary>
    public bool BorderlessFullscreen { get; set; }

    // Shortcuts (Phase 7 M16): PlayerAction name -> "[Ctrl+][Alt+][Shift+]KeyName"
    // chord ("" = unbound). Missing actions fall back to PlayerActionDispatcher.Defaults
    // (partial/old files stay valid); unknown names are ignored.
    public Dictionary<string, string> KeyBindings { get; set; } = new();

    // Updates. Manual remains the default: discovery is automatic, installation is not.
    public UpdatePolicy UpdatePolicy { get; set; } = UpdatePolicy.ManualInstall;
}
