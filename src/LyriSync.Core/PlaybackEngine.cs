namespace LyriSync.Core;

public enum EngineActionKind
{
    Play,
    Pause,
    Seek,
}

public sealed record EngineAction(
    EngineActionKind Kind,
    long TargetMs = 0,
    bool PlayAfter = true,
    string Reason = "");

public enum CountdownKind
{
    None,
    Resume,
    Loop,
}

public sealed class EngineView
{
    public bool LoopEnabled { get; init; }
    public int LoopSentence { get; init; } = -1;
    public bool AutoPauseEnabled { get; init; }
    public double PauseSeconds { get; init; } = 5;
    public int ActiveSentence { get; init; } = -1;
    public int CursorSentence { get; init; } = -1;
    public bool CountdownActive { get; init; }
    public string CountdownMode { get; init; } = "none";
    public long CountdownRemainingMs { get; init; }
    public DateTime CountdownEndsUtc { get; init; }
}

/// <summary>
/// Deterministic "sing-along" state machine. It only decides what should happen and returns
/// actions; the host executes them (SMTC play/pause + QQ Music CLI seek). This keeps the
/// boundary logic testable without a running QQ Music client.
/// </summary>
public sealed class PlaybackEngine
{
    private const long BoundaryLeadMs = 40;
    private const long MinBoundaryGap = 0; // boundaries are driven by actual line timing
    private const double CountdownPlaybackGraceMs = 700;

    private readonly HashSet<int> _fired = new();
    private long? _prevPositionMs;
    private long? _pendingPositionSeekMs;
    private DateTime _pendingPositionSeekUntilUtc;
    private long _suppressBelowMs;
    private DateTime _suppressUntilUtc = DateTime.MinValue;
    private DateTime _cursorLockedUntilUtc = DateTime.MinValue;

    private CountdownKind _countdownKind = CountdownKind.None;
    private DateTime _countdownDeadlineUtc;
    private DateTime _countdownStartedUtc;
    private int _countdownLoopSentence = -1;

    public LyricsDocument? Lyrics { get; private set; }
    public bool LoopEnabled { get; private set; }
    public int LoopSentence { get; private set; } = -1;
    public bool AutoPauseEnabled { get; private set; }
    public double PauseSeconds { get; private set; } = 5;
    public int CursorSentence { get; private set; } = -1;
    public int ActiveSentence { get; private set; } = -1;
    public CountdownKind CountdownKind => _countdownKind;
    public bool CountdownActive => _countdownKind != CountdownKind.None;
    public int CountdownLoopSentence => _countdownLoopSentence;
    public DateTime CountdownDeadlineUtc => _countdownDeadlineUtc;

    public PlaybackEngine(bool autoPauseEnabled = false, double pauseSeconds = 5)
    {
        AutoPauseEnabled = autoPauseEnabled;
        PauseSeconds = Math.Clamp(pauseSeconds, 1, 30);
    }

    public void Configure(bool autoPauseEnabled, double pauseSeconds)
    {
        AutoPauseEnabled = autoPauseEnabled;
        PauseSeconds = Math.Clamp(pauseSeconds, 1, 30);
    }

    /// <summary>
    /// Called when the playing song changes (null) and again when its lyrics become available.
    /// A new track always disarms sentence loop and any running countdown.
    /// </summary>
    public void SetLyrics(LyricsDocument? lyrics)
    {
        Lyrics = lyrics;
        LoopEnabled = false;
        LoopSentence = -1;
        CancelCountdown();
        _fired.Clear();
        _prevPositionMs = null;
        CursorSentence = -1;
        ActiveSentence = lyrics is null ? -1 : FindActiveSentence(lyrics, 0);
        _pendingPositionSeekMs = null;
        _cursorLockedUntilUtc = DateTime.MinValue;
        _suppressUntilUtc = DateTime.MinValue;
        _suppressBelowMs = 0;
    }

    public static int FindActiveSentence(LyricsDocument? lyrics, long positionMs)
    {
        if (lyrics is null) return -1;
        var result = -1;
        for (var i = 0; i < lyrics.Sentences.Count; i++)
        {
            if (lyrics.Sentences[i].StartMs <= positionMs + 15) result = i;
            else break;
        }
        return result;
    }

