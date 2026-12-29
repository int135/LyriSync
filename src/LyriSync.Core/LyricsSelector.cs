using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LyriSync.Core;

/// <summary>
/// Pick the original lyric among several decrypted QRC blocks that QQ Music keeps in memory.
/// A song can have multiple variants (original, transliteration, translation) with identical
/// [ti:]/[ar:] metadata, so metadata alone is not enough.
/// </summary>
public static partial class LyricsSelector
{
    private static readonly Regex ArtistSplit = new(@"\s*(?:/|,|，|、|&|;|；|\bfeat\.?\b|\bft\.?\b|\bwith\b|\bx\b)\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex LatinWord = new(@"[A-Za-z]", RegexOptions.Compiled);

    // English lyrics are full of function words; Cantonese/Mandarin romanization is mostly
    // syllables that merely look Latin. A ratio threshold cleanly separates the two without
    // shipping another dictionary (the bundled CMUdict contains too many names/syllables to
    // be a reliable language detector).
    private static readonly HashSet<string> EnglishFunctionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "to", "of", "and", "or", "for", "from", "at", "as", "than", "that",
        "this", "these", "those", "can", "could", "should", "would", "will", "may", "might",
        "must", "was", "were", "are", "am", "is", "be", "been", "being", "do", "does", "did",
        "have", "has", "had", "some", "any", "your", "you", "her", "him", "them", "there",
        "their", "he", "she", "we", "me", "my", "i", "it", "its", "it's", "i'm", "i've", "i'll",
        "i'd", "you're", "you've", "you'll", "you'd", "we're", "we've", "we'll", "we'd",
        "they're", "they've", "they'll", "they'd", "he's", "she's", "that's", "there's",
        "what's", "don't", "doesn't", "didn't", "can't", "couldn't", "won't", "wouldn't",
        "shouldn't", "isn't", "aren't", "wasn't", "weren't", "haven't", "hasn't", "hadn't",
        "let's", "who", "what", "when", "where", "why", "how", "if", "then", "so", "no", "not",
        "but", "with", "by", "on", "in", "out", "up", "down", "over", "under", "again", "too",
        "very", "just", "also", "about", "into", "through", "during", "before", "after", "above",
        "below", "between", "off", "own", "same", "only", "both", "each", "few", "more", "most",
        "other", "such", "nor", "gonna", "wanna", "gotta", "ain't", "y'all", "'cause", "'bout", "'til",
    };

    public static LyricsDocument? Select(IEnumerable<LyricsCandidate> candidates, string title, string artist)
    {
        var targetTitle = Normalize(title);
        if (targetTitle.Length == 0) return null;
        var targetArtists = SplitArtists(artist);
        var titleCjk = QrcParser.ContainsCjk(title);
        var artistCjk = QrcParser.ContainsCjk(artist);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        LyricsDocument? best = null;
        double bestScore = double.MinValue;

        foreach (var candidate in candidates)
        {
            if (!seen.Add(candidate.Content)) continue;
            var candidateTitle = Normalize(candidate.Title);
            if (candidateTitle.Length == 0) continue;

            double titleScore;
            if (candidateTitle == targetTitle) titleScore = 100;
            else if (candidateTitle.Contains(targetTitle, StringComparison.Ordinal) ||
                     targetTitle.Contains(candidateTitle, StringComparison.Ordinal))
                titleScore = 55 + 20.0 * Math.Min(candidateTitle.Length, targetTitle.Length) /
                    Math.Max(candidateTitle.Length, targetTitle.Length);
            else
                continue;

            var artistScore = 0.0;
            var candidateArtists = SplitArtists(candidate.Artist);
            if (targetArtists.Count > 0 && candidateArtists.Count > 0)
            {
                var overlap = targetArtists.Any(a => candidateArtists.Any(c =>
                    a == c || (a.Length >= 3 && c.Length >= 3 && (a.Contains(c) || c.Contains(a)))));
                artistScore = overlap ? 35 : -25;
            }

            var doc = QrcParser.ParseContent(candidate.Content, candidate.Source);
            if (doc.Sentences.Count == 0) continue;
            var metrics = MeasureWords(doc);
            var scriptScore = ScoreScript(titleCjk, artistCjk, metrics);
            var qualityScore = Math.Min(doc.Sentences.Count, 80) * 0.15 + Math.Min(doc.WordCount, 500) * 0.04;
            var total = titleScore + artistScore + scriptScore + qualityScore;

            if (total > bestScore)
            {
                bestScore = total;
                best = doc;
            }
        }

        if (best is not null)
        {
            var (variant, label) = ClassifyVariant(best, title, artistCjk);
            best.Variant = variant;
            best.VariantLabel = label;
            if (variant == "romanization")
            {
                // Do not let the UI or phonetics layer mistake Cantonese/Chinese
                // romanization for English words.
                foreach (var sentence in best.Sentences) sentence.Script = "romanized";
            }
        }
        return best;
    }

