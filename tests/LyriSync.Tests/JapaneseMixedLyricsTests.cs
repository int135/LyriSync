using LyriSync.Core;

namespace LyriSync.Tests;

public class JapaneseMixedLyricsTests
{
    // Invented lines: the English opening is line-timed, mixed with an annotated Japanese verse.
    private const string Main = "[11000,1600]The blue test panel\n[18000,1200]あおいね\n[23500,1400]はこ(23500,300)です\n";
    private const string Roma = "[18000,1200]a (18000,150)o (18150,150)i (18300,200)na (18500,200)ka(18700,240)\n" +
        "[23500,1400]ha (23500,180)ko (23680,300)de (23980,230)su (24210,200)ka(24410,150)\n";
    private static LyricsCandidate C(string data, string? hint = null) =>
        new("Panel Test", "Example Unit", "Simulation", data, "test", hint);

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void Real_original_wins_in_either_order_even_with_latin_metadata(bool reverse)
    {
        var pool = new[] { C(Main), C(Roma) };
        var doc = LyricsSelector.Select(reverse ? pool.Reverse() : pool, "Panel Test", "Example Unit")!;
        Assert.Equal("original", doc.Variant);
        Assert.Equal(new long[] {11000, 18000, 23500}, doc.Sentences.Select(s => s.StartMs));
        Assert.Equal("The blue test panel", doc.Sentences[0].PlainText);
        Assert.Empty(doc.Sentences[0].Tokens);
        Assert.Empty(doc.Sentences[1].Tokens);
        Assert.Equal("ja", doc.Sentences[1].Script);
        Assert.Equal("はこです", doc.Sentences[2].PlainText);
        Assert.Equal("untimed", doc.Sentences[2].Tokens.Last().Kind);
        Assert.Equal("日语罗马音", doc.SecondaryLabel);
        Assert.Empty(doc.Sentences[0].SecondaryText);
        Assert.NotEmpty(doc.Sentences[1].SecondaryText);
    }

    [Fact]
    public void Explicit_original_outranks_many_alternate_syllables_and_translation_wins_as_companion()
    {
        const string en = "[500,1200]I count the quiet boxes\n[2100,1300]One box is square";
        const string zh = "[500,1200]我点数箱子\n[2100,1300]一个箱子是方的";
        var doc = LyricsSelector.Select(new[] {C(Roma, "romanization"), C(zh, "translation"), C(en, "original")}, "Panel Test", "Example Unit")!;
        Assert.Equal("original", doc.Variant);
        Assert.Equal(500, doc.Sentences[0].StartMs);
        Assert.Equal("en", doc.Sentences[1].Script);
        Assert.Equal("translation", doc.SecondaryKind);
        Assert.Equal("我点数箱子", doc.Sentences[0].SecondaryText);
    }

    [Fact]
    public void Pure_romaji_is_labeled_even_if_no_original_is_available()
    {
        var only = LyricsSelector.Select(new[] {C(Roma)}, "Panel Test", "Example Unit")!;
        Assert.Equal("romanization", only.Variant);
        Assert.False(only.HasSecondary);
    }

    [Fact]
    public void Mixed_English_words_are_not_classified_as_romaji_based_on_short_words_alone()
    {
        var only = LyricsSelector.Select(new[] { C("[11000,1600]I sit on the green test cube\n[14000,1500]We carry a red box to the hall") },
            "Panel Test", "Example Unit")!;
        Assert.Equal("original", only.Variant);
    }

    [Fact]
    public void Untranslated_row_cannot_steal_the_next_rows_exact_translation()
    {
        var doc = QrcParser.ParseContent("[1000,400]あかい\n[1500,500]しかく");
        var comp = BilingualLyrics.FromTranslationLrc("[00:01.50]方形")!;
        Assert.Equal(1, BilingualLyrics.Apply(doc, comp));
        Assert.Empty(doc.Sentences[0].SecondaryText);
        Assert.Equal("方形", doc.Sentences[1].SecondaryText);
    }

    [Fact]
    public void Identical_English_companion_cannot_slide_to_adjacent_japanese_row()
    {
        var doc = QrcParser.ParseContent("[1000,400]Blue panel\n[1600,300]あおい");
        var comp = BilingualLyrics.FromTranslationLrc("[00:01.00]Blue panel")!;
        Assert.Equal(0, BilingualLyrics.Apply(doc, comp));
        Assert.Empty(doc.Sentences[1].SecondaryText);
    }

    [Fact]
    public void Consistent_offset_can_match_without_inventing_translations_in_gaps()
    {
        var doc = QrcParser.ParseContent(Main);
        var comp = BilingualLyrics.FromTranslationLrc("[00:12.4]第一条\n[00:19.4]第二条\n[00:24.9]第三条")!;
        Assert.Equal(3, BilingualLyrics.Apply(doc, comp));
        Assert.Equal("第三条", doc.Sentences[2].SecondaryText);
    }

    [Fact]
    public void Nearby_bilingual_lines_must_not_cross()
    {
        var doc = QrcParser.ParseContent("[1000,250]あかい\n[1300,500]まるい");
        var comp = BilingualLyrics.FromTranslationLrc("[00:01.25]红的\n[00:01.70]圆的")!;
        Assert.Equal(2, BilingualLyrics.Apply(doc, comp));
        Assert.Equal("红的", doc.Sentences[0].SecondaryText);
        Assert.Equal("圆的", doc.Sentences[1].SecondaryText);
    }

    [Fact]
    public void Compatible_refresh_retains_matched_translation_and_avoids_downgrade()
    {
        var old = QrcParser.ParseContent(Main);
        Assert.Equal(1, BilingualLyrics.Apply(old, BilingualLyrics.FromTranslationLrc("[00:11]中译")!));
        var next = QrcParser.ParseContent(Main);
        Assert.Same(next, LyricsRefresh.Choose(old, next));
        Assert.Equal("中译", next.Sentences[0].SecondaryText);
        Assert.Same(old, LyricsRefresh.Choose(old, QrcParser.ParseContent("[11000,1600]The blue test panel")));
        var derived = QrcParser.ParseContent(Roma);
        derived.Variant = "romanization";
        Assert.Same(old, LyricsRefresh.Choose(old, derived));
        Assert.Same(old, LyricsRefresh.Choose(derived, old));
    }

    [Fact]
    public void Filename_metadata_filters_title_and_japanese_credit_rows()
    {
        const string data =
            "[0,350]Song Title - Artist Name\n" +
            "[350,300]詞：Writer\n" +
            "[700,300]曲：Composer\n" +
            "[1100,600]かな";
        var candidate = new LyricsCandidate("Song Title", "Artist Name", "Album", data, "unit", "original");
        var doc = LyricsSelector.Select(new[] { candidate }, "Song Title", "Artist Name")!;
        Assert.Single(doc.Sentences);
        Assert.Equal("かな", doc.Sentences[0].PlainText);
    }
}
