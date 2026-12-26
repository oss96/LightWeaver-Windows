using LightWeaver.Jellyfin;

namespace LightWeaver.Imaging;

/// <summary>Persisted browse page. The timestamp belongs to the entry rather than the file so
/// callers can render a valid stale page after an interrupted write or a restored backup.</summary>
public sealed record BrowseCacheEntry<T>(List<T> Items, int TotalCount, DateTime CachedAtUtc)
    where T : class;

/// <summary>
/// Disk-backed JSON cache for server metadata (Phase 7 M19):
/// %LOCALAPPDATA%\LightWeaver\metacache\&lt;sha1(key)&gt;.json with a per-call TTL.
/// The mechanics live in <see cref="DiskJsonCache"/>; this is the process-wide instance
/// for Jellyfin projections. Browse projections may carry UserData, but their callers must
/// render cached values only as stale-while-revalidate data and reconcile local updates with
/// the current server response.
/// </summary>
public static class MetadataCache
{
    private static readonly DiskJsonCache Cache = new("metacache", "MetadataCache");

    /// <inheritdoc cref="DiskJsonCache.GetOrFetchAsync{T}"/>
    public static Task<T?> GetOrFetchAsync<T>(string key, TimeSpan ttl, Func<Task<T?>> fetch)
        where T : class
        => Cache.GetOrFetchAsync(key, ttl, fetch);

    /// <inheritdoc cref="DiskJsonCache.ReadAsync{T}"/>
    public static Task<T?> ReadAsync<T>(string key) where T : class
        => Cache.ReadAsync<T>(key);

    /// <inheritdoc cref="DiskJsonCache.LockAsync"/>
    public static Task<IDisposable> LockAsync(string key) => Cache.LockAsync(key);

    /// <inheritdoc cref="DiskJsonCache.StoreAsync{T}"/>
    public static Task StoreAsync<T>(string key, T data) where T : class
        => Cache.StoreAsync(key, data);

    /// <summary>Takes items out of an ordered browse list entry, keeping its stamp. The read and
    /// the write hold the entry's write gate, so two removals cannot each write back a list that
    /// still has the other's item.</summary>
    public static async Task RemoveFromBrowseListAsync(string cacheKey, IReadOnlySet<Guid> itemIds)
    {
        using (await LockAsync(cacheKey).ConfigureAwait(false))
        {
            var cached = await ReadAsync<BrowseCacheEntry<MediaItem>>(cacheKey)
                .ConfigureAwait(false);
            if (cached?.Items is null)
                return;
            var kept = cached.Items.Where(item => !itemIds.Contains(item.Id)).ToList();
            if (kept.Count == cached.Items.Count)
                return;
            await StoreAsync(cacheKey, cached with { Items = kept, TotalCount = kept.Count })
                .ConfigureAwait(false);
        }
    }

    /// <inheritdoc cref="DiskJsonCache.Remove"/>
    public static void Remove(string key) => Cache.Remove(key);

    /// <inheritdoc cref="DiskJsonCache.Touch"/>
    public static void Touch(string key) => Cache.Touch(key);

    /// <inheritdoc cref="DiskJsonCache.WrittenAtUtc"/>
    public static DateTime? WrittenAtUtc(string key) => Cache.WrittenAtUtc(key);

    /// <inheritdoc cref="DiskJsonCache.EvictOlderThan"/>
    public static void EvictOlderThan(TimeSpan maxAge) => Cache.EvictOlderThan(maxAge);

    /// <inheritdoc cref="DiskJsonCache.ScheduleEviction"/>
    public static void ScheduleEviction(TimeSpan maxAge) => Cache.ScheduleEviction(maxAge);

    /// <inheritdoc cref="DiskJsonCache.CurrentSizeBytes"/>
    public static long CurrentSizeBytes() => Cache.CurrentSizeBytes();

    /// <inheritdoc cref="DiskJsonCache.Clear"/>
    public static void Clear() => Cache.Clear();
}
