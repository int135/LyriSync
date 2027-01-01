namespace LyriSync.Core;

/// <summary>One sample of QQ Music's system media session (SMTC).</summary>
public sealed class PlaybackSnapshot
{
    public bool Connected { get; init; }
    public bool IsPlaying { get; init; }
    public string Status { get; init; } = "none";
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Album { get; init; } = "";
    public long PositionMs { get; init; }
    public long DurationMs { get; init; }
    /// <summary>Instant at which PositionMs was valid (capture time after SMTC extrapolation).</summary>
    public DateTime CapturedAtUtc { get; init; }
    public DateTime TimelineUpdatedAtUtc { get; init; }
    public double? PlaybackRate { get; init; }
    public string MediaStatus { get; init; } = "";

    /// <summary>Return a copy whose position is valid at a new reference instant.</summary>
    public PlaybackSnapshot WithPosition(long positionMs, DateTime capturedAtUtc) => new()
    {
        Connected = Connected,
        IsPlaying = IsPlaying,
        Status = Status,
        Title = Title,
        Artist = Artist,
        Album = Album,
        PositionMs = positionMs,
        DurationMs = DurationMs,
        CapturedAtUtc = capturedAtUtc,
        TimelineUpdatedAtUtc = TimelineUpdatedAtUtc,
        PlaybackRate = PlaybackRate,
        MediaStatus = MediaStatus,
    };
}

public sealed class LyricToken
{
    public int Index { get; set; }
    public string Text { get; set; } = "";
    public string Raw { get; set; } = "";
    public string Kind { get; set; } = "word";
    public long StartMs { get; set; }
    public long EndMs { get; set; }
    public bool LeadSpace { get; set; }
    public bool TrailSpace { get; set; }
    public bool IsCjk { get; set; }
    public string? Ipa { get; set; }
    public string? WeakIpa { get; set; }
    public bool LinkToNext { get; set; }
    public string? LinkHint { get; set; }
}

public sealed class LyricSentence
{
    public int Index { get; set; }
    public long StartMs { get; set; }
    public long EndMs { get; set; }
    public string PlainText { get; set; } = "";
    public string Script { get; set; } = "other";
    public bool IsCredit { get; set; }
    /// <summary>Legacy single companion projection; translation takes precedence.</summary>
    public string SecondaryText { get; set; } = "";
    public string TranslationText { get; set; } = "";
    public string RomanizationText { get; set; } = "";
    /// <summary>Reading tokens with their supplied times, never synthesized from original words.</summary>
    public List<LyricToken> RomanizationTokens { get; set; } = new();
    public List<LyricToken> Tokens { get; set; } = new();
}

public sealed class LyricsDocument
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public string Source { get; set; } = "";
    public string TrackKey { get; set; } = "";
    /// <summary>original, romanization or translation — tells the UI when only a derived version was found.</summary>
    public string Variant { get; set; } = "original";
    public string VariantLabel { get; set; } = "";
    /// <summary>translation or romanization; empty when the song has no companion line.</summary>
    public string SecondaryKind { get; set; } = "";
    public string SecondaryLabel { get; set; } = "";
    public string TranslationLabel { get; set; } = "";
    public string RomanizationLabel { get; set; } = "";
    public bool HasSecondary => Sentences.Any(sentence => !string.IsNullOrWhiteSpace(sentence.SecondaryText)
        || !string.IsNullOrWhiteSpace(sentence.TranslationText) || !string.IsNullOrWhiteSpace(sentence.RomanizationText));
    public List<LyricSentence> Sentences { get; set; } = new();
    public int WordCount { get; set; }
    // At most one already-supplied alternate derived track while waiting for an
    // original. Internal only: never part of the UI payload or saved settings.
    internal List<LyricsDocument> PendingDerived { get; } = new();
}

/// <summary>A lyric candidate extracted from one &lt;QrcInfos&gt; block.</summary>
public sealed record LyricsCandidate(
    string Title,
    string Artist,
    string Album,
    string Content,
    string Source,
    string? VariantHint = null);
