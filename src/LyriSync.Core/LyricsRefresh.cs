namespace LyriSync.Core;

/// <summary>Evaluate a new result for the same recording without downgrading a valid original.</summary>
public static class LyricsRefresh
{
    public static LyricsDocument Choose(LyricsDocument previous, LyricsDocument incoming)
    {
        if (incoming.Sentences.Count == 0) return previous;
        // The caller supplies updates for the same track. Never merge conflicting
        // known recording identities, even when their timestamps happen to overlap.
        if (!CompatibleUpdate(previous, incoming)) return previous;
        NormalizeDerivedVariant(previous);
        NormalizeDerivedVariant(incoming);
        if (previous.Variant == "original" && incoming.Variant != "original")
        {
            AddAlreadySuppliedDerived(previous, incoming);
            return previous;
        }
        if (incoming.Variant == "original" && previous.Variant != "original")
        {
            AddAlreadySuppliedDerived(incoming, previous);
            return incoming;
        }
        // Recover an earlier, incorrectly labeled syllabified track when a later
        // Japanese original supplies independent timed correspondence.
        if (previous.Variant == "original" && incoming.Variant == "original")
        {
            if (LyricsSelector.HasJapaneseTimingAgreement(incoming, previous))
            {
                AddDerived(incoming, previous, "romanization");
                return incoming;
            }
            if (LyricsSelector.HasJapaneseTimingAgreement(previous, incoming))
            {
                AddDerived(previous, incoming, "romanization");
                return previous;
            }
        }

        var keys = incoming.Sentences.Select(s => (s.StartMs, s.PlainText)).ToHashSet();
        var oldKeys = previous.Sentences.Select(s => (s.StartMs, s.PlainText)).ToHashSet();
        var retainPrevious = keys.Count < oldKeys.Count && keys.IsSubsetOf(oldKeys);
        var target = retainPrevious ? previous : incoming;
        var other = retainPrevious ? incoming : previous;
        if (target.Variant != "original" || other.Variant != "original")
        {
            // A translation following a reading (or vice versa) doesn't make the
            // earlier supplied track invalid. Retain an alternate until an original
            // arrives. No scheduling, requests or acquisition are added.
            CarryPending(target, other);
            return target;
        }

        BilingualLyrics.ImportLegacy(target);
        BilingualLyrics.ImportLegacy(other);
        var matches = other.Sentences.GroupBy(s => (s.StartMs, s.PlainText))
            .ToDictionary(g => g.Key, g => g.First());
        var mergedTranslation = false;
        var mergedReading = false;
        foreach (var s in target.Sentences)
        {
            if (!matches.TryGetValue((s.StartMs, s.PlainText), out var old)) continue;
            if (string.IsNullOrWhiteSpace(s.TranslationText) && !string.IsNullOrWhiteSpace(old.TranslationText))
            {
                s.TranslationText = old.TranslationText;
                mergedTranslation = true;
            }
            if (string.IsNullOrWhiteSpace(s.RomanizationText) && !string.IsNullOrWhiteSpace(old.RomanizationText))
            {
                s.RomanizationText = old.RomanizationText;
                s.RomanizationTokens = old.RomanizationTokens.ToList();
                mergedReading = true;
            }
            else if (!string.IsNullOrWhiteSpace(s.RomanizationText) &&
                s.RomanizationText == old.RomanizationText && s.RomanizationTokens.Count == 0)
            {
                s.RomanizationTokens = old.RomanizationTokens.ToList();
            }
        }
        if (mergedTranslation && target.TranslationLabel.Length == 0)
            target.TranslationLabel = other.TranslationLabel;
        if (mergedReading && target.RomanizationLabel.Length == 0)
            target.RomanizationLabel = other.RomanizationLabel;
        BilingualLyrics.ProjectLegacy(target);
        return target;
    }

    private static void NormalizeDerivedVariant(LyricsDocument document)
    {
        if (document.Variant != "original" || !LyricsSelector.LooksSyllabifiedRomaji(document)) return;
        document.Variant = "romanization";
        document.VariantLabel = "音译版";
        foreach (var line in document.Sentences) line.Script = "romanized";
    }

    private static bool CompatibleUpdate(LyricsDocument a, LyricsDocument b)
    {
        if (a.TrackKey.Length > 0 && b.TrackKey.Length > 0 && a.TrackKey != b.TrackKey) return false;
        if (a.Title.Length > 0 && b.Title.Length > 0)
            return LyricsSelector.CompatibleJapaneseRecording(a, b);
        // Some legacy callers have no title/artist. Reject a contradictory known
        // album rather than making up identity metadata.
        return string.IsNullOrWhiteSpace(a.Album) || string.IsNullOrWhiteSpace(b.Album) ||
            LyricsSelector.Normalize(a.Album) == LyricsSelector.Normalize(b.Album);
    }

    private static void CarryPending(LyricsDocument target, LyricsDocument other)
    {
        var candidates = target.PendingDerived.Concat(other.PendingDerived).Append(other)
            .Where(x => x.Variant != target.Variant &&
                (x.Variant is "romanization" or "translation") && CompatibleUpdate(target, x))
            .GroupBy(x => x.Variant, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(x => x.Sentences.Count).First()).ToArray();
        target.PendingDerived.Clear();
        foreach (var track in candidates)
            target.PendingDerived.Add(new LyricsDocument
            {
                Title = track.Title, Artist = track.Artist, Album = track.Album,
                TrackKey = track.TrackKey, Variant = track.Variant,
                VariantLabel = track.VariantLabel, Sentences = track.Sentences.ToList()
            });
    }

    private static void AddAlreadySuppliedDerived(LyricsDocument original, LyricsDocument derived)
    {
        AddDerived(original, derived);
        foreach (var pending in derived.PendingDerived)
            if (CompatibleUpdate(original, pending)) AddDerived(original, pending);
    }

    private static void AddDerived(LyricsDocument original, LyricsDocument derived, string? kind = null)
    {
        kind ??= derived.Variant;
        if (kind is not ("romanization" or "translation")) return;
        BilingualLyrics.ImportLegacy(original);
        var companion = BilingualLyrics.FromTimedDocument(derived, original, kind);
        var matched = false;
        foreach (var (index, line) in BilingualLyrics.Match(original, companion))
        {
            var row = original.Sentences[index];
            if (kind == "translation")
            {
                if (!string.IsNullOrWhiteSpace(row.TranslationText)) continue;
                row.TranslationText = line.Text;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(row.RomanizationText) &&
                    (row.RomanizationText != line.Text || row.RomanizationTokens.Count > 0)) continue;
                row.RomanizationText = line.Text;
                row.RomanizationTokens = line.Tokens.ToList();
            }
            matched = true;
        }
        if (matched)
        {
            if (kind == "translation" && original.TranslationLabel.Length == 0)
                original.TranslationLabel = companion.Label;
            if (kind == "romanization" && original.RomanizationLabel.Length == 0)
                original.RomanizationLabel = companion.Label;
        }
        BilingualLyrics.ProjectLegacy(original);
    }
}
