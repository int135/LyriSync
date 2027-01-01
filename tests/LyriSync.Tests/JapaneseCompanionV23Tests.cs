using LyriSync.Core;

namespace LyriSync.Tests;

/// <summary>Invented Japanese strings and timestamps, no live songs or retrieval.</summary>
public class JapaneseCompanionV23Tests
{
    private const string Original =
        "[1000,500]かき(1000,200)くけこ(1200,300)\n" +
        "[2700,500]きら(2700,200)きらな(2900,300)\n" +
        "[4800,500]ここ(4800,200)にある(5000,300)";
    private const string Reading =
        "[1000,500]ka (1000,100)ki (1100,100)ku (1200,100)ke (1300,100)ko(1400,100)\n" +
        "[2700,500]ki (2700,100)ra (2800,100)ki (2900,100)ra (3000,100)na(3100,100)\n" +
        "[4800,500]ko (4800,100)ko (4900,100)ni (5000,100)a (5100,100)ru(5200,100)";
    private const string ShiftedReading =
        "[1300,500]ka (1300,100)ki (1400,100)ku (1500,100)ke (1600,100)ko(1700,100)\n" +
        "[3000,500]ki (3000,100)ra (3100,100)ki (3200,100)ra (3300,100)na(3400,100)\n" +
        "[5100,500]ko (5100,100)ko (5200,100)ni (5300,100)a (5400,100)ru(5500,100)";
    private const string Translation =
        "[1000,500]测试行一\n[2700,500]测试行二\n[4800,500]测试行三";
    private static LyricsCandidate C(string content, string? hint = null, string artist = "Example Unit", string album = "Fixture")
        => new("Synthetic Test", artist, album, content, "synthetic", hint);
    private static LyricsDocument Choose(params LyricsCandidate[] candidates)
        => LyricsSelector.Select(candidates, "Synthetic Test", "Example Unit")!;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reading_with_lower_metadata_score_is_not_discarded(bool reversed)
    {
        var candidates = new[] { C(Original), C(Translation,"translation"), C(Reading,artist:"") };
        var doc = Choose(reversed ? candidates.Reverse().ToArray() : candidates);
        Assert.Equal("original", doc.Variant);
        Assert.Equal("かきくけこ", doc.Sentences[0].PlainText);
        Assert.Equal("测试行一", doc.Sentences[0].TranslationText);
        Assert.Equal("ka ki ku ke ko", doc.Sentences[0].RomanizationText);
        Assert.Equal(5, doc.Sentences[0].RomanizationTokens.Count(t => t.Kind == "word"));
    }

    [Fact]
    public void Aligned_explicit_reading_with_unsplit_romanization_is_preserved()
    {
        var doc = Choose(C(Original), C("[1000,500]kakikukeko\n[2700,500]kirakirana\n[4800,500]kokoniaru","romanization",artist:""));
        Assert.Equal("kakikukeko", doc.Sentences[0].RomanizationText);
        Assert.Empty(doc.Sentences[0].RomanizationTokens);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Example Unit")]
    public void Consistent_unique_reading_offset_compensated_without_mutating_times(string artist)
    {
        var doc = Choose(C(Original), C(Translation, "translation"), C(ShiftedReading, "romanization", artist));
        Assert.All(doc.Sentences, s => Assert.NotEmpty(s.RomanizationText));
        Assert.Equal(1000, doc.Sentences[0].StartMs);
        Assert.Equal(1300, doc.Sentences[0].RomanizationTokens[0].StartMs);
        Assert.Equal("测试行一", doc.Sentences[0].TranslationText);
    }

    [Fact]
    public void Inconsistent_offset_is_not_fabricated()
    {
        var doc = Choose(C(Original), C(ShiftedReading.Replace("[3000,500]","[3300,500]"), "romanization",artist:""));
        Assert.All(doc.Sentences, s => Assert.Empty(s.RomanizationText));
    }

    [Fact]
    public void No_matching_for_conflicting_known_identity()
    {
        var doc = Choose(C(Original), C(Reading, "romanization", artist:"Other Artist"));
        Assert.All(doc.Sentences, s => Assert.Empty(s.RomanizationText));
        doc = Choose(C(Original), C(Reading, "romanization", artist:"",album:"Other Album"));
        Assert.All(doc.Sentences, s => Assert.Empty(s.RomanizationText));
    }

    [Fact]
    public void Conflicting_alternatives_are_not_guessed()
    {
        var conflicting = Reading.Replace("ka (1000,100)","na (1000,100)");
        var doc = Choose(C(Original), C(Reading, "romanization", artist:""),
            C(conflicting, "romanization", artist:""));
        Assert.Empty(doc.Sentences[0].RomanizationText);
        Assert.Equal("ki ra ki ra na", doc.Sentences[1].RomanizationText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Alternate_supplied_derived_tracks_survive_until_original_arrives(bool readingFirst)
    {
        var reading = Choose(C(Reading, "romanization"));
        var translation = Choose(C(Translation,"translation"));
        var derived = readingFirst ? LyricsRefresh.Choose(reading,translation) :
            LyricsRefresh.Choose(translation,reading);
        Assert.NotEqual("original",derived.Variant);
        Assert.DoesNotContain("PendingDerived",System.Text.Json.JsonSerializer.Serialize(derived));
        var doc = LyricsRefresh.Choose(derived,Choose(C(Original)));
        Assert.Equal("original",doc.Variant);
        Assert.Equal("ka ki ku ke ko",doc.Sentences[0].RomanizationText);
        Assert.Equal("测试行一",doc.Sentences[0].TranslationText);
        Assert.Equal("かきくけこ",doc.Sentences[0].PlainText);
    }

    [Fact]
    public void Two_derived_tracks_in_a_single_batch_survive_until_original_arrives()
    {
        var derived = Choose(C(Reading, "romanization"), C(Translation,"translation"));
        Assert.NotEqual("original",derived.Variant);
        var original = LyricsRefresh.Choose(derived,Choose(C(Original)));
        Assert.Equal("ka ki ku ke ko",original.Sentences[0].RomanizationText);
        Assert.Equal("测试行一",original.Sentences[0].TranslationText);
    }

    [Fact]
    public void Derived_update_does_not_import_pending_track_from_wrong_recording()
    {
        var reading = Choose(C(Reading, "romanization", album:"Other Album"));
        var translation = Choose(C(Translation,"translation"));
        var derived = LyricsRefresh.Choose(reading,translation);
        var original = LyricsRefresh.Choose(translation,Choose(C(Original)));
        Assert.Same(reading,derived);
        Assert.Empty(original.Sentences[0].RomanizationText);
    }
}
