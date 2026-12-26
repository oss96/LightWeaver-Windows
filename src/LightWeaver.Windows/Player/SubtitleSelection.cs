using LightWeaver.ViewModels;

namespace LightWeaver.Player;

public static class SubtitleSelection
{
    public static SubtitleCarryOver From(SubtitleSelectionRequest request) => new(request.Off, request.Lang, request.Title, request.Forced);

    public static MpvTrack? MatchExact(SubtitleSelectionRequest request, int generation, IReadOnlyList<MpvTrack> tracks)
        => request.Generation != generation || request.Off ? null : tracks.FirstOrDefault(t => t.Type == "sub" && t.Id == request.TrackId
            && string.Equals(t.Lang, request.Lang, StringComparison.OrdinalIgnoreCase)
            && string.Equals(t.Title, request.Title, StringComparison.OrdinalIgnoreCase) && t.Forced == request.Forced);
}
