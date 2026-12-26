using LightWeaver.Localization;

namespace LightWeaver.Player;

/// <summary>One entry of mpv's track-list (video/audio/sub tracks of the current file).</summary>
public sealed record MpvTrack(int Id, string Type, string? Title, string? Lang, bool Selected, bool Default, bool Forced,
    string? Codec = null, int Width = 0, int Height = 0, string? ExternalFilename = null)
{
    public string Display
    {
        get
        {
            var language = LanguageBadge.Name(Lang) is { Length: > 0 } named ? named : Lang;
            var name = Title ?? language ?? L.Format("MpvPlayer.Track.1ff5dd9a", (Id));
            if (Title is not null && language is not null)
                name = L.Format("MpvPlayer.Value.9db73e6e", (Title), (language));
            if (Type == "video")
            {
                var detail = string.Join(" ", new[]
                {
                    Codec,
                    Width > 0 && Height > 0 ? $"{Width}x{Height}" : null,
                }.Where(s => s is not null));
                if (detail.Length > 0)
                    name = L.Format("MpvPlayer.Value.0d3c3091", (name), (detail));
            }
            return Forced ? L.Format("MpvPlayer.Forced.0483da29", (name)) : name;
        }
    }
}
