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
        var choices = new List<(LyricsDocument Doc, string Kind, string Label, int Confidence, double Identity, double Quality, bool Kana, string? Hint)>();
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

            var doc = QrcParser.ParseContent(candidate.Content, candidate.Source,
                candidate.Title, candidate.Artist, candidate.Album);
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
            // An original hint is not proof that syllabified Latin text is the written
            // lyric. Keep strongly identifiable romaji as a supplied auxiliary track.
            if (!kana && LooksSyllabifiedRomaji(doc) && kind == "original")
                (kind, label) = ("romanization", "音译版");
            var identity = titleScore + artistScore;
            // Identify the recording before considering script or timing density. Do not
            // reward a syllable-by-syllable companion over an original with only line times.
            var confidence = kind != "original" ? 0 :
                candidate.VariantHint == "original" ? 4 : kana ? 3 : 2;
            choices.Add((doc, kind, label, confidence, identity, scriptScore + qualityScore, kana, candidate.VariantHint));
        }

        if (choices.Count == 0) return null;
        var bestIdentity = choices.Max(x => x.Identity);
        var identityPool = choices.Where(x => x.Identity == bestIdentity).ToList();
        // A genuine kana-bearing source should not lose to a syllabified Latin
        // companion or a clearly simplified-Chinese companion. Do not infer
        // missing Japanese text, and leave ambiguous all-Han candidates alone.
        // A companion can carry more complete identity fields than its original.
        // Admit a lower-score kana original only when the exact title, compatible
        // artist/album and multiple independent timed reading lines support it.
        // Do not use this to promote a different recording or a title substring.
        var anchoredJapanese = choices.Where(japanese => japanese.Kana && japanese.Kind == "original" &&
            japanese.Identity < bestIdentity && Normalize(japanese.Doc.Title) == targetTitle &&
            identityPool.Any(x => !x.Kana && x.Kind != "translation" &&
                CompatibleJapaneseRecording(japanese.Doc, x.Doc) &&
                HasJapaneseTimingAgreement(japanese.Doc, x.Doc))).ToList();
        // If a higher-scoring auxiliary could correspond to several conflicting
        // originals, do not guess which recording it describes.
        if (anchoredJapanese.All(a => anchoredJapanese.All(b =>
            ReferenceEquals(a.Doc, b.Doc) || CompatibleJapaneseRecording(a.Doc, b.Doc) &&
                a.Doc.Sentences.Count(s => QrcParser.ContainsKana(s.PlainText) &&
                    b.Doc.Sentences.Any(t => s.PlainText == t.PlainText && Math.Abs(s.StartMs - t.StartMs) <= 120)) >= 2)))
            identityPool.AddRange(anchoredJapanese);
        var japaneseSources = identityPool.Where(x => x.Kana && x.Kind == "original").ToList();
        for (var i = 0; i < identityPool.Count; i++)
        {
            var choice = identityPool[i];
            if (choice.Kana || choice.Hint == "translation" || choice.Hint == "romanization") continue;
            var sameJapanese = japaneseSources.Any(x => SameRecording(x.Doc, choice.Doc));
            var correspondingReading = japaneseSources.Any(x =>
                CompatibleJapaneseRecording(x.Doc, choice.Doc) && HasJapaneseTimingAgreement(x.Doc, choice.Doc));
            if ((sameJapanese && LooksSyllabifiedRomaji(choice.Doc)) || correspondingReading)
                identityPool[i] = (choice.Doc, "romanization", "音译版", 0, choice.Identity, choice.Quality, choice.Kana, choice.Hint);
            else if (sameJapanese && choice.Hint != "original" && LooksClearlyChinese(choice.Doc))
                identityPool[i] = (choice.Doc, "translation", "译词版", 0, choice.Identity, choice.Quality, choice.Kana, choice.Hint);
        }
        var winner = identityPool.OrderByDescending(x => x.Confidence).ThenByDescending(x => x.Quality).First();
        var best = winner.Doc;
        best.Variant = winner.Kind;
        best.VariantLabel = winner.Label;
        if (winner.Kind == "romanization")
            foreach (var sentence in best.Sentences) sentence.Script = "romanized";
        if (winner.Kind != "original")
        {
            // Both auxiliaries may already be present in a batch that has no
            // original. Keep a corroborated independent alternate until a real
            // original is supplied by a future authorized update.
            var alternateKind = winner.Kind == "romanization" ? "translation" : "romanization";
            var alternate = choices.Where(x => x.Kind == alternateKind &&
                CompatibleJapaneseRecording(best, x.Doc) &&
                HasUniqueTimeAnchors(best.Sentences, x.Doc.Sentences)).ToList();
            if (alternate.Count == 1)
            {
                var candidate = alternate[0].Doc;
                candidate.Variant = alternateKind;
                candidate.VariantLabel = alternate[0].Label;
                best.PendingDerived.Add(candidate);
            }
            return best;
        }

        // Reuse companion text already supplied in this batch; no further acquisition.
        // Keep both types independently, choosing the strongest aligned candidate for each.
        foreach (var kind in new[] { "translation", "romanization" })
        {
            var matches = identityPool.Where(x => x.Kind == kind && (SameRecording(x.Doc, best) ||
                (CompatibleJapaneseRecording(best, x.Doc) && (kind == "romanization"
                    ? HasJapaneseTimingAgreement(best, x.Doc)
                    : winner.Kana && HasUniqueTimeAnchors(best.Sentences, x.Doc.Sentences)))));
            var companion = matches.Select(match => BilingualLyrics.FromTimedDocument(match.Doc, best, kind))
                .Select(value => (Value: value, Count: BilingualLyrics.Match(best, value).Count))
                .Where(x => x.Count > 0).OrderByDescending(x => x.Count).FirstOrDefault().Value;
            if (companion is not null) BilingualLyrics.Apply(best, companion);
        }
        // The scoring above chooses the main lyric; it must not also suppress
        // an already supplied reading merely because its artist field is absent.
        // Supplements with conflicting known identities or equally plausible
        // contradictory text are not guessed.
        if (winner.Kana)
        {
            var availableReadings = choices.Where(x => !ReferenceEquals(x.Doc, best) &&
                x.Hint != "translation" && !x.Kana && CompatibleJapaneseRecording(best, x.Doc) &&
                HasJapaneseTimingAgreement(best, x.Doc, x.Hint == "romanization")).ToList();
            if (availableReadings.All(a => availableReadings.All(c =>
                ReferenceEquals(a.Doc, c.Doc) || CompatibleJapaneseRecording(a.Doc, c.Doc))))
            {
                var supplementalRows = availableReadings
                    .Select(x => BilingualLyrics.FromTimedDocument(x.Doc, best, "romanization"))
                    .SelectMany(c => BilingualLyrics.Match(best, c)).GroupBy(pair => pair.Index);
                foreach (var group in supplementalRows)
                {
                    var sentence = best.Sentences[group.Key];
                    // Keep existing authoritative values; missing or identically
                    // supplied untimed readings may be enriched.
                    var options = group.Select(x => x.Line).ToList();
                    if (options.Select(x => x.Text).Distinct(StringComparer.Ordinal).Count() != 1) continue;
                    var line = options.OrderByDescending(x => x.Tokens.Count).First();
                    if (!string.IsNullOrWhiteSpace(sentence.RomanizationText) &&
                        (sentence.RomanizationText != line.Text || sentence.RomanizationTokens.Count > 0)) continue;
                    // When different supplied timing layouts disagree, keep the
                    // common reading text as a whole line instead of guessing alignment.
                    var timed = options.Where(x => x.Tokens.Count > 0).ToList();
                    var sameTimes = timed.All(x => x.Tokens.Select(t => (t.Text, t.Kind, t.StartMs, t.EndMs))
                        .SequenceEqual(line.Tokens.Select(t => (t.Text, t.Kind, t.StartMs, t.EndMs))));
                    sentence.RomanizationText = line.Text;
                    sentence.RomanizationTokens = sameTimes ? line.Tokens.ToList() : new();
                    if (best.RomanizationLabel.Length == 0) best.RomanizationLabel = "日语罗马音";
                }
                BilingualLyrics.ProjectLegacy(best);
            }
        }
        return best;
    }

    private static bool SameRecording(LyricsDocument a, LyricsDocument b) =>
        Normalize(a.Title) == Normalize(b.Title) && Normalize(a.Artist) == Normalize(b.Artist) &&
        (string.IsNullOrWhiteSpace(a.Album) || string.IsNullOrWhiteSpace(b.Album) || Normalize(a.Album) == Normalize(b.Album));

    private static bool LooksClearlyChinese(LyricsDocument doc)
    {
        var text = string.Join(" ", doc.Sentences.Select(s => s.PlainText));
        if (QrcParser.ContainsKana(text)) return false;
        // Strong evidence only: common modern simplified forms which are not
        // standard Japanese spellings. Han-only text itself is not proof.
        return Regex.Matches(text, "[们这还对让爱觉给听说为从过么没见吗请远边头车门风时个开蓝]").Select(m => m.Value).Distinct().Count() >= 2
            && BilingualLyrics.LooksLikeHanOriginal(doc);
    }

    internal static bool CompatibleJapaneseRecording(LyricsDocument a, LyricsDocument b)
    {
        var title = Normalize(a.Title);
        if (title.Length == 0 || title != Normalize(b.Title)) return false;
        var artistsA = SplitArtists(a.Artist);
        var artistsB = SplitArtists(b.Artist);
        if (artistsA.Count > 0 && artistsB.Count > 0 && !artistsA.Any(artistsB.Contains))
            return false;
        return string.IsNullOrWhiteSpace(a.Album) || string.IsNullOrWhiteSpace(b.Album) ||
            Normalize(a.Album) == Normalize(b.Album);
    }

    internal static bool HasJapaneseTimingAgreement(LyricsDocument original, LyricsDocument reading,
        bool explicitReading = false)
    {
        if (reading.Sentences.Any(s => QrcParser.ContainsKana(s.PlainText))) return false;
        var kanaLines = original.Sentences.Where(s => !s.IsCredit && QrcParser.ContainsKana(s.PlainText)).ToList();
        var romaLines = reading.Sentences.Where(s => !s.IsCredit &&
            (IsSyllabifiedRomajiLine(s.PlainText) || explicitReading &&
                !QrcParser.ContainsCjk(s.PlainText) && LatinWord.IsMatch(s.PlainText))).ToList();
        return HasUniqueTimeAnchors(kanaLines, romaLines, allowJapaneseOffset: true);
    }

    private static bool HasUniqueTimeAnchors(IEnumerable<LyricSentence> primary, IEnumerable<LyricSentence> auxiliary,
        bool allowJapaneseOffset = false)
    {
        var first = primary.Where(s => !s.IsCredit && !string.IsNullOrWhiteSpace(s.PlainText)).ToList();
        var second = auxiliary.Where(s => !s.IsCredit && !string.IsNullOrWhiteSpace(s.PlainText)).ToList();
        if (first.Count < 2 || second.Count < 2) return false;
        var shift = allowJapaneseOffset ? BilingualLyrics.EstimateJapaneseReadingOffset(
            first.Select(s => s.StartMs).ToArray(), second.Select(s => s.StartMs).ToArray()) : 0;
        var count = 0;
        foreach (var line in second)
        {
            var matches = first.Where(s => Math.Abs(s.StartMs + shift - line.StartMs) <= 120 &&
                Math.Abs(s.EndMs + shift - line.EndMs) <= 180).ToArray();
            if (matches.Length == 1 && second.Count(r =>
                    Math.Abs(r.StartMs - matches[0].StartMs - shift) <= 120 &&
                    Math.Abs(r.EndMs - matches[0].EndMs - shift) <= 180) == 1)
                count++;
        }
        return count >= 2 && count * 2 >= Math.Max(first.Count, second.Count);
    }

    private static bool IsSyllabifiedRomajiLine(string text)
    {
        if (QrcParser.ContainsCjk(text)) return false;
        var words = Regex.Matches(text.ToLowerInvariant(), @"[a-z]+").Select(x => x.Value).ToArray();
        // Strong evidence only: isolated kana-sized morae, not arbitrary Latin text.
        return words.Length >= 5 && words.Distinct().Count() >= 3 &&
            words.Count(w => Regex.IsMatch(w, @"^(?:n|(?:ch|sh|ts|[kgsztdnhbpmrfwyj])?y?[aiueo])$")) >= words.Length * .85 &&
            words.Count(w => w is "ka" or "ki" or "ku" or "ko" or "shi" or "te" or "de" or "wa" or "wo" or "ru" or "na" or "mo" or "ga") >= 2;
    }

    internal static bool LooksSyllabifiedRomaji(LyricsDocument doc)
    {
        int syllabicLines = 0, latinLines = 0;
        foreach (var line in doc.Sentences.Where(s => !s.IsCredit))
        {
            if (QrcParser.ContainsCjk(line.PlainText)) return false;
            if (!LatinWord.IsMatch(line.PlainText)) continue;
            latinLines++;
            if (IsSyllabifiedRomajiLine(line.PlainText)) syllabicLines++;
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
