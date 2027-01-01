namespace LyriSync.Core;

/// <summary>Evaluate a new result for the same recording without downgrading a valid original.</summary>
public static class LyricsRefresh
{
    public static LyricsDocument Choose(LyricsDocument previous, LyricsDocument incoming)
    {
        if (incoming.Sentences.Count == 0 ||
            (previous.Variant == "original" && incoming.Variant != "original"))
            return previous;
        if (incoming.Variant == "original" && previous.Variant != "original")
            return incoming;

        var keys = incoming.Sentences.Select(s => (s.StartMs, s.PlainText)).ToHashSet();
        var oldKeys = previous.Sentences.Select(s => (s.StartMs, s.PlainText)).ToHashSet();
        if (keys.Count < oldKeys.Count && keys.IsSubsetOf(oldKeys))
            return previous;

        if (incoming.SecondaryKind.Length == 0 || incoming.SecondaryKind == previous.SecondaryKind ||
            (previous.SecondaryKind == "translation" && incoming.SecondaryKind == "romanization"))
        {
            var preserveTranslation = previous.SecondaryKind == "translation" && incoming.SecondaryKind == "romanization";
            var matches = previous.Sentences.Where(s => s.SecondaryText.Length > 0)
                .GroupBy(s => (s.StartMs, s.PlainText)).ToDictionary(g => g.Key, g => g.First().SecondaryText);
            if (matches.Keys.Any(keys.Contains))
            {
                foreach (var s in incoming.Sentences)
                {
                    if (preserveTranslation) s.SecondaryText = "";
                    if (s.SecondaryText.Length == 0 && matches.TryGetValue((s.StartMs, s.PlainText), out var old))
                        s.SecondaryText = old;
                }
                incoming.SecondaryKind = previous.SecondaryKind;
                incoming.SecondaryLabel = previous.SecondaryLabel;
            }
        }
        return incoming;
    }
}
