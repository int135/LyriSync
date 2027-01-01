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
        var choices = new List<(LyricsDocument Doc, string Kind, string Label, int Confidence, double Identity, double Quality)>();
        var seen = new HashSet<(string Content, string? Hint, string Title, string Artist, string Album)>();
        foreach (var candidate in candidates)
        {
            if (!seen.Add((candidate.Content, candidate.VariantHint, candidate.Title, candidate.Artist, candidate.Album))) continue;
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
            if (string.IsNullOrWhiteSpace(doc.Title)) doc.Title = candidate.Title;
            if (string.IsNullOrWhiteSpace(doc.Artist)) doc.Artist = candidate.Artist;
            if (string.IsNullOrWhiteSpace(doc.Album)) doc.Album = candidate.Album;
            var metrics = MeasureWords(doc);
            var scriptScore = ScoreScript(titleCjk, artistCjk, metrics);
            var qualityScore = Math.Min(doc.Sentences.Count, 80) * 0.15 + Math.Min(doc.WordCount, 500) * 0.04;
            var (kind, label) = candidate.VariantHint switch
            {
                "original" => ("original", ""),
                "romanization" => ("romanization", "音译版"),
                "translation" => ("translation", "译词版"),
                _ => ClassifyVariant(doc, title, artistCjk)
            };
            var kana = doc.Sentences.Any(s => QrcParser.ContainsKana(s.PlainText));
            var identity = titleScore + artistScore;
            // Identify the recording before considering script or timing density. Do not
            // reward a syllable-by-syllable companion over an original with only line times.
            var confidence = candidate.VariantHint == "original" ? 4 :
                kind != "original" ? 0 : kana && doc.Sentences.Any(s => s.Script == "en") ? 3 : 2;
            choices.Add((doc, kind, label, confidence, identity, scriptScore + qualityScore));
        }

        if (choices.Count == 0) return null;
        var bestIdentity = choices.Max(x => x.Identity);
        var identityPool = choices.Where(x => x.Identity == bestIdentity).ToList();
        var winner = identityPool.OrderByDescending(x => x.Confidence).ThenByDescending(x => x.Quality).First();
        var best = winner.Doc;
        best.Variant = winner.Kind;
        best.VariantLabel = winner.Label;
        if (winner.Kind == "romanization")
            foreach (var sentence in best.Sentences) sentence.Script = "romanized";
        if (winner.Kind != "original") return best;

        // Reuse companion text already supplied in this batch; no further acquisition.
        // The same exact title/artist and compatible album are required before attaching.
        foreach (var kind in new[] { "translation", "romanization" })
        {
            var matches = identityPool.Where(x => x.Kind == kind && Normalize(x.Doc.Title) == Normalize(best.Title)
                && Normalize(x.Doc.Artist) == Normalize(best.Artist)
                && (string.IsNullOrWhiteSpace(x.Doc.Album) || string.IsNullOrWhiteSpace(best.Album)
                    || Normalize(x.Doc.Album) == Normalize(best.Album)));
            var bestCount = 0;
            string?[]? texts = null;
            string? label = null;
            foreach (var match in matches)
            {
                foreach (var sentence in best.Sentences) sentence.SecondaryText = "";
                var companion = BilingualLyrics.FromTimedDocument(match.Doc, best, kind);
                var count = BilingualLyrics.Apply(best, companion);
                if (count <= bestCount) continue;
                bestCount = count;
                texts = best.Sentences.Select(s => s.SecondaryText).ToArray();
                label = companion.Label;
            }
            if (texts is null) continue;
            for (var i = 0; i < texts.Length; i++) best.Sentences[i].SecondaryText = texts[i] ?? "";
            best.SecondaryKind = kind;
            best.SecondaryLabel = label!;
            break;
        }
        return best;
    }

    private static bool LooksSyllabifiedRomaji(LyricsDocument doc)
    {
        int syllabicLines = 0, latinLines = 0;
        foreach (var line in doc.Sentences)
        {
            if (QrcParser.ContainsCjk(line.PlainText)) return false;
            var words = Regex.Matches(line.PlainText.ToLowerInvariant(), @"[a-z]+").Select(x => x.Value).ToArray();
            if (words.Length == 0) continue;
            latinLines++;
            // Strong evidence only: isolated kana-sized morae, not arbitrary Latin text.
            if (words.Length >= 5 && words.Distinct().Count() >= 3 &&
                words.Count(w => Regex.IsMatch(w, @"^(?:n|(?:ch|sh|ts|[kgsztdnhbpmrfwyj])?y?[aiueo])$")) >= words.Length * .85 &&
                words.Count(w => w is "ka" or "ki" or "ku" or "ko" or "shi" or "te" or "de" or "wa" or "wo" or "ru" or "na" or "mo" or "ga") >= 2)
                syllabicLines++;
        }
        return syllabicLines > 0 && syllabicLines * 2 >= latinLines;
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
            if (sentence.Tokens.Count == 0)
            {
                if (QrcParser.ContainsCjk(sentence.PlainText)) cjk++;
                foreach (Match word in Regex.Matches(sentence.PlainText, @"[A-Za-z']+"))
                {
                    latin++;
                    if (EnglishFunctionWords.Contains(word.Value)) functionWords++;
                }
            }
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
        if (document.Sentences.Any(s => QrcParser.ContainsKana(s.PlainText))) return ("original", "");
        if (LooksSyllabifiedRomaji(document)) return ("romanization", "音译版");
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
