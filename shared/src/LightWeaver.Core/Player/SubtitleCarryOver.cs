using LightWeaver.Jellyfin;

namespace LightWeaver.Player;

/// <summary>A subtitle preference resolved by identity across files.</summary>
public sealed record SubtitleCarryOver(bool Off, string? Lang, string? Title, bool Forced)
{
    /// <summary>Matches language, forced flag and title before falling back to language or title.</summary>
    public MpvTrack? Match(IReadOnlyList<MpvTrack> subtitles)
    {
        if (Off) return null;
        var hasLang = Lang is { Length: > 0 };
        var hasTitle = Title is { Length: > 0 };
        bool SameTitle(MpvTrack t) => string.Equals(t.Title, Title, StringComparison.OrdinalIgnoreCase);
        return (hasLang && hasTitle ? subtitles.FirstOrDefault(t => Languages.Matches(t.Lang, Lang) && t.Forced == Forced && SameTitle(t)) : null)
            ?? (hasLang ? subtitles.FirstOrDefault(t => Languages.Matches(t.Lang, Lang) && t.Forced == Forced) ?? subtitles.FirstOrDefault(t => Languages.Matches(t.Lang, Lang)) : null)
            ?? (hasTitle ? subtitles.FirstOrDefault(SameTitle) : null);
    }

    public MediaStreamChoice? MatchSource(IReadOnlyList<MediaStreamChoice> subtitles)
    {
        var match = Match(subtitles.Select(s => new MpvTrack(s.Index, "sub", s.Title, s.Language, false, s.IsDefault, s.IsForced)).ToList());
        return match is null ? null : subtitles.First(s => s.Index == match.Id);
    }
}
