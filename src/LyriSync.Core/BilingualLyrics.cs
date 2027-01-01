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
        var companion = FromTimedDocument(roma, original, "romanization");
        return companion.Lines.Count == 0 ? null : companion;
    }

    internal static LyricsCompanion FromTimedDocument(LyricsDocument doc, LyricsDocument original, string kind)
    {
        var lines = doc.Sentences.Where(s => !string.IsNullOrWhiteSpace(s.PlainText) &&
                !TranslationCredit.IsMatch(s.PlainText))
            .Select(s => new CompanionLine { StartMs = s.StartMs, Text = s.PlainText.Trim() }).ToList();
        var hasJapanese = original.Sentences.Any(s => QrcParser.ContainsKana(s.PlainText));
        var label = kind == "translation" ? "译文" : hasJapanese ? "日语罗马音" :
            LooksLikeCantonese(original, lines) ? "粤语拼音" : "罗马音";
        return new LyricsCompanion { Kind = kind, Label = label, Lines = lines };
    }

    /// <summary>Attach a companion to the sentences. Returns how many sentences received a second line.</summary>
    public static int Apply(LyricsDocument document, LyricsCompanion companion)
    {
        if (document.Variant != "original" || companion.Lines.Count == 0) return 0;

        var ordered = companion.Lines.OrderBy(line => line.StartMs).ToList();
        var tolerance = companion.Kind == "romanization"
            ? RomanizationToleranceMs
            : TranslationToleranceMs;
        var attached = 0;

        var sentences = document.Sentences;
        long shift = 0;
        // Correct a small, consistent export offset only with strong independent evidence:
        // same number of lines, varying intervals, a close delta on every indexed pair.
        if (companion.Kind == "translation" && ordered.Count >= 3 && ordered.Count == sentences.Count)
        {
            var deltas = ordered.Select((c, i) => c.StartMs - sentences[i].StartMs).Order().ToArray();
            var median = deltas[deltas.Length / 2];
            var intervals = sentences.Zip(sentences.Skip(1), (a, b) => b.StartMs - a.StartMs).ToArray();
            if (Math.Abs(median) > tolerance && Math.Abs(median) <= 2200 &&
                intervals.Max() - intervals.Min() >= 400 && deltas.All(d => Math.Abs(d - median) <= 100))
                shift = median;
        }
        // Weighted monotone alignment: exact anchors outrank distant candidates, but an
        // otherwise valid pair must never cross another accepted pair. The Fenwick tree
        // stores the best prefix ending before a companion index, so memory follows the
        // number of nearby candidates instead of allocating a full song-by-song matrix.
        var matches = new List<(long Score, int Parent, int S, int C)> { (0, 0, -1, -1) };
        var prefixes = new int[ordered.Count + 1];
        int BestBefore(int count)
        {
            var best = 0;
            for (var p = count; p > 0; p -= p & -p)
                if (matches[prefixes[p]].Score > matches[best].Score) best = prefixes[p];
            return best;
        }
        var lower = 0;
        for (var i = 0; i < sentences.Count; i++)
        {
            var target = sentences[i].StartMs + shift;
            while (lower < ordered.Count && ordered[lower].StartMs < target - tolerance) lower++;
            var first = matches.Count;
            for (var j = lower; j < ordered.Count && ordered[j].StartMs <= target + tolerance; j++)
            {
                var remaining = tolerance - Math.Abs(ordered[j].StartMs - target);
                var prior = BestBefore(j);
                var weight = (tolerance + 1) * (tolerance + 1) + 3 * remaining * remaining;
                matches.Add((matches[prior].Score + weight, prior, i, j));
            }
            // Batch updates ensure each original row contributes at most one companion.
            for (var k = first; k < matches.Count; k++)
                for (var p = matches[k].C + 1; p < prefixes.Length; p += p & -p)
                    if (matches[k].Score > matches[prefixes[p]].Score) prefixes[p] = k;
        }
        var shown = new bool[sentences.Count];
        var previousKind = document.SecondaryKind;
        for (var k = BestBefore(ordered.Count); k != 0; k = matches[k].Parent)
        {
            var (_, _, i, j) = matches[k];
            if (sentences[i].PlainText.Trim().Equals(ordered[j].Text.Trim(), StringComparison.Ordinal)) continue;
            shown[i] = true;
            sentences[i].SecondaryText = ordered[j].Text;
            attached++;
        }

        if (attached == 0) return 0;
        if (previousKind.Length > 0 && previousKind != companion.Kind)
            for (var i = 0; i < sentences.Count; i++)
                if (!shown[i]) sentences[i].SecondaryText = "";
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
