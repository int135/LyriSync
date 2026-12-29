namespace LyriSync.Core;

/// <summary>
/// Windows SMTC reports a timeline position together with LastUpdatedTime. The position is
/// valid at that timestamp, not necessarily at the moment the poll returns; QQ Music itself
/// refreshes the timeline roughly every 200 ms. Extrapolating from LastUpdatedTime and using
/// the playback rate removes that stale-sample lag. The same bounded estimate is used to
/// advance a capture-time snapshot to the moment the host emits a UI state.
/// </summary>
public static class PlaybackPositionEstimator
{
    public const double MaxExtrapolationMs = 1200;
    private const double MinPlaybackRate = 0.25;
    private const double MaxPlaybackRate = 4.0;

    public static long ResolveTimelinePosition(
        long reportedPositionMs,
        DateTime reportedAtUtc,
        DateTime capturedAtUtc,
        bool isPlaying,
        double? playbackRate,
        long durationMs)
    {
        var basePosition = Clamp(reportedPositionMs, durationMs);
        if (!isPlaying) return basePosition;

        var ageMs = (capturedAtUtc - reportedAtUtc).TotalMilliseconds;
        if (!double.IsFinite(ageMs) || ageMs <= 0) return basePosition;

        var advanceMs = Math.Min(ageMs, MaxExtrapolationMs) * ResolveRate(playbackRate);
        return RoundAndClamp(basePosition + advanceMs, durationMs);
    }

    /// <summary>Advance a snapshot's reported position to the supplied instant.</summary>
    public static long Advance(PlaybackSnapshot snapshot, DateTime nowUtc)
    {
        if (!snapshot.Connected) return Clamp(snapshot.PositionMs, snapshot.DurationMs);
        return ResolveTimelinePosition(
            snapshot.PositionMs,
            snapshot.CapturedAtUtc,
            nowUtc,
            snapshot.IsPlaying,
            snapshot.PlaybackRate,
            snapshot.DurationMs);
    }

    private static double ResolveRate(double? playbackRate)
    {
        if (playbackRate is not double rate || !double.IsFinite(rate) || rate <= 0) return 1.0;
        return Math.Clamp(rate, MinPlaybackRate, MaxPlaybackRate);
    }

    private static long Clamp(long positionMs, long durationMs)
    {
        var position = Math.Max(0, positionMs);
        return durationMs > 0 ? Math.Min(position, durationMs) : position;
    }

    private static long RoundAndClamp(double positionMs, long durationMs)
    {
        var rounded = (long)Math.Round(positionMs, MidpointRounding.AwayFromZero);
        return Clamp(rounded, durationMs);
    }
}
