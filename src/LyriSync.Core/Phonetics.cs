using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace LyriSync.Core;

/// <summary>
/// Adds IPA, weak-form hints and consonant→vowel linking hints to English lyric tokens.
/// Pronunciation data comes from the bundled CMU Pronouncing Dictionary (BSD-style licence).
/// Weak forms are a deliberately small, transparent heuristic list for function words.
/// </summary>
public sealed class PhoneticAnnotator
{
    private static readonly Lazy<Dictionary<string, string[]>> Dictionary = new(LoadDictionary);

    private static readonly HashSet<string> VowelBases = new(StringComparer.Ordinal)
    {
        "AA", "AE", "AH", "AO", "AW", "AY", "EH", "ER", "EY", "IH", "IY", "OW", "OY", "UH", "UW",
    };

    private static readonly Dictionary<string, string> VowelIpa = new(StringComparer.Ordinal)
    {
        ["AA"] = "ɑ", ["AE"] = "æ", ["AH"] = "ʌ", ["AO"] = "ɔ", ["AW"] = "aʊ", ["AY"] = "aɪ",
        ["EH"] = "ɛ", ["ER"] = "ɝ", ["EY"] = "eɪ", ["IH"] = "ɪ", ["IY"] = "i", ["OW"] = "oʊ",
        ["OY"] = "ɔɪ", ["UH"] = "ʊ", ["UW"] = "u",
    };

    private static readonly Dictionary<string, string> ConsonantIpa = new(StringComparer.Ordinal)
    {
        ["B"] = "b", ["CH"] = "tʃ", ["D"] = "d", ["DH"] = "ð", ["F"] = "f", ["G"] = "ɡ",
        ["HH"] = "h", ["JH"] = "dʒ", ["K"] = "k", ["L"] = "l", ["M"] = "m", ["N"] = "n",
        ["NG"] = "ŋ", ["P"] = "p", ["R"] = "ɹ", ["S"] = "s", ["SH"] = "ʃ", ["T"] = "t",
        ["TH"] = "θ", ["V"] = "v", ["W"] = "w", ["Y"] = "j", ["Z"] = "z", ["ZH"] = "ʒ",
        ["DX"] = "ɾ", ["Q"] = "ʔ", ["EL"] = "l", ["EM"] = "m", ["EN"] = "n",
    };