    public IReadOnlyList<EngineAction> Tick(PlaybackSnapshot snapshot, DateTime nowUtc)
    {
        if (Lyrics is null || Lyrics.Sentences.Count == 0)
        {
            ActiveSentence = -1;
            _prevPositionMs = null;
            if (!snapshot.Connected) CancelCountdown();
            return Array.Empty<EngineAction>();
        }

        if (!snapshot.Connected)
        {
            ActiveSentence = -1;
            _prevPositionMs = null;
            CancelCountdown();
            return Array.Empty<EngineAction>();
        }

        var pos = Math.Max(0, snapshot.PositionMs);
        ActiveSentence = FindActiveSentence(Lyrics, pos);

        if (_pendingPositionSeekMs is long expected)
        {
            var reached = Math.Abs(pos - expected) <= 1100;
            if (!reached && nowUtc < _pendingPositionSeekUntilUtc)
            {
                // Suppress old position samples for a manual drag in either direction.
                _prevPositionMs = null;
                return Array.Empty<EngineAction>();
            }

            _pendingPositionSeekMs = null;
            _prevPositionMs = null;
            if (!reached)
            {
                _suppressUntilUtc = DateTime.MinValue;
                _cursorLockedUntilUtc = DateTime.MinValue;
                AlignPositionSeekCursor(pos);
            }
        }


        if (_countdownKind != CountdownKind.None)
        {
            _prevPositionMs = pos;

            // Someone resumed playback from outside LyriSync while we were waiting.
            if (snapshot.IsPlaying && (nowUtc - _countdownStartedUtc).TotalMilliseconds > CountdownPlaybackGraceMs)
            {
                CancelCountdown();
            }
            else if (nowUtc >= _countdownDeadlineUtc)
            {
                return CompleteCountdown(nowUtc);
            }
            else
            {
                LockCursorWhileLooping();
                return Array.Empty<EngineAction>();
            }
        }

        LockCursorWhileLooping();

        // While catching up to a requested seek target, stay quiet. Otherwise a floor-second
        // seek could land in the previous line and trigger its loop/auto-pause boundary.
        if (nowUtc < _suppressUntilUtc && pos < _suppressBelowMs)
        {
            _prevPositionMs = pos;
            return Array.Empty<EngineAction>();
        }

        if (!LoopEnabled && ActiveSentence >= 0 && nowUtc >= _cursorLockedUntilUtc)
            CursorSentence = ActiveSentence;
        if (LoopEnabled && LoopSentence >= 0) CursorSentence = LoopSentence;

        var prev = _prevPositionMs;
        _prevPositionMs = pos;

        // A backward rewind makes the line boundary eligible to fire again.
        _fired.RemoveWhere(index =>
            index < 0 || index >= Lyrics.Sentences.Count ||
            pos < Lyrics.Sentences[index].EndMs - 1200);

        if (prev is null) return Array.Empty<EngineAction>();

        var delta = pos - prev.Value;
        if (delta < -400)
        {
            // A real rewind (including one done while paused) makes every line boundary
            // eligible to fire again. Do not auto-pause on the seek itself.
            _fired.Clear();
            _prevPositionMs = pos;
            return Array.Empty<EngineAction>();
        }
        if (!snapshot.IsPlaying) return Array.Empty<EngineAction>();

        if (delta > 2500)
        {
            // Natural playback at 80–100 ms polling never jumps this far. Treat it as an
            // external seek; don't auto-pause for a boundary the user jumped over.
            _prevPositionMs = pos;
            return Array.Empty<EngineAction>();
        }

        // The loop target has priority if several boundaries fall into one poll interval.
        if (LoopEnabled && LoopSentence >= 0 && LoopSentence < Lyrics.Sentences.Count)
        {
            var loopLine = Lyrics.Sentences[LoopSentence];
            if (Crossed(prev.Value, pos, loopLine))
            {
                _fired.Add(LoopSentence);
                if (AutoPauseEnabled)
                {
                    StartCountdown(CountdownKind.Loop, LoopSentence, nowUtc);
                    return new[] { new EngineAction(EngineActionKind.Pause, Reason: "sentence-end-pause") };
                }

                var target = loopLine.StartMs;
                PrepareForSeek(target, nowUtc);
                return new[] { new EngineAction(EngineActionKind.Seek, target, PlayAfter: true, Reason: "loop-sentence") };
            }
        }

        if (AutoPauseEnabled)
        {
            var hit = -1;
            long firstBoundary = long.MaxValue;
            for (var i = 0; i < Lyrics.Sentences.Count; i++)
            {
                if (_fired.Contains(i)) continue;
                var line = Lyrics.Sentences[i];
                if (!Crossed(prev.Value, pos, line)) continue;
                var boundary = line.EndMs - BoundaryLeadMs;
                if (boundary < firstBoundary)
                {
                    firstBoundary = boundary;
                    hit = i;
                }
            }

            if (hit >= 0)
            {
                _fired.Add(hit);
                StartCountdown(CountdownKind.Resume, -1, nowUtc);
                return new[] { new EngineAction(EngineActionKind.Pause, Reason: "sentence-end-pause") };
            }
        }

        return Array.Empty<EngineAction>();
    }

