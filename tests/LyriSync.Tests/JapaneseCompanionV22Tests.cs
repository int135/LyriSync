using LyriSync.Core;

namespace LyriSync.Tests;

/// <summary>Original sample strings and synthetic timings, no actual song data.</summary>
public class JapaneseCompanionV22Tests
{
    private const string Original =
        "[1000,500]かき(1000,200)くけこ(1200,300)\n[2000,500]きら(2000,200)きらな(2200,300)";
    private const string Reading =
        "[1000,500]ka (1000,100)ki (1100,100)ku (1200,100)ke (1300,100)ko(1400,100)\n" +
        "[2000,500]ki (2000,100)ra (2100,100)ki (2200,100)ra (2300,100)na(2400,100)";
    private const string Translation = "[1000,500]测试读音一\n[2000,500]测试读音二";
    private const string English =
        "[3000,350]The red test panel\n[4000,500]A blue square is here\n[5000,450]We count the blocks";
    private static LyricsCandidate C(string content, string? hint = null, string artist = "Example Unit", string album = "Fixture")
        => new("Reading Fixture", artist, album, content, "synthetic", hint);
    private static LyricsDocument Selection(params LyricsCandidate[] candidates)
        => LyricsSelector.Select(candidates, "Reading Fixture", "Example Unit")!;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mistagged_romaji_cannot_displace_original_in_either_order(bool reverse)
    {
        var original = C(Original, "original");
        var romaji = C(Reading, "original");
        var doc = reverse ? Selection(romaji, original) : Selection(original, romaji);
        Assert.Equal("original", doc.Variant);
        Assert.Equal("かきくけこ", doc.Sentences[0].PlainText);
        Assert.Equal("ka ki ku ke ko", doc.Sentences[0].RomanizationText);
        Assert.Equal(5, doc.Sentences[0].RomanizationTokens.Count(t => t.Kind == "word"));
    }

    [Fact]
    public void Mistagged_romaji_alone_remains_an_explicitly_derived_result()
    {
        var doc = Selection(C(Reading, "original"));
        Assert.Equal("romanization", doc.Variant);
        Assert.False(doc.HasSecondary);
        Assert.All(doc.Sentences, line => Assert.Equal("romanized", line.Script));
    }

    [Fact]
    public void Original_with_missing_artist_can_win_on_two_timed_anchors()
    {
        var doc = Selection(C(Reading, "original"), C(Original, artist: ""), C(Translation, "translation"));
        Assert.Equal("original", doc.Variant);
        Assert.Equal("かきくけこ", doc.Sentences[0].PlainText);
        Assert.Equal("ka ki ku ke ko", doc.Sentences[0].RomanizationText);
        Assert.Equal("测试读音一", doc.Sentences[0].TranslationText);
    }

    [Fact]
    public void Conflicting_lower_score_origins_are_not_guessed()
    {
        var doc = Selection(C(Reading, "original", album:""),
            C(Original, artist:"", album:"Album One"),
            C(Original, artist:"", album:"Album Two"));
        Assert.Equal("romanization", doc.Variant);
    }

    [Theory]
    [InlineData("Different Unit", "Fixture")]
    [InlineData("Example Unit", "Different Album")]
    public void Conflicting_identity_is_not_joined(string artist, string album)
    {
        var doc = Selection(C(Reading, "original"), C(Original, artist: artist, album: album));
        if (doc.Variant == "original")
            Assert.All(doc.Sentences, s => Assert.Empty(s.RomanizationText));
        else
            Assert.Equal("romanization", doc.Variant);
        // A mismatched artist must not outrank the best metadata.
        if (artist != "Example Unit") Assert.Equal("romanization", doc.Variant);
    }

    [Fact]
    public void Mixed_english_romaji_track_cannot_displace_mixed_written_lyrics()
    {
        var doc = Selection(C(Reading + "\n" + English, "original"),
            C(Original + "\n" + English, artist: ""), C(Translation, "translation"));
        Assert.Equal("original", doc.Variant);
        Assert.Equal("かきくけこ", doc.Sentences[0].PlainText);
        Assert.Equal("ka ki ku ke ko", doc.Sentences[0].RomanizationText);
        Assert.Equal("The red test panel", doc.Sentences[2].PlainText);
        Assert.Empty(doc.Sentences[2].RomanizationText);
    }

    [Fact]
    public void Later_original_absorbs_earlier_derived_readings_and_keeps_translation()
    {
        var previous = Selection(C(Reading));
        var incoming = Selection(C(Original), C(Translation, "translation"));
        var doc = LyricsRefresh.Choose(previous, incoming);
        Assert.Same(incoming, doc);
        Assert.Equal("かきくけこ", doc.Sentences[0].PlainText);
        Assert.Equal("ka ki ku ke ko", doc.Sentences[0].RomanizationText);
        Assert.Equal("测试读音一", doc.Sentences[0].TranslationText);
    }

    [Fact]
    public void Later_derived_updates_fill_missing_tracks_without_downgrade()
    {
        var original = Selection(C(Original));
        var reading = Selection(C(Reading));
        var translation = Selection(C(Translation, "translation"));
        Assert.Same(original, LyricsRefresh.Choose(original, reading));
        Assert.Same(original, LyricsRefresh.Choose(original, translation));
        Assert.Equal("ka ki ku ke ko", original.Sentences[0].RomanizationText);
        Assert.Equal("测试读音一", original.Sentences[0].TranslationText);
        Assert.Equal("かきくけこ", original.Sentences[0].PlainText);
    }

    [Fact]
    public void Strongly_syllabified_wrong_label_does_not_downgrade_a_valid_original_even_without_aligned_lines()
    {
        var original = Selection(C(Original));
        var mistagged = QrcParser.ParseContent(Reading.Replace("1000", "1500").Replace("2000", "2500"));
        Assert.Equal("original", mistagged.Variant);
        Assert.Same(original, LyricsRefresh.Choose(original, mistagged));
        Assert.Equal("original", original.Variant);
        Assert.Equal("かきくけこ", original.Sentences[0].PlainText);
    }

    [Fact]
    public void Refresh_does_not_merge_conflicting_recordings()
    {
        var original = Selection(C(Original));
        var unrelated = Selection(C(Reading, album:"Another Recording"));
        Assert.Same(original, LyricsRefresh.Choose(original, unrelated));
        Assert.Empty(original.Sentences[0].RomanizationText);
        var sameMetadata = Selection(C(Reading));
        original.TrackKey = "source-one";
        sameMetadata.TrackKey = "source-two";
        Assert.Same(original, LyricsRefresh.Choose(original, sameMetadata));
        Assert.Empty(original.Sentences[0].RomanizationText);
    }
}
