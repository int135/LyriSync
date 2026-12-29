using LyriSync.Core;

namespace LyriSync.Tests;

public class LyricsSelectorTests
{
    private static List<LyricsCandidate> Candidates(params string[] fixtureNames)
    {
        var list = new List<LyricsCandidate>();
        foreach (var name in fixtureNames)
        {
            var xml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
            list.AddRange(QrcParser.ExtractCandidatesFromXml(xml, name));
        }
        return list;
    }

    [Fact]
    public void Chinese_title_prefers_original_over_transliteration()
    {
        var doc = LyricsSelector.Select(Candidates("mem_0.xml", "mem_3.xml"), "晚秋", "黄凯芹");
        Assert.NotNull(doc);
        Assert.Contains(doc!.Sentences, s => s.PlainText == "曾停留风里看着多少的晚秋");
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.Contains("cang ting"));
        Assert.Equal("original", doc.Variant);
    }

    [Fact]
    public void English_song_is_matched_despite_longer_artist_list()
    {
        var doc = LyricsSelector.Select(Candidates("mem_0.xml", "mem_3.xml", "mem_4.xml"),
            "As It Was", "PREP/Tyler Johnson/Kid Harpoon");
        Assert.NotNull(doc);
        Assert.Equal("As It Was", doc!.Title);
        Assert.Equal("original", doc.Variant);
        Assert.Contains(doc.Sentences, s => s.PlainText.StartsWith("I want you to hold out", StringComparison.Ordinal));
    }

    [Fact]
    public void Chinese_title_with_only_a_romanized_variant_is_marked_as_such()
    {
        var doc = LyricsSelector.Select(Candidates("mem_0.xml"), "晚秋", "黄凯芹");
        Assert.NotNull(doc);
        Assert.Equal("romanization", doc!.Variant);
        Assert.False(string.IsNullOrEmpty(doc.VariantLabel));
        Assert.All(doc.Sentences, sentence => Assert.Equal("romanized", sentence.Script));
    }

    [Fact]
    public void Unrelated_title_returns_null()
    {
        Assert.Null(LyricsSelector.Select(Candidates("mem_3.xml", "mem_4.xml"), "Shape of You", "Ed Sheeran"));
    }

    [Fact]
    public void Latin_title_romanization_loses_to_cjk_original_for_a_cjk_artist()
    {
        const string romanized = "[ti:Shall We Talk]\n[ar:陈奕迅]\n[al:Test]\n[1000,2000]ming(1000,250) yu(1250,250) guong(1500,250) wai(1750,250) ho(2000,250) you(2250,250) ziu(2500,250) dei(2750,250)\n";
        const string original = "[ti:Shall We Talk]\n[ar:陈奕迅]\n[al:Test]\n[1000,2000]明(1000,250) 月(1250,250) 光(1500,250) 辉(1750,250) 照(2000,250) 我(2250,250) 心(2500,250) 房(2750,250)\n";
        var list = new[]
        {
            new LyricsCandidate("Shall We Talk", "陈奕迅", "Test", romanized, "unit"),
            new LyricsCandidate("Shall We Talk", "陈奕迅", "Test", original, "unit"),
        };

        var doc = LyricsSelector.Select(list, "Shall We Talk", "陈奕迅");
        Assert.NotNull(doc);
        Assert.Contains(doc!.Sentences, s => s.PlainText.Contains("明月", StringComparison.Ordinal));
        Assert.Equal("original", doc.Variant);
        Assert.Equal("", doc.VariantLabel);
    }

    [Fact]
    public void Latin_title_with_only_romanized_content_is_marked_as_romanization()
    {
        const string romanized = "[ti:Shall We Talk]\n[ar:陈奕迅]\n[al:Test]\n[1000,2000]ming(1000,250) yu(1250,250) guong(1500,250) wai(1750,250) ho(2000,250) you(2250,250) ziu(2500,250) dei(2750,250)\n";
        var list = new[] { new LyricsCandidate("Shall We Talk", "陈奕迅", "Test", romanized, "unit") };

        var doc = LyricsSelector.Select(list, "Shall We Talk", "陈奕迅");
        Assert.NotNull(doc);
        Assert.Equal("romanization", doc!.Variant);
        Assert.Equal("音译版", doc.VariantLabel);
        Assert.All(doc.Sentences, sentence => Assert.Equal("romanized", sentence.Script));
    }
}