    public IReadOnlyList<EngineAction> TogglePlay(PlaybackSnapshot snapshot)
    {
        if (!snapshot.Connected) return Array.Empty<EngineAction>();
        if (CountdownActive)
        {
            CancelCountdown();
            return new[] { new EngineAction(EngineActionKind.Play, Reason: "user-resume") };
        }

        return snapshot.IsPlaying
            ? new[] { new EngineAction(EngineActionKind.Pause, Reason: "user-pause") }
            : new[] { new EngineAction(EngineActionKind.Play, Reason: "user-play") };
    }

    public IReadOnlyList<EngineAction> SetLoop(bool enabled, PlaybackSnapshot snapshot, DateTime nowUtc)
    {
        if (Lyrics is null || Lyrics.Sentences.Count == 0)
        {
            LoopEnabled = false;
            LoopSentence = -1;
            return Array.Empty<EngineAction>();
        }

        if (!enabled)
        {
            LoopEnabled = false;
            LoopSentence = -1;
            if (CountdownActive && _countdownKind == CountdownKind.Loop)
            {
                _countdownKind = CountdownKind.Resume;
                _countdownLoopSentence = -1;
            }
            return Array.Empty<EngineAction>();
        }

        var pos = Math.Max(0, snapshot.PositionMs);
        var active = FindActiveSentence(Lyrics, pos);
        var idx = CursorSentence >= 0 ? CursorSentence : active;
        // Toggling loop in the silent gap after a line usually means "repeat what I just
        // heard", while a gap before the first word means "start from the first line".
        if (idx == active && active >= 0 && active + 1 < Lyrics.Sentences.Count &&
            pos > Lyrics.Sentences[active].EndMs)
            idx = active + 1;
        if (idx < 0) idx = Math.Min(Math.Max(active, 0), Lyrics.Sentences.Count - 1);

        LoopEnabled = true;
        LoopSentence = idx;
        CursorSentence = idx;
        return Array.Empty<EngineAction>();
    }

    public IReadOnlyList<EngineAction> SetAutoPause(bool enabled, PlaybackSnapshot snapshot, DateTime nowUtc)
    {
        AutoPauseEnabled = enabled;
        if (enabled || !CountdownActive) return Array.Empty<EngineAction>();

        // Turning auto-pause off while paused at a line boundary should not strand playback.
        var kind = _countdownKind;
        var loopIdx = _countdownLoopSentence;
        CancelCountdown();
        if (kind == CountdownKind.Loop && LoopEnabled && loopIdx >= 0 &&
            Lyrics is not null && loopIdx < Lyrics.Sentences.Count)
        {
            var target = Lyrics.Sentences[loopIdx].StartMs;
            PrepareForSeek(target, nowUtc);
            return new[] { new EngineAction(EngineActionKind.Seek, target, PlayAfter: true, Reason: "auto-pause-off-loop") };
        }
        return new[] { new EngineAction(EngineActionKind.Play, Reason: "auto-pause-off-resume") };
    }

