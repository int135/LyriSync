using LyriSync.Core;

namespace LyriSync.Tests;

public class PhoneticsTests
{
    [Theory]
    [InlineData("hello", "həˈloʊ")]
    [InlineData("world", "ˈwɝld")]
    [InlineData("holdin'", "ˈhoʊldɪŋ")]
    [InlineData("gravity's", "ˈɡɹævətiz")]
    [InlineData("water", "ˈwɔtɚ")]
    public void Cmu_words_are_converted_to_ipa(string word, string expected)
    {
        Assert.Equal(expected, new PhoneticAnnotator().IpaForWord(word));
    }

    [Fact]
    public void Function_words_carry_strong_and_weak_forms()
    {
        var annotator = new PhoneticAnnotator();
        Assert.Equal("tu", annotator.IpaForWord("to"));
        Assert.Equal("tə", annotator.WeakForWord("to"));
        Assert.Equal("ju", annotator.IpaForWord("you"));
        Assert.Equal("jə", annotator.WeakForWord("you"));
        Assert.Null(annotator.IpaForWord("qwertyuiopasdfghjkl"));
    }

    [Fact]
    public void Annotator_marks_weak_forms_and_consonant_vowel_linking()
    {
        const string xml = "<QrcInfos><LyricInfo><Lyric_1 LyricType=\"1\" LyricContent=\"[ti:Test]&#10;[ar:A]&#10;[1000,3000]I(1000,100) want(1100,100) you(1200,100) to(1300,100) hold(1400,100) out(1500,100) the(1600,100) palm(1700,100) of(1800,100) your(1900,100) hand(2000,100)&#10;\"/></LyricInfo></QrcInfos>";
        var doc = QrcParser.ParseContent(QrcParser.ExtractCandidatesFromXml(xml, "unit")[0].Content);
        new PhoneticAnnotator().Annotate(doc);
        var tokens = doc.Sentences[0].Tokens.Where(t => t.Kind == "word").ToList();
        var byText = tokens.ToDictionary(t => t.Text);

        Assert.Equal("ju", byText["you"].Ipa);
        Assert.Equal("jə", byText["you"].WeakIpa);
        Assert.Equal("tə", byText["to"].WeakIpa);
        Assert.True(byText["hold"].LinkToNext);
        Assert.True(byText["palm"].LinkToNext);
        Assert.False(byText["want"].LinkToNext);
        Assert.NotNull(byText["hold"].LinkHint);
        Assert.NotNull(byText["palm"].LinkHint);
        Assert.Null(byText["hand"].WeakIpa);
    }

    [Fact]
    public void The_uses_vowel_dependent_weak_form_and_chinese_is_not_annotated()
    {
        const string xml = "<QrcInfos><LyricInfo><Lyric_1 LyricType=\"1\" LyricContent=\"[ti:Test]&#10;[ar:A]&#10;[1000,2000]the(1000,100) apple(1100,100)&#10;[3000,2000]the(3000,100) world(3100,100)&#10;[5000,2000]晚(5000,100)秋(5100,100)&#10;\"/></LyricInfo></QrcInfos>";
        var doc = QrcParser.ParseContent(QrcParser.ExtractCandidatesFromXml(xml, "unit")[0].Content);
        new PhoneticAnnotator().Annotate(doc);
        var first = doc.Sentences[0].Tokens.Where(t => t.Kind == "word").ToList();
        var second = doc.Sentences[1].Tokens.Where(t => t.Kind == "word").ToList();
        var third = doc.Sentences[2].Tokens.Where(t => t.Kind == "word").ToList();

        Assert.Null(first[0].WeakIpa);
        Assert.Equal("ðə", second[0].WeakIpa);
        Assert.All(third, t => Assert.Null(t.Ipa));
        Assert.False(third[0].LinkToNext);
    }
}
