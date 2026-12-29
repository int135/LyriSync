using LyriSync.Core;

namespace LyriSync.Tests;

public class QrcParserTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static LyricsDocument ParseFixture(string name)
    {
        var candidates = QrcParser.ExtractCandidatesFromXml(Fixture(name), "fixture");
        Assert.Single(candidates);
        return QrcParser.ParseContent(candidates[0].Content, "fixture");
    }

    [Fact]
    public void English_fixture_has_absolute_word_timings_and_credits_are_filtered()
    {
        var doc = ParseFixture("mem_4.xml");
        Assert.Equal("As It Was", doc.Title);
        Assert.Equal("PREP", doc.Artist);
        Assert.NotEmpty(doc.Sentences);
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.StartsWith("As It Was -", StringComparison.Ordinal));
        Assert.StartsWith("Holdin' me back", doc.Sentences[0].PlainText, StringComparison.Ordinal);
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.StartsWith("Lyrics by", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.StartsWith("Composed by", StringComparison.OrdinalIgnoreCase));

        var line = doc.Sentences.Single(s => s.PlainText.StartsWith("I want you to hold out", StringComparison.Ordinal));
        Assert.Equal(16299, line.StartMs);
        Assert.Equal(18827, line.EndMs);

        var words = line.Tokens.Where(t => t.Kind == "word").ToList();
        Assert.Equal(new[] { "I", "want", "you", "to", "hold", "out", "the", "palm", "of", "your", "hand" },
            words.Select(t => t.Text).ToArray());
        Assert.Equal(16299, words[0].StartMs);
        Assert.Equal(16499 + 201, words[1].EndMs);
        Assert.Equal(18523, words[^1].StartMs);
        Assert.Equal(18827, words[^1].EndMs);
    }

    [Fact]
    public void Chinese_fixture_keeps_per_character_tokens_and_removes_credits()
    {
        var doc = ParseFixture("mem_3.xml");
        Assert.Equal("晚秋", doc.Title);
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.StartsWith("晚秋 -", StringComparison.Ordinal));
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.Contains("许建强"));
        Assert.Contains(doc.Sentences, s => s.PlainText == "曾停留风里看着多少的晚秋");

        var line = doc.Sentences.Single(s => s.PlainText == "曾停留风里看着多少的晚秋");
        Assert.Equal(26134, line.StartMs);
        Assert.Equal(29794, line.EndMs);
        var words = line.Tokens.Where(t => t.Kind == "word").ToList();
        Assert.Equal(12, words.Count);
        Assert.Equal("曾", words[0].Text);
        Assert.Equal("秋", words[^1].Text);
        Assert.Equal(29384, words[^1].StartMs);
        Assert.Equal(29794, words[^1].EndMs);
    }

    [Fact]
    public void Xml_entities_are_decoded_and_relative_offset_variant_is_supported()
    {
        const string xml = "<QrcInfos><LyricInfo><Lyric_1 LyricType=\"1\" LyricContent=\"[ti:Test &amp; More]&#10;[ar:A]&#10;[1000,1000]Hello(0,400) world(400,600)&#10;\"/></LyricInfo></QrcInfos>";
        var candidates = QrcParser.ExtractCandidatesFromXml(xml, "unit");
        var candidate = Assert.Single(candidates);
        Assert.Equal("Test & More", candidate.Title);
        var doc = QrcParser.ParseContent(candidate.Content, "unit");
        var line = Assert.Single(doc.Sentences);
        Assert.Equal(1000, line.Tokens[0].StartMs);
        Assert.Equal(1400, line.Tokens[1].StartMs);
        Assert.Equal(2000, line.Tokens[1].EndMs);
    }

    [Fact]
    public void Timed_title_header_is_filtered_even_when_qrc_title_has_descriptors()
    {
        const string xml = "<QrcInfos><LyricInfo><Lyric_1 LyricType=\"1\" LyricContent=\"[ti:Hello (Live at the BBC)]&#10;[ar:Adele]&#10;[al:Test]&#10;[0,5000]Hello(0,500) -(500,500) Adele(1000,500) (Live)(1500,500)&#10;[6000,1000]Rolling(6000,500) in(6500,500)&#10;\"/></LyricInfo></QrcInfos>";
        var candidate = Assert.Single(QrcParser.ExtractCandidatesFromXml(xml, "unit"));
        var doc = QrcParser.ParseContent(candidate.Content, "unit");
        var line = Assert.Single(doc.Sentences);
        Assert.Equal("Rolling in", line.PlainText);
        Assert.Equal(6000, line.StartMs);
    }

    [Fact]
    public void Damaged_timed_line_is_dropped_while_other_lines_survive()
    {
        const string xml = "<QrcInfos><LyricInfo><Lyric_1 LyricType=\"1\" LyricContent=\"[ti:Test]&#10;[ar:Unit]&#10;[0,1000]Hel&#x1;lo(0,1000)&#10;[2000,1000]Good(2000,400) line(2400,600)&#10;\"/></LyricInfo></QrcInfos>";
        var candidate = Assert.Single(QrcParser.ExtractCandidatesFromXml(xml, "unit"));
        var doc = QrcParser.ParseContent(candidate.Content, "unit");
        var line = Assert.Single(doc.Sentences);
        Assert.Equal("Good line", line.PlainText);
        Assert.Equal(2000, line.StartMs);
    }

    [Fact]
    public void Local_qrc_cache_decrypts_with_empty_metadata_and_tiny_header_lines_are_dropped()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "local_qrc_sample.bin"));
        Assert.True(QrcCacheDecryptor.TryDecrypt(bytes, out var xml, out var error), error);
        Assert.Contains("<QrcInfos>", xml, StringComparison.Ordinal);

        var candidate = Assert.Single(QrcParser.ExtractCandidatesFromXml(xml, "unit"));
        Assert.Equal("", candidate.Title);
        var doc = QrcParser.ParseContent(candidate.Content, "unit");
        Assert.NotEmpty(doc.Sentences);
        Assert.Equal("颠覆了天下贪一夜浮夸", doc.Sentences[0].PlainText);
        Assert.Equal(90, doc.Sentences[0].StartMs);
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.Contains("作词", StringComparison.Ordinal));
        Assert.DoesNotContain(doc.Sentences, s => s.PlainText.Contains("真英雄（女生版）-姜姜", StringComparison.Ordinal));
    }
}