    public IReadOnlyList<EngineAction> SetPauseSeconds(double seconds, DateTime nowUtc)
    {
        var newSeconds = Math.Clamp(seconds, 1, 30);
        if (CountdownActive)
        {
            var remaining = Math.Max(0, (_countdownDeadlineUtc - nowUtc).TotalMilliseconds);
            var updated = remaining + (newSeconds - PauseSeconds) * 1000.0;
            _countdownDeadlineUtc = nowUtc + TimeSpan.FromMilliseconds(Math.Max(0, updated));
        }
        PauseSeconds = newSeconds;
        return Array.Empty<EngineAction>();
    }


    /// <summary>Seek the current track to an absolute position using the existing whole-second player command.</summary>
    public IReadOnlyList<EngineAction> SeekToPosition(long positionMs, PlaybackSnapshot snapshot, DateTime nowUtc)
    {
        if (!snapshot.Connected || snapshot.DurationMs <= 0) return Array.Empty<EngineAction>();

        // Native QQ Music seek accepts whole seconds. Do not target the track's exact end.
        var target = Math.Clamp(positionMs, 0, Math.Max(0, snapshot.DurationMs - 1));
        target = target / 1000 * 1000;

        CancelCountdown();
        AlignPositionSeekCursor(target);
        PrepareForSeek(target, nowUtc);
        _pendingPositionSeekMs = target;
        _pendingPositionSeekUntilUtc = nowUtc.AddSeconds(3);
        return new[] { new EngineAction(EngineActionKind.Seek, target, PlayAfter: snapshot.IsPlaying, Reason: "seek-position") };
    }

    private void AlignPositionSeekCursor(long positionMs)
    {
        var index = FindActiveSentence(Lyrics, positionMs);
        // Gaps and the prelude/outro must not be pulled back into an old sentence loop.
        if (Lyrics is null || index < 0 || index >= Lyrics.Sentences.Count ||
            positionMs < Lyrics.Sentences[index].StartMs || positionMs >= Lyrics.Sentences[index].EndMs)
            index = -1;

        CursorSentence = index;
        if (LoopEnabled)
        {
            LoopEnabled = index >= 0;
            LoopSentence = index;
        }
    }

    public void PositionSeekFailed(PlaybackSnapshot snapshot)
    {
        if (_pendingPositionSeekMs is null) return;
        _pendingPositionSeekMs = null;
        _prevPositionMs = null;
        _suppressUntilUtc = DateTime.MinValue;
        _cursorLockedUntilUtc = DateTime.MinValue;
        AlignPositionSeekCursor(snapshot.PositionMs);
    }
    public IReadOnlyList<EngineAction> SeekToSentence(int sentenceIndex, PlaybackSnapshot snapshot, DateTime nowUtc)
        => SeekInternal(sentenceIndex, null, snapshot, nowUtc, "seek-sentence");

    public IReadOnlyList<EngineAction> SeekToWord(int sentenceIndex, int tokenIndex, PlaybackSnapshot snapshot, DateTime nowUtc)
        => SeekInternal(sentenceIndex, tokenIndex, snapshot, nowUtc, "seek-word");

    public IReadOnlyList<EngineAction> SkipSentence(int delta, PlaybackSnapshot snapshot, DateTime nowUtc)
    {
        if (Lyrics is null || Lyrics.Sentences.Count == 0) return Array.Empty<EngineAction>();
        var active = FindActiveSentence(Lyrics, snapshot.PositionMs);
        int baseIndex;
        if (LoopEnabled && LoopSentence >= 0) baseIndex = LoopSentence;
        else if (CursorSentence >= 0) baseIndex = CursorSentence;
        else baseIndex = active;

        int target;
        if (baseIndex < 0)
        {
            if (delta <= 0) return Array.Empty<EngineAction>();
            target = 0;
        }
        else
        {
            target = baseIndex + delta;
        }

        if (target < 0 || target >= Lyrics.Sentences.Count) return Array.Empty<EngineAction>();
        return SeekToSentence(target, snapshot, nowUtc);
    }

