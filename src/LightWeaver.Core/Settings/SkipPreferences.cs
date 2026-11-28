namespace LightWeaver.Settings;

/// <summary>The skips typed in Settings › Skipping: back and forward for the player's buttons and
/// the Left and Right keys, two digits so the number fits the skip icons, and the large jump for
/// Ctrl+Left and Ctrl+Right.</summary>
public static class SkipPreferences
{
    public const int MinimumSeconds = 1;
    public const int MaximumSeconds = 99;
    public const int DefaultSeconds = 15;
    public const int DefaultLargeSeconds = 30;
    public const int MaximumLargeSeconds = 600;

    public static int Clamp(int seconds) => Math.Clamp(seconds, MinimumSeconds, MaximumSeconds);

    public static int ClampLarge(int seconds) => Math.Clamp(seconds, MinimumSeconds, MaximumLargeSeconds);

    /// <summary>Settings version 2: the forward button reads Skip forward instead of the large jump,
    /// so a large jump chosen for it carries over, and skips still at the old 10 s become 15 s.</summary>
    internal static void MoveToVersion2(AppSettings settings)
    {
        if (settings.LargeSkipSeconds != DefaultLargeSeconds) settings.SkipForwardSeconds = settings.LargeSkipSeconds;
        else if (settings.SkipForwardSeconds == 10) settings.SkipForwardSeconds = DefaultSeconds;
        if (settings.SkipBackwardSeconds == 10) settings.SkipBackwardSeconds = DefaultSeconds;
    }
}