    private readonly record struct WordMetrics(int CjkWords, int LatinWords, int FunctionWords)
    {
        public double FunctionRatio => LatinWords == 0 ? 0 : (double)FunctionWords / LatinWords;
        public bool CjkDominant => CjkWords >= 2 && CjkWords >= LatinWords * 0.5;
        public bool LooksLikeEnglish => LatinWords > 0 && FunctionRatio >= 0.2;
    }

    private static WordMetrics MeasureWords(LyricsDocument document)
    {
        var cjk = 0;
        var latin = 0;
        var functionWords = 0;
        foreach (var sentence in document.Sentences)
        {
            foreach (var token in sentence.Tokens)
            {
                if (token.Kind != "word") continue;
                if (token.IsCjk)
                {
                    cjk++;
                    continue;
                }
                if (!LatinWord.IsMatch(token.Text)) continue;
                latin++;
                var cleaned = Regex.Replace(
                    token.Text.ToLowerInvariant().Replace('’', '\'').Replace('‘', '\''),
                    @"[^a-z']", "");
                if (EnglishFunctionWords.Contains(cleaned)) functionWords++;
            }
        }
        return new WordMetrics(cjk, latin, functionWords);
    }

    private static double ScoreScript(bool titleCjk, bool artistCjk, WordMetrics metrics)
    {
        if (titleCjk)
        {
            if (metrics.CjkDominant) return 25;
            if (metrics.LatinWords == 0) return -10;
            return metrics.LooksLikeEnglish ? -5 : -25;
        }

        // Latin title: an English original always beats a CJK translation. A CJK block still
        // gets a small positive score so that it beats a Latin romanization when the actual
        // song is Cantonese/Mandarin despite having an English title (e.g. Shall We Talk).
        if (metrics.CjkWords > 0 && metrics.CjkWords > metrics.LatinWords) return 5;
        if (metrics.LatinWords == 0) return 0;
        if (metrics.LooksLikeEnglish) return 25;
        return artistCjk ? -25 : 0;
    }

    private static (string Variant, string Label) ClassifyVariant(LyricsDocument document, string title, bool artistCjk)
    {
        var metrics = MeasureWords(document);
        var titleCjk = QrcParser.ContainsCjk(title);

        if (titleCjk)
        {
            if (metrics.CjkDominant) return ("original", "");
            if (metrics.LatinWords > 0)
                return metrics.LooksLikeEnglish ? ("translation", "译词版") : ("romanization", "音译版");
            return ("original", "");
        }

        if (metrics.CjkWords > 0 && metrics.CjkWords > metrics.LatinWords)
        {
            // An English title on a CJK artist's song is common (e.g. "Shall We Talk");
            // in that case CJK-dominant words are the original, not a translation.
            return artistCjk ? ("original", "") : ("translation", "译词版");
        }
        if (metrics.LatinWords > 0 && !metrics.LooksLikeEnglish && artistCjk)
            return ("romanization", "音译版");
        return ("original", "");
    }

    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var normalized = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    private static List<string> SplitArtists(string? artist)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(artist)) return list;
        var whole = Normalize(artist);
        if (whole.Length > 0) list.Add(whole);
        foreach (var part in ArtistSplit.Split(artist))
        {
            var normalized = Normalize(part);
            if (normalized.Length > 0 && !list.Contains(normalized)) list.Add(normalized);
        }
        return list;
    }
}