    public EngineView GetView(PlaybackSnapshot snapshot, DateTime nowUtc)
    {
        var remaining = CountdownActive
            ? Math.Max(0, (_countdownDeadlineUtc - nowUtc).TotalMilliseconds)
            : 0;
        return new EngineView
        {
            LoopEnabled = LoopEnabled,
            LoopSentence = LoopEnabled ? LoopSentence : -1,
            AutoPauseEnabled = AutoPauseEnabled,
            PauseSeconds = PauseSeconds,
            // In single-sentence loop mode the stage is locked to the loop target. QQ Music
            // seeks in whole seconds, so after a loop seek the audio can briefly still be in
            // the previous line's tail; showing that tail would make the stage flicker.
            ActiveSentence = Lyrics is null
                ? -1
                : LoopEnabled && LoopSentence >= 0 && LoopSentence < Lyrics.Sentences.Count
                    ? LoopSentence
                    : FindActiveSentence(Lyrics, snapshot.PositionMs),
            CursorSentence = CursorSentence,
            CountdownActive = CountdownActive,
            CountdownMode = _countdownKind switch
            {
                CountdownKind.Loop => "loop",
                CountdownKind.Resume => "resume",
                _ => "none",
            },
            CountdownRemainingMs = (long)Math.Ceiling(remaining),
            CountdownEndsUtc = CountdownActive ? _countdownDeadlineUtc : default,
        };
    }

    private IReadOnlyList<EngineAction> SeekInternal(
        int sentenceIndex, int? tokenIndex, PlaybackSnapshot snapshot, DateTime nowUtc, string reason)
    {
        if (Lyrics is null || sentenceIndex < 0 || sentenceIndex >= Lyrics.Sentences.Count)
            return Array.Empty<EngineAction>();
        var sentence = Lyrics.Sentences[sentenceIndex];
        long target;
        if (tokenIndex is int ti)
        {
            if (ti < 0 || ti >= sentence.Tokens.Count) return Array.Empty<EngineAction>();
            var token = sentence.Tokens[ti];
            if (token.Kind != "word") return Array.Empty<EngineAction>();
            target = Math.Max(0, token.StartMs);
        }
        else
        {
            target = Math.Max(0, sentence.StartMs);
        }

        CancelCountdown();
        if (LoopEnabled)
        {
            LoopEnabled = true;
            LoopSentence = sentenceIndex;
        }
        CursorSentence = sentenceIndex;
        PrepareForSeek(target, nowUtc);
        return new[]
        {
            new EngineAction(EngineActionKind.Seek, target, PlayAfter: snapshot.IsPlaying, Reason: reason),
        };
    }

    private IReadOnlyList<EngineAction> CompleteCountdown(DateTime nowUtc)
    {
        var kind = _countdownKind;
        var loopIdx = _countdownLoopSentence;
        CancelCountdown();

        if (kind == CountdownKind.Loop && LoopEnabled && Lyrics is not null &&
            loopIdx >= 0 && loopIdx < Lyrics.Sentences.Count)
        {
            var target = Lyrics.Sentences[loopIdx].StartMs;
            PrepareForSeek(target, nowUtc);
            return new[] { new EngineAction(EngineActionKind.Seek, target, PlayAfter: true, Reason: "countdown-loop") };
        }

        return new[] { new EngineAction(EngineActionKind.Play, Reason: "countdown-resume") };
    }

    private static bool Crossed(long prev, long pos, LyricSentence line)
    {
        if (line.EndMs <= line.StartMs + MinBoundaryGap) return false;
        var boundary = line.EndMs - BoundaryLeadMs;
        return prev < boundary && pos >= boundary;
    }

    private void PrepareForSeek(long targetMs, DateTime nowUtc)
    {
        _pendingPositionSeekMs = null;
        _fired.Clear();
        _prevPositionMs = null;
        _suppressBelowMs = Math.Max(0, targetMs - 20);
        _suppressUntilUtc = nowUtc.AddSeconds(5);
        _cursorLockedUntilUtc = nowUtc.AddSeconds(1.6);
    }

    private void StartCountdown(CountdownKind kind, int loopSentence, DateTime nowUtc)
    {
        _countdownKind = kind;
        _countdownLoopSentence = loopSentence;
        _countdownStartedUtc = nowUtc;
        _countdownDeadlineUtc = nowUtc.AddSeconds(PauseSeconds);
    }

    private void CancelCountdown()
    {
        _countdownKind = CountdownKind.None;
        _countdownLoopSentence = -1;
        _countdownDeadlineUtc = default;
    }

    private void LockCursorWhileLooping()
    {
        if (LoopEnabled && LoopSentence >= 0) CursorSentence = LoopSentence;
    }
}
