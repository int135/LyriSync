using LyriSync.Core;

namespace LyriSync.Tests;

public class PlaybackPositionEstimatorTests
{
    private static readonly DateTime CapturedAt = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Position_is_extrapolated_from_smtc_last_updated_time()
    {
        var position = PlaybackPositionEstimator.ResolveTimelinePosition(
            reportedPositionMs: 10_000,
            reportedAtUtc: CapturedAt.AddMilliseconds(-220),
            capturedAtUtc: CapturedAt,
            isPlaying: true,
            playbackRate: 1.0,
            durationMs: 60_000);

        Assert.Equal(10_220, position);
    }

    [Fact]
    public void Playback_rate_and_stale_timestamp_cap_are_respected()
    {
        var position = PlaybackPositionEstimator.ResolveTimelinePosition(
            reportedPositionMs: 10_000,
            reportedAtUtc: CapturedAt.AddSeconds(-10),
            capturedAtUtc: CapturedAt,
            isPlaying: true,
            playbackRate: 1.5,
            durationMs: 60_000);

        Assert.Equal(11_800, position);
    }

    [Fact]
    public void Paused_position_does_not_advance()
    {
        var position = PlaybackPositionEstimator.ResolveTimelinePosition(
            reportedPositionMs: 10_000,
            reportedAtUtc: CapturedAt.AddMilliseconds(-500),
            capturedAtUtc: CapturedAt,
            isPlaying: false,
            playbackRate: 1.0,
            durationMs: 60_000);

        Assert.Equal(10_000, position);
    }

    [Fact]
    public void Position_is_clamped_to_track_duration()
    {
        var position = PlaybackPositionEstimator.ResolveTimelinePosition(
            reportedPositionMs: 59_900,
            reportedAtUtc: CapturedAt.AddMilliseconds(-300),
            capturedAtUtc: CapturedAt,
            isPlaying: true,
            playbackRate: 1.0,
            durationMs: 60_000);

        Assert.Equal(60_000, position);
    }

    [Fact]
    public void Invalid_playback_rate_falls_back_to_normal_speed()
    {
        var position = PlaybackPositionEstimator.ResolveTimelinePosition(
            reportedPositionMs: 1_000,
            reportedAtUtc: CapturedAt.AddMilliseconds(-200),
            capturedAtUtc: CapturedAt,
            isPlaying: true,
            playbackRate: 0,
            durationMs: 60_000);

        Assert.Equal(1_200, position);
    }

    [Fact]
    public void Snapshot_advance_uses_capture_time_and_only_runs_while_playing()
    {
        var playing = new PlaybackSnapshot
        {
            Connected = true,
            IsPlaying = true,
            PositionMs = 5_000,
            DurationMs = 30_000,
            CapturedAtUtc = CapturedAt,
            PlaybackRate = 1.0,
        };
        var paused = new PlaybackSnapshot
        {
            Connected = true,
            IsPlaying = false,
            PositionMs = 5_000,
            DurationMs = 30_000,
            CapturedAtUtc = CapturedAt,
            PlaybackRate = 1.0,
        };

        Assert.Equal(5_150, PlaybackPositionEstimator.Advance(playing, CapturedAt.AddMilliseconds(150)));
        Assert.Equal(5_000, PlaybackPositionEstimator.Advance(paused, CapturedAt.AddMilliseconds(150)));
    }
}
