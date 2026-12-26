using LightWeaver.Settings;

namespace LightWeaver.Player;

/// <summary>The RTX video filters asked of a player: Super Resolution, RTX Video HDR and the HDR peak.</summary>
public readonly record struct RtxRequest(bool Vsr, bool Hdr, int MaxLumaNits)
{
    /// <summary>True when both ask mpv for the same filter chain; the peak counts only while HDR is on.</summary>
    public bool SameFilterAs(RtxRequest other)
        => Vsr == other.Vsr && Hdr == other.Hdr && (!Hdr || MaxLumaNits == other.MaxLumaNits);
}

/// <summary>Resolves the effective peak brightness (nits) for RTX Video HDR from settings and the
/// current monitor's detected HDR capabilities.</summary>
public static class RtxHdrPeak
{
    public static int Clamp(int nits)
        => Math.Clamp(nits, WindowsAppSettings.MinRtxHdrMaxLumaNits, WindowsAppSettings.MaxRtxHdrMaxLumaNits);

    /// <summary>Returns the display's detected HDR peak (clamped to the RTX Video HDR range) when
    /// auto-detect is on and the display reports one; otherwise returns the clamped manual value.</summary>
    public static int Resolve(bool autoPeak, int manualNits, DisplayTarget? display)
        => autoPeak && display?.DetectedHdrPeakNits is { } reported
            ? Clamp(reported)
            : Clamp(manualNits);

    /// <summary>v3 migration: existing installs that still carry the old 1000-nit default move onto
    /// automatic display detection; installs where the user typed a custom peak keep manual mode.</summary>
    public static void MoveToVersion3(WindowsAppSettings settings)
    {
        if (settings.RtxHdrMaxLumaNits != WindowsAppSettings.DefaultRtxHdrMaxLumaNits)
            settings.RtxHdrAutoPeak = false;
    }
}
