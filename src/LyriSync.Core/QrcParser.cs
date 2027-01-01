using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace LyriSync.Core;

/// <summary>
/// QQ 音乐 QRC 解析器。QRC 的时间单位是毫秒：
///   [行开始, 行时长]词(词开始, 词时长)...
/// 词开始通常是歌曲内的绝对毫秒；解析器同时兼容少见的行内相对写法。
/// </summary>
public static partial class QrcParser
{
    private static readonly Regex TimingLine = new(@"^\[(\d+),(\d+)\](.*)$", RegexOptions.Compiled);
    private static readonly Regex MetaLine = new(@"^\[(ti|ar|al|by|offset):(.*)\]\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex TimedToken = new(@"(.*?)\((\d+),(\d+)\)", RegexOptions.Compiled);
    private static readonly Regex XmlLyricTag = new(@"LyricContent=""(.*?)""\s*/?>", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex CjkRegex = new(@"[\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\u3040-\u30ff\uac00-\ud7af]", RegexOptions.Compiled);
    private static readonly Regex LetterRegex = new(@"[\p{L}\p{N}]", RegexOptions.Compiled);
    private static readonly Regex LatinRegex = new(@"\p{IsBasicLatin}", RegexOptions.Compiled);

    private static readonly Regex CreditRegex = new(
        @"^(?:\s*[\[（(【]?\s*)?(?:" +
        @"lyrics?\s+by|composed\s+by|written\s+by|arranged\s+by|produced\s+by|music\s+by|" +
        @"mixed\s+by|mastered\s+by|recorded\s+by|engineer(?:ed)?\s+by|" +
        @"作词|作詞|作曲|编曲|編曲|制作人|製作人|监制|監製|混音|母带|母帶|录音|錄音|和声|和聲|吉他|贝斯|貝斯|鼓|键盘|鍵盤|弦乐|弦樂|编写|編寫|出品|发行|發行|策划|策劃|统筹|統籌|企划|企劃|营销|營銷|版权|版權|词\s*[:：]|詞\s*[:：]|曲\s*[:：]|" +
        @"以下音译|音译标注)" +
        @"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex InstrumentalRegex = new(
        @"纯音乐|请欣赏|没有填词|instrumental|no\s+lyrics", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static bool ContainsCjk(string text) => CjkRegex.IsMatch(text);

    public static (string Title, string Artist, string Album) ParseMetadata(string content)
    {
        string title = "", artist = "", album = "";
        if (string.IsNullOrEmpty(content)) return (title, artist, album);
        content = content.TrimStart('\uFEFF');
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (ContainsGarbage(line)) continue;
            if (TimingLine.IsMatch(line)) break;
            var m = MetaLine.Match(line);
            if (!m.Success) continue;
            var value = m.Groups[2].Value.Trim();
            switch (m.Groups[1].Value.ToLowerInvariant())
            {
                case "ti": title = value; break;
                case "ar": artist = value; break;
                case "al": album = value; break;
            }
        }
        return (title, artist, album);
    }

    /// <summary>Extract one or more lyric payloads from a decrypted &lt;QrcInfos&gt; XML block.</summary>
    public static IReadOnlyList<LyricsCandidate> ExtractCandidatesFromXml(string xml, string source)
    {
        var result = new List<LyricsCandidate>();
        if (string.IsNullOrWhiteSpace(xml)) return result;

        foreach (Match m in XmlLyricTag.Matches(xml))
        {
            var encoded = m.Groups[1].Value;
            string content;
            try
            {
                content = WebUtility.HtmlDecode(encoded);
            }
            catch
            {
                continue;
            }
            if (string.IsNullOrWhiteSpace(content)) continue;
            var meta = ParseMetadata(content);
            result.Add(new LyricsCandidate(meta.Title, meta.Artist, meta.Album, content, source));
        }

        return result;
    }

    public static LyricsDocument ParseContent(
        string content, string source = "", string titleOverride = "", string artistOverride = "",
        string albumOverride = "")
    {
        content = content.TrimStart('\uFEFF');
        var (title, artist, album) = ParseMetadata(content);
        // Cache filenames can carry reliable metadata when the QRC header has a
        // generic compilation artist or empty fields. Use it for header/credit
        // filtering and matching while keeping the supplied content intact.
        if (!string.IsNullOrWhiteSpace(titleOverride)) title = titleOverride;
        if (!string.IsNullOrWhiteSpace(artistOverride)) artist = artistOverride;
        if (!string.IsNullOrWhiteSpace(albumOverride)) album = albumOverride;
        var sentences = new List<LyricSentence>();
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            // QQ Music can briefly expose a QRC block while it is still being rewritten.
            // Drop only the damaged timed lines; the remaining lines are still usable.
            if (ContainsGarbage(line)) continue;
            if (!TimingLine.IsMatch(line)) continue;
            var timing = TimingLine.Match(line);
            if (!long.TryParse(timing.Groups[1].Value, out var lineStart) ||
                !long.TryParse(timing.Groups[2].Value, out var lineDuration))
                continue;
            // Some AI-generated/cached QRC files contain 2–25 ms "credit/title" lines.
            // They are metadata, not singable sentences, and would otherwise become
            // zero-length loop targets. Real lyric lines are far longer than 80 ms.
            if (lineDuration < 80) continue;

            var body = timing.Groups[3].Value;
            var rawTokens = new List<(string Text, long Offset, long Duration)>();
            var consumed = 0;
            foreach (Match tm in TimedToken.Matches(body))
            {
                if (!long.TryParse(tm.Groups[2].Value, out var offset) ||
                    !long.TryParse(tm.Groups[3].Value, out var duration))
                    continue;
                rawTokens.Add((tm.Groups[1].Value, offset, duration));
                consumed = tm.Index + tm.Length;
            }
            // The line times are authoritative even when individual words are not timed.
            // Preserve the supplied text, without synthesizing any per-word times.
            if (rawTokens.Count == 0)
            {
                var original = body.Trim();
                if (!IsVisibleLine(original, title, artist)) continue;
                sentences.Add(new LyricSentence { StartMs = lineStart, EndMs = lineStart + lineDuration,
                    PlainText = original, Script = DetectScript(original), Tokens = new() });
                continue;
            }

            // Some third-party QRC writers use offsets relative to the line. Official
            // QQ Music payloads use absolute song time. Detect the relative form.
            var relative = lineStart > 0 &&
                           rawTokens[0].Offset < lineStart &&
                           rawTokens.All(t => t.Offset + t.Duration <= lineDuration + 50);

            var tokens = new List<LyricToken>();
            for (var i = 0; i < rawTokens.Count; i++)
            {
                var (rawText, offset, duration) = rawTokens[i];
                var start = relative ? lineStart + offset : offset;
                var end = start + duration;
                if (end <= start) end = start + 1;

                var text = rawText.Trim();
                var isWhitespace = text.Length == 0;
                var isWord = !isWhitespace && LetterRegex.IsMatch(text);
                var kind = isWord ? "word" : (isWhitespace ? "space" : "punct");
                var leadSpace = rawText.Length > 0 && char.IsWhiteSpace(rawText[0]);
                var trailSpace = rawText.Length > 0 && char.IsWhiteSpace(rawText[^1]);

                tokens.Add(new LyricToken
                {
                    Index = i,
                    Raw = rawText,
                    Text = isWhitespace ? " " : text,
                    Kind = kind,
                    StartMs = start,
                    EndMs = end,
                    LeadSpace = isWhitespace ? false : leadSpace,
                    TrailSpace = isWhitespace ? false : trailSpace,
                    IsCjk = ContainsCjk(text),
                });
            }

            // A suffix after the last timing tag is visible but not a seek target.
            var suffix = body[consumed..];
            if (!string.IsNullOrWhiteSpace(suffix))
                tokens.Add(new LyricToken { Index = tokens.Count, Raw = suffix, Text = suffix.Trim(),
                    Kind = "untimed", LeadSpace = char.IsWhiteSpace(suffix[0]), IsCjk = ContainsCjk(suffix) });

            var lineEnd = lineDuration > 0 ? Math.Max(lineStart + lineDuration, lineStart + 1) : tokens[^1].EndMs;
            var plain = BuildPlainText(tokens);
            // QQ Music often puts a timed "Title - Artist (translation)" header at 0:00
            // (or right after a timed credit line). It is metadata, not a lyric to sing.
            if (!IsVisibleLine(plain, title, artist)) continue;

            var latin = tokens.Count(t => t.Kind == "word" && !t.IsCjk && LatinRegex.IsMatch(t.Text));
            var cjk = tokens.Count(t => t.Kind == "word" && t.IsCjk);
            var script = ContainsKana(plain) ? "ja" : cjk > latin ? "zh" : (latin > 0 ? "en" : DetectScript(plain));

            sentences.Add(new LyricSentence
            {
                StartMs = lineStart,
                EndMs = Math.Max(lineEnd, tokens.Max(t => t.EndMs)),
                PlainText = plain,
                Script = script,
                Tokens = tokens,
            });
        }

        sentences = sentences.OrderBy(s => s.StartMs).ToList();
        for (var i = 0; i < sentences.Count; i++) sentences[i].Index = i;

        var wordCount = sentences.Sum(s => s.Tokens.Count(t => t.Kind == "word"));
        return new LyricsDocument
        {
            Title = title,
            Artist = artist,
            Album = album,
            Source = source,
            Sentences = sentences,
            WordCount = wordCount,
        };
    }

    internal static bool ContainsKana(string text) => Regex.IsMatch(text, @"[\u3041-\u3096\u30a1-\u30fa\uff66-\uff9d]");
    private static string DetectScript(string plain) => ContainsKana(plain) ? "ja" :
        ContainsCjk(plain) ? "zh" : Regex.IsMatch(plain, "[A-Za-z]") ? "en" : "other";

    private static bool IsVisibleLine(string text, string title, string artist) =>
        LetterRegex.IsMatch(text) && !LooksLikeTitleHeader(text, title, artist) &&
        !CreditRegex.IsMatch(text) && !InstrumentalRegex.IsMatch(text);

    private static string BuildPlainText(List<LyricToken> tokens)
    {
        var sb = new StringBuilder();
        foreach (var t in tokens)
        {
            if (t.Kind == "space")
            {
                if (sb.Length > 0 && !char.IsWhiteSpace(sb[^1])) sb.Append(' ');
                continue;
            }
            if (t.LeadSpace && sb.Length > 0 && !char.IsWhiteSpace(sb[^1])) sb.Append(' ');
            sb.Append(t.Text);
            if (t.TrailSpace && !char.IsWhiteSpace(t.Text[^1])) sb.Append(' ');
        }

        var result = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        // Chinese QRC punctuation / held-note markers often carry a trailing space.
        // Remove spaces between CJK glyphs for a natural list label.
        result = Regex.Replace(result, @"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])", "");
        return result;
    }

    private static bool LooksLikeTitleHeader(string plain, string title, string artist)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist)) return false;
        if (!plain.Contains(" - ") && !plain.Contains(" – ") && !plain.Contains(" — ")) return false;
        var line = LyricsSelector.Normalize(plain);
        // QRC's [ti:] often carries descriptors such as "(《…》国语版|电影插曲)" while
        // the actual timed header says only "十年 - 陈奕迅". Try the full title and the
        // title with trailing bracketed descriptors removed.
        var titleVariants = new List<string> { title };
        var shortTitle = Regex.Replace(title, @"\s*[\(（\[【].*$", "").Trim();
        if (!string.IsNullOrWhiteSpace(shortTitle) && shortTitle != title) titleVariants.Add(shortTitle);
        var titleMatched = false;
        foreach (var variant in titleVariants)
        {
            var titleNorm = LyricsSelector.Normalize(variant);
            if (titleNorm.Length >= 2 && line.StartsWith(titleNorm, StringComparison.Ordinal))
            {
                titleMatched = true;
                break;
            }
        }
        if (!titleMatched) return false;
        foreach (var part in Regex.Split(artist, @"[/,，、&;；]"))
        {
            var artistNorm = LyricsSelector.Normalize(part);
            if (artistNorm.Length >= 2 && line.Contains(artistNorm, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static bool ContainsGarbage(string content)
    {
        foreach (var ch in content)
        {
            if (ch == '\uFFFD' || ch == '\0') return true;
            if (ch < 0x20 && ch is not ('\n' or '\r' or '\t')) return true;
        }
        return false;
    }
}
