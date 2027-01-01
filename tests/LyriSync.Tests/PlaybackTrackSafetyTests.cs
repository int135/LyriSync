using LyriSync.Core;

namespace LyriSync.Tests;

public sealed class PlaybackTrackSafetyTests
{
    [Theory]
    [InlineData("a", 100000, "b", 100000, false)]
    [InlineData("a", 100000, "a", 102000, false)]
    [InlineData("a", 100000, "a", 100500, true)]
    [InlineData("a", 100000, "a", 0, true)]
    [InlineData("a", 0, "a", 100000, true)]
    [InlineData("", 0, "", 0, false)]
    public void IdentityIsTrackBound(string a, long ad, string b, long bd, bool expected)
        => Assert.Equal(expected, PlaybackTrackSafety.Matches(a, ad, b, bd));

    [Fact]
    public void CacheOnlyKeepsMostRecent()
    {
        var cache = new RecentLyricsCache(2);
        var a = new LyricsDocument();
        cache.Put("a", 100000, a);
        cache.Put("b", 100000, new());
        Assert.True(cache.TryGet("a", 100000, out var hit));
        Assert.Same(a, hit);
        cache.Put("c", 100000, new());
        Assert.Equal(2, cache.Count);
        Assert.False(cache.TryGet("b", 100000, out _));
        Assert.True(cache.TryGet("a", 100000, out _));
    }

    [Fact]
    public void DifferentDurationDoesNotReuseOldDocument()
    {
        var cache = new RecentLyricsCache();
        var first = new LyricsDocument();
        var second = new LyricsDocument();
        cache.Put("a", 100000, first);
        Assert.False(cache.TryGet("a", 102000, out _));
        cache.Put("a", 102000, second);
        Assert.True(cache.TryGet("a", 102000, out var hit));
        Assert.Same(second, hit);
        Assert.False(cache.TryGet("a", 100000, out _));
    }
}
