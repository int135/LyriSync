using System.Text.RegularExpressions;

namespace LyriSync.Core;

public sealed class CompanionLine
{
    public long StartMs { get; init; }
    public string Text { get; init; } = "";
}

/// <summary>The optional second display line for a song (translation or Cantonese romanization).</summary>
public sealed class LyricsCompanion
{
    public string Kind { get; init; } = "";
    public string Label { get; init; } = "";
    public List<CompanionLine> Lines { get; init; } = new();
}

/// <summary>
/// Builds the second display line from QQ Music's companion files and aligns it to the
/// original QRC sentences. Alignment is always one-to-one by line start time: a companion
/// line is never stretched across several sung sentences.
/// </summary>
public static partial class BilingualLyrics
{
    private const long TranslationToleranceMs = 900;
    private const long RomanizationToleranceMs = 120;

    private static readonly Regex HanRegex = new(@"[\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff]", RegexOptions.Compiled);
    private static readonly Regex KanaRegex = new(@"[\u3040-\u30ff]", RegexOptions.Compiled);
    private static readonly Regex HangulRegex = new(@"[\uac00-\ud7af]", RegexOptions.Compiled);

    // Cantonese-only function characters plus Jyutping spellings that do not occur in
    // Mandarin pinyin (final p/t/k/m, oe/eo vowels, gw/kw initials).
    private static readonly Regex CantoneseHan = new(@"[嘅咗啲唔係喺咁嚟佢哋冇睇嘢嗰啱搵攞乜]", RegexOptions.Compiled);
    private static readonly Regex JyutpingLike = new(
        @"(?<![a-z])(?:(?:gw|kw)[a-z]+|[a-z]*(?:oe|eo)[a-z]*|[a-z]+[ptkm])(?![a-z])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex TranslationCredit = new(
        @"^(?:以下)?歌词翻译(?:由.*)?$|^.*歌词翻译由.*提供.*$|^(?:翻译|译)\s*[:：]|^//+$",
        RegexOptions.Compiled);

    public static LyricsCompanion? FromTranslationLrc(string lrc)
    {
        var lines = new List<CompanionLine>();
        foreach (var line in LrcParser.Parse(lrc))
        {
            var text = line.Text.Trim();
            if (text.Length == 0) continue;
            if (TranslationCredit.IsMatch(text)) continue;
            if (!text.Any(char.IsLetter)) continue;
            lines.Add(new CompanionLine { StartMs = line.StartMs, Text = text });
        }
        if (lines.Count == 0) return null;

        var label = lines.Any(line => QrcParser.ContainsCjk(line.Text)) ? "中文译文" : "译文";
        return new LyricsCompanion { Kind = "translation", Label = label, Lines = lines };
    }

    public static LyricsCompanion? FromRomanizationQrc(string qrcContent, LyricsDocument original)
    {
        var roma = QrcParser.ParseContent(qrcContent, "companion");
        var lines = new List<CompanionLine>();
        foreach (var sentence in roma.Sentences)
        {
            var text = sentence.PlainText.Trim();
            if (text.Length == 0) continue;
            lines.Add(new CompanionLine { StartMs = sentence.StartMs, Text = text });
        }
        if (lines.Count == 0) return null;

        var label = LooksLikeCantonese(original, lines) ? "粤语拼音" : "罗马音";
        return new LyricsCompanion { Kind = "romanization", Label = label, Lines = lines };
    }

    /// <summary>Attach a companion to the sentences. Returns how many sentences received a second line.</summary>
    public static int Apply(LyricsDocument document, LyricsCompanion companion)
    {
        if (document.Variant != "original" || companion.Lines.Count == 0) return 0;

        var ordered = companion.Lines.OrderBy(line => line.StartMs).ToList();
        var used = new bool[ordered.Count];
        var tolerance = companion.Kind == "romanization"
            ? RomanizationToleranceMs
            : TranslationToleranceMs;
        var attached = 0;

        foreach (var sentence in document.Sentences)
        {
            var bestIndex = -1;
            var bestDistance = long.MaxValue;
            for (var i = 0; i < ordered.Count; i++)
            {
                if (used[i]) continue;
                var distance = Math.Abs(ordered[i].StartMs - sentence.StartMs);
                if (distance > tolerance || distance >= bestDistance) continue;
                bestIndex = i;
                bestDistance = distance;
            }
            if (bestIndex < 0) continue;

            used[bestIndex] = true;
            sentence.SecondaryText = ordered[bestIndex].Text;
            attached++;
        }

        if (attached == 0) return 0;
        document.SecondaryKind = companion.Kind;
        document.SecondaryLabel = companion.Label;
        return attached;
    }

    /// <summary>True when the original is Han text without a substantial Kana/Hangul component.</summary>
    public static bool LooksLikeHanOriginal(LyricsDocument document)
    {
        var text = string.Join(" ", document.Sentences.Select(sentence => sentence.PlainText));
        var han = HanRegex.Matches(text).Count;
        if (han < 4) return false;
        var kana = KanaRegex.Matches(text).Count;
        var hangul = HangulRegex.Matches(text).Count;
        if (kana + hangul > han * 0.15) return false;
        return true;
    }

    private static bool LooksLikeCantonese(LyricsDocument original, IReadOnlyCollection<CompanionLine> lines)
    {
        var text = string.Join(" ", original.Sentences.Select(sentence => sentence.PlainText));
        if (CantoneseHan.IsMatch(text)) return true;
        var roma = string.Join(" ", lines.Select(line => line.Text));
        return JyutpingLike.IsMatch(roma);
    }
}
