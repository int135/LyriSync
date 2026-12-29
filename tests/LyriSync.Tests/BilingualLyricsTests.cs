using LyriSync.Core;

namespace LyriSync.Tests;

public class BilingualLyricsTests
{
    private static LyricSentence Sentence(long startMs, string text) => new()
    {
        StartMs = startMs,
        EndMs = startMs + 1000,
        PlainText = text,
    };

    private static LyricsDocument Document(params LyricSentence[] sentences) => new()
    {
        Variant = "original",
        Sentences = sentences.ToList(),
    };

    [Fact]
    public void Lrc_parser_reads_multiple_timestamps_and_centisecond_fractions()
    {
        var lines = LrcParser.Parse(
            "[ti:Test]\n[ar:Artist]\n[00:01.23][01:02.5]Hello\n[00:03.45]World\n[offset:0]\n");

        Assert.Collection(lines,
            line =>
            {
                Assert.Equal(1230, line.StartMs);
                Assert.Equal("Hello", line.Text);
            },
            line =>
            {
                Assert.Equal(62500, line.StartMs);
                Assert.Equal("Hello", line.Text);
            },
            line =>
            {
                Assert.Equal(3450, line.StartMs);
                Assert.Equal("World", line.Text);
            });
    }

    [Fact]
    public void Translation_lrc_is_aligned_per_sentence_and_credits_and_placeholders_are_ignored()
    {
        var document = Document(
            Sentence(1000, "One"),
            Sentence(2000, "Two"),
            Sentence(3000, "Three"),
            Sentence(4000, "Four"));
        var companion = BilingualLyrics.FromTranslationLrc(
            "[ti:Test]\n" +
            "[00:00.00]以下歌词翻译由文曲大模型提供\n" +
            "[00:01.00]第一句\n" +
            "[00:02.00]//\n" +
            "[00:03.01]第三句\n" +
            "[00:04.05]第四句\n");

        Assert.NotNull(companion);
        Assert.Equal("translation", companion.Kind);
        Assert.Equal("中文译文", companion.Label);
        Assert.Equal(3, companion.Lines.Count);
        Assert.DoesNotContain(companion.Lines, line => line.Text == "//");
        Assert.DoesNotContain(companion.Lines, line => line.Text.Contains("歌词翻译"));

        Assert.Equal(3, BilingualLyrics.Apply(document, companion));
        Assert.Equal("中文译文", document.SecondaryLabel);
        Assert.Equal("translation", document.SecondaryKind);
        Assert.Equal("第一句", document.Sentences[0].SecondaryText);
        Assert.Equal("", document.Sentences[1].SecondaryText);
        Assert.Equal("第三句", document.Sentences[2].SecondaryText);
        Assert.Equal("第四句", document.Sentences[3].SecondaryText);
    }

    [Fact]
    public void Companion_line_is_used_only_once_when_original_sentences_are_very_close()
    {
        var document = Document(Sentence(1000, "First"), Sentence(1050, "Second"));
        var companion = BilingualLyrics.FromTranslationLrc("[00:01.00]Only one translation\n");

        Assert.NotNull(companion);
        Assert.Equal(1, BilingualLyrics.Apply(document, companion));
        Assert.Equal("Only one translation", document.Sentences[0].SecondaryText);
        Assert.Equal("", document.Sentences[1].SecondaryText);
    }

    [Fact]
    public void Cantonese_romanization_fills_the_second_line_and_gets_a_cantonese_label()
    {
        var original = Document(
            Sentence(22314, "拦路雨偏似雪花"),
            Sentence(24680, "饮泣的你冻吗"));
        const string roma =
            "[ti:]\n[ar:]\n[al:]\n[offset:0]\n" +
            "[0,500]以下音译标注由AI工具生产\n" +
            "[22314,2097]lan (22314,262)lou (22576,287)yu (22863,315)syut (23758,289)fa (24047,364)\n" +
            "[24680,1957]yan (24680,464)ya (25144,293)di (25437,225)nei (25662,327)dong (25989,248)ma (26937,400)\n";

        var companion = BilingualLyrics.FromRomanizationQrc(roma, original);

        Assert.NotNull(companion);
        Assert.Equal("romanization", companion.Kind);
        Assert.Equal("粤语拼音", companion.Label);
        Assert.Equal(2, BilingualLyrics.Apply(original, companion));
        Assert.Equal("lan lou yu syut fa", original.Sentences[0].SecondaryText);
        Assert.Equal("yan ya di nei dong ma", original.Sentences[1].SecondaryText);
    }

    [Fact]
    public void A_non_original_document_does_not_receive_a_second_line()
    {
        var document = Document(Sentence(1000, "译词正文"));
        document.Variant = "translation";
        var companion = BilingualLyrics.FromTranslationLrc("[00:01.00]译文\n");

        Assert.NotNull(companion);
        Assert.Equal(0, BilingualLyrics.Apply(document, companion));
        Assert.False(document.HasSecondary);
        Assert.Equal("", document.SecondaryLabel);
    }

    [Fact]
    public void Cache_payload_reader_supports_text_beyond_qrc_xml()
    {
        var bytes = File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "local_qrc_sample.bin"));

        Assert.True(QrcCacheDecryptor.TryDecryptText(bytes, out var text, out var error), error);
        Assert.Contains("<QrcInfos>", text, StringComparison.Ordinal);
    }
}
