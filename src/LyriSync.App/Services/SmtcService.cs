using LyriSync.Core;
using Windows.Media.Control;

namespace LyriSync.App.Services;

/// <summary>Reads QQ Music's Windows System Media Transport Controls session.</summary>
internal sealed class SmtcService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private DateTime _lastManagerAttemptUtc = DateTime.MinValue;

    public string? LastError { get; private set; }

    public async Task<PlaybackSnapshot> PollAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_manager is null)
        {
            if ((DateTime.UtcNow - _lastManagerAttemptUtc).TotalMilliseconds < 2000)
                return Disconnected();
            _lastManagerAttemptUtc = DateTime.UtcNow;
            try
            {
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return Disconnected();
            }
        }

        try
        {
            var qqSessions = _manager.GetSessions()
                .Where(IsQqMusic)
                .ToList();
            if (qqSessions.Count == 0)
            {
                _session = null;
                return Disconnected();
            }

            var chosen = qqSessions.FirstOrDefault(IsPlaying) ??
                         (qqSessions.Contains(_session!) ? _session : null) ??
                         qqSessions[0];
            _session = chosen;

            var media = await chosen.TryGetMediaPropertiesAsync();
            var timeline = chosen.GetTimelineProperties();
            var playback = chosen.GetPlaybackInfo();
            var isPlaying = playback.PlaybackStatus ==
                            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var capturedAt = DateTime.UtcNow;
            var lastUpdatedUtc = timeline.LastUpdatedTime == default
                ? capturedAt
                : timeline.LastUpdatedTime.UtcDateTime;
            var start = timeline.StartTime.TotalMilliseconds;
            var end = timeline.EndTime.TotalMilliseconds;
            var position = timeline.Position.TotalMilliseconds;
            if (end > 0 && start > 0) position -= start;
            if (end > 0 && start > 0) end -= start;
            var positionAtCapture = PlaybackPositionEstimator.ResolveTimelinePosition(
                (long)Math.Round(position),
                lastUpdatedUtc,
                capturedAt,
                isPlaying,
                playback.PlaybackRate,
                end > 0 ? (long)Math.Round(end) : 0);

            return new PlaybackSnapshot
            {
                Connected = true,
                IsPlaying = isPlaying,
                Status = isPlaying ? "playing" : "paused",
                Title = media.Title ?? "",
                Artist = media.Artist ?? "",
                Album = media.AlbumTitle ?? "",
                PositionMs = positionAtCapture,
                DurationMs = Math.Max(0, (long)Math.Round(end)),
                CapturedAtUtc = capturedAt,
                TimelineUpdatedAtUtc = lastUpdatedUtc,
                PlaybackRate = playback.PlaybackRate,
                MediaStatus = playback.PlaybackStatus.ToString(),
            };
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            _session = null;
            _manager = null;
            return Disconnected();
        }
    }

    public async Task<bool> PlayAsync()
    {
        var session = _session;
        if (session is null) return false;
        try
        {
            return await session.TryPlayAsync();
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> PauseAsync()
    {
        var session = _session;
        if (session is null) return false;
        try
        {
            return await session.TryPauseAsync();
        }
        catch
        {
            return false;
        }
    }

    private static bool IsQqMusic(GlobalSystemMediaTransportControlsSession session)
    {
        var id = session.SourceAppUserModelId ?? "";
        return id.Contains("qqmusic", StringComparison.OrdinalIgnoreCase) ||
               id.Contains("tencent.qqmusic", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPlaying(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            return session.GetPlaybackInfo().PlaybackStatus ==
                   GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        }
        catch
        {
            return false;
        }
    }

    private static PlaybackSnapshot Disconnected() => new()
    {
        Connected = false,
        IsPlaying = false,
        Status = "none",
        CapturedAtUtc = DateTime.UtcNow,
    };
}
