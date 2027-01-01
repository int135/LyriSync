namespace LyriSync.Core;

/// <summary>Conservative identity checks for commands bound to a supplied media snapshot.</summary>
public static class PlaybackTrackSafety
{
    public static bool DurationMatches(long expected, long observed) =>
        expected <= 0 || observed <= 0 || Math.Abs((double)expected - observed) <= 1000;

    public static bool Matches(string expectedKey, long expectedDuration, string observedKey, long observedDuration) =>
        !string.IsNullOrEmpty(expectedKey) && expectedKey == observedKey &&
        DurationMatches(expectedDuration, observedDuration);
}

/// <summary>Session-only, bounded cache of already supplied lyric documents.</summary>
public sealed class RecentLyricsCache(int capacity = 8)
{
    private readonly List<Entry> _items = new();
    private readonly int _capacity = Math.Max(1, capacity);
    private sealed record Entry(string Key, long Duration, LyricsDocument Document);
    public int Count => _items.Count;

    public bool TryGet(string key, long duration, out LyricsDocument document)
    {
        var index = _items.FindIndex(entry => PlaybackTrackSafety.Matches(
            key, duration, entry.Key, entry.Duration));
        if (index < 0)
        {
            document = null!;
            return false;
        }
        var entry = _items[index];
        _items.RemoveAt(index);
        _items.Insert(0, entry with { Duration = duration > 0 ? duration : entry.Duration });
        document = entry.Document;
        return true;
    }

    public void Put(string key, long duration, LyricsDocument document)
    {
        if (string.IsNullOrEmpty(key)) return;
        _items.RemoveAll(entry => entry.Key == key);
        _items.Insert(0, new Entry(key, duration, document));
        if (_items.Count > _capacity) _items.RemoveAt(_items.Count - 1);
    }
}