    // Citation forms used as the "strong" pronunciation for function words.
    private static readonly Dictionary<string, string> StrongOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = "eɪ", ["an"] = "æn", ["the"] = "ði", ["to"] = "tu", ["of"] = "ʌv", ["and"] = "ænd",
        ["or"] = "ɔr", ["for"] = "fɔr", ["from"] = "frʌm", ["at"] = "æt", ["as"] = "æz",
        ["than"] = "ðæn", ["that"] = "ðæt", ["can"] = "kæn", ["could"] = "kʊd", ["should"] = "ʃʊd",
        ["would"] = "wʊd", ["was"] = "wɑz", ["were"] = "wɜr", ["are"] = "ɑr", ["am"] = "æm",
        ["do"] = "du", ["does"] = "dʌz", ["did"] = "dɪd", ["have"] = "hæv", ["has"] = "hæz",
        ["had"] = "hæd", ["some"] = "sʌm", ["your"] = "jʊr", ["you"] = "ju", ["her"] = "hɜr",
        ["him"] = "hɪm", ["them"] = "ðɛm", ["there"] = "ðɛr", ["their"] = "ðɛr", ["he"] = "hi",
        ["she"] = "ʃi", ["we"] = "wi", ["me"] = "mi", ["be"] = "bi", ["been"] = "bɪn",
        ["is"] = "ɪz", ["will"] = "wɪl", ["he's"] = "hiz", ["she's"] = "ʃiz", ["we're"] = "wɪr",
        ["they're"] = "ðɛr", ["you're"] = "jʊr", ["i'll"] = "aɪl", ["we'll"] = "wil",
    };

    // Common reduced forms. These are teaching hints, not a claim that every sung line reduces.
    private static readonly Dictionary<string, string> WeakForms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = "ə", ["an"] = "ən", ["the"] = "ðə", ["to"] = "tə", ["of"] = "əv", ["and"] = "ən",
        ["or"] = "ɚ", ["for"] = "fɚ", ["from"] = "frəm", ["at"] = "ət", ["as"] = "əz",
        ["than"] = "ðən", ["that"] = "ðət", ["can"] = "kən", ["could"] = "kəd", ["should"] = "ʃəd",
        ["would"] = "wəd", ["was"] = "wəz", ["were"] = "wɚ", ["are"] = "ɚ", ["am"] = "əm",
        ["do"] = "də", ["does"] = "dəz", ["did"] = "dəd", ["have"] = "həv", ["has"] = "həz",
        ["had"] = "həd", ["some"] = "səm", ["your"] = "jɚ", ["you"] = "jə", ["her"] = "hɚ",
        ["him"] = "ɪm", ["them"] = "ðəm", ["there"] = "ðɚ", ["their"] = "ðɚ", ["he"] = "i",
        ["she"] = "ʃi", ["we"] = "wi", ["me"] = "mi", ["be"] = "bi", ["been"] = "bɪn",
        ["will"] = "wəl",
    };

    private static readonly Regex CjkRegex = new(@"[\u3400-\u9fff\uf900-\ufaff\u3040-\u30ff\uac00-\ud7af]", RegexOptions.Compiled);
    private static readonly Regex LatinLetterRegex = new(@"[A-Za-z]", RegexOptions.Compiled);

    public void Annotate(LyricsDocument document)
    {
        foreach (var sentence in document.Sentences)
        {
            var wordPositions = new List<int>();
            for (var i = 0; i < sentence.Tokens.Count; i++)
            {
                var token = sentence.Tokens[i];
                if (token.Kind != "word") continue;
                wordPositions.Add(i);
                if (!LatinLetterRegex.IsMatch(token.Text) || CjkRegex.IsMatch(token.Text)) continue;
                var phones = LookupPhones(token.Text);
                if (phones is null) continue;

                var key = NormalizeForLookup(token.Text).ToLowerInvariant();
                token.Ipa = StrongOverrides.TryGetValue(key, out var strong) ? strong : ToIpa(phones);
            }

            // Function-word weak forms and "the" before a vowel.
            for (var n = 0; n < wordPositions.Count; n++)
            {
                var pos = wordPositions[n];
                var token = sentence.Tokens[pos];
                if (token.Ipa is null) continue;
                var key = NormalizeForLookup(token.Text).ToLowerInvariant();
                string? weak = null;
                if (key == "the")
                {
                    var nextPhones = n + 1 < wordPositions.Count
                        ? LookupPhones(sentence.Tokens[wordPositions[n + 1]].Text)
                        : null;
                    var startsVowel = nextPhones is { Length: > 0 } && VowelBases.Contains(BaseOf(nextPhones[0]));
                    weak = startsVowel ? "ði" : "ðə";
                }
                else if (!key.Contains('\'') && WeakForms.TryGetValue(key, out var reduced))
                {
                    weak = reduced;
                }

                if (weak is not null && weak != token.Ipa) token.WeakIpa = weak;
            }

            // Consonant-final + vowel-initial across nothing but whitespace = a useful link hint.
            for (var n = 0; n + 1 < wordPositions.Count; n++)
            {
                var leftIndex = wordPositions[n];
                var rightIndex = wordPositions[n + 1];
                if (HasPunctuationBetween(sentence.Tokens, leftIndex, rightIndex)) continue;
                var left = sentence.Tokens[leftIndex];
                var right = sentence.Tokens[rightIndex];
                if (left.Ipa is null || right.Ipa is null) continue;
                var lp = LookupPhones(left.Text);
                var rp = LookupPhones(right.Text);
                if (lp is not { Length: > 0 } || rp is not { Length: > 0 }) continue;
                var lastBase = BaseOf(lp[^1]);
                var firstBase = BaseOf(rp[0]);
                if (!VowelBases.Contains(lastBase) && VowelBases.Contains(firstBase))
                {
                    left.LinkToNext = true;
                    left.LinkHint = "辅音结尾 + 元音开头，可连读";
                }
            }
        }
    }

    /// <summary>IPA for a single English word, or null when CMUdict has no usable entry.</summary>
    public string? IpaForWord(string word)
    {
        var phones = LookupPhones(word);
        if (phones is null) return null;
        var key = NormalizeForLookup(word).ToLowerInvariant();
        return StrongOverrides.TryGetValue(key, out var strong) ? strong : ToIpa(phones);
    }

    public string? WeakForWord(string word)
    {
        var key = NormalizeForLookup(word).ToLowerInvariant();
        if (key == "the") return "ðə";
        return WeakForms.TryGetValue(key, out var reduced) ? reduced : null;
    }

    public bool LinksWith(string leftWord, string rightWord)
    {
        var lp = LookupPhones(leftWord);
        var rp = LookupPhones(rightWord);
        if (lp is not { Length: > 0 } || rp is not { Length: > 0 }) return false;
        return !VowelBases.Contains(BaseOf(lp[^1])) && VowelBases.Contains(BaseOf(rp[0]));
    }

    public static string ToIpa(IEnumerable<string> phones)
    {
        var atoms = new List<(string Symbol, bool Vowel, int Stress)>();
        foreach (var raw in phones)
        {
            var phone = raw.Trim();
            if (phone.Length == 0) continue;
            var stress = -1;
            if (char.IsDigit(phone[^1]))
            {
                stress = phone[^1] - '0';
                phone = phone[..^1];
            }
            var basePhone = phone.ToUpperInvariant();
            if (VowelBases.Contains(basePhone) && VowelIpa.TryGetValue(basePhone, out var v))
            {
                if (basePhone == "AH" && stress == 0) v = "ə";
                if (basePhone == "ER" && stress == 0) v = "ɚ";
                atoms.Add((v, true, stress));
            }
            else if (ConsonantIpa.TryGetValue(basePhone, out var c))
            {
                atoms.Add((c, false, -1));
            }
        }

        var stressAt = new Dictionary<int, string>();
        for (var i = 0; i < atoms.Count; i++)
        {
            if (!atoms[i].Vowel || atoms[i].Stress <= 0) continue;
            var prevVowel = -1;
            for (var j = i - 1; j >= 0; j--)
            {
                if (atoms[j].Vowel)
                {
                    prevVowel = j;
                    break;
                }
            }
            var onset = prevVowel + 1;
            stressAt[onset] = atoms[i].Stress == 1 ? "ˈ" : "ˌ";
        }

        var sb = new StringBuilder();
        for (var i = 0; i < atoms.Count; i++)
        {
            if (stressAt.TryGetValue(i, out var mark)) sb.Append(mark);
            sb.Append(atoms[i].Symbol);
        }
        return sb.ToString();
    }

    private static bool HasPunctuationBetween(List<LyricToken> tokens, int leftIndex, int rightIndex)
    {
        for (var i = leftIndex + 1; i < rightIndex; i++)
        {
            if (tokens[i].Kind == "punct") return true;
        }
        return false;
    }

    private static string BaseOf(string phone)
    {
        var p = phone.Trim();
        return p.Length > 0 && char.IsDigit(p[^1]) ? p[..^1] : p;
    }

    private static string NormalizeForLookup(string text)
    {
        var sb = new StringBuilder();
        foreach (var raw in text.Trim().Normalize(NormalizationForm.FormD))
        {
            var ch = raw switch
            {
                '’' or '‘' or '`' or '´' => '\'',
                '‐' or '‑' or '–' or '—' => '-',
                _ => raw,
            };
            if (char.IsLetter(ch) || ch == '\'' || ch == '-') sb.Append(char.ToUpperInvariant(ch));
        }
        return sb.ToString().Trim('-');
    }

    private static string[]? LookupPhones(string text)
    {
        var word = NormalizeForLookup(text);
        if (word.Length == 0) return null;

        // Hyphenated words: combine the pronunciation of each component.
        if (word.Contains('-'))
        {
            var parts = word.Split('-', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1)
            {
                var combined = new List<string>();
                foreach (var part in parts)
                {
                    var p = LookupSingle(part);
                    if (p is null) return null;
                    combined.AddRange(p);
                }
                return combined.ToArray();
            }
        }
        return LookupSingle(word);
    }

    private static string[]? LookupSingle(string word)
    {
        var dict = Dictionary.Value;
        foreach (var variant in Variants(word))
        {
            if (dict.TryGetValue(variant, out var phones)) return phones;
        }

        // Possessive / contraction suffix that CMUdict may not list for this base.
        if (word.EndsWith("'S", StringComparison.Ordinal) && word.Length > 2)
        {
            var basePhones = LookupSingle(word[..^2]);
            if (basePhones is { Length: > 0 })
            {
                var last = BaseOf(basePhones[^1]);
                var suffix = last is "S" or "Z" or "SH" or "ZH" or "CH" or "JH" ? new[] { "IH0", "Z" } :
                    last is "P" or "T" or "K" or "F" or "TH" ? new[] { "S" } : new[] { "Z" };
                return basePhones.Concat(suffix).ToArray();
            }
        }

        // Common sung elisions: holdin' → holding, goin' → going, somethin' → something.
        if (word.EndsWith("IN'", StringComparison.Ordinal) && word.Length > 3)
        {
            var expanded = word[..^3] + "ING";
            if (dict.TryGetValue(expanded, out var ingPhones)) return ingPhones;
        }
        return null;
    }

    private static IEnumerable<string> Variants(string word)
    {
        yield return word;
        if (word.Contains('\''))
        {
            yield return word.Replace("'", "");
            if (word.StartsWith('\'')) yield return word[1..];
            if (word.EndsWith('\'')) yield return word[..^1];
        }
    }

    private static Dictionary<string, string[]> LoadDictionary()
    {
        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream("LyriSync.Core.data.cmudict.dict")
            ?? throw new InvalidOperationException("Bundled cmudict.dict resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == ';') continue;
            var hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            var space = line.IndexOf(' ');
            if (space <= 0) continue;
            var word = line[..space].Trim().ToUpperInvariant();
            // Ignore numbered alternate entries; the first entry is the common citation form.
            if (word.EndsWith(")") && word.Contains('(')) continue;
            var phones = line[(space + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (phones.Length == 0) continue;
            result.TryAdd(word, phones);
        }
        return result;
    }
}
