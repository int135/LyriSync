using System.Text.RegularExpressions;

namespace LyriSync.Core;

/// <summary>One timed line from a standard LRC file.</summary>
public sealed class LrcLine
{
    public long StartMs { get; init; }
    public string Text { get; init; } = "";
}

/// <summary>
/// Minimal LRC reader for QQ Music's translation cache (_qmts.qrc). The decrypted payload is
/// UTF-8 LRC, not QRC: [mm:ss.xx]translated sentence, with metadata and occasional "//"
/// placeholders. A line may carry more than one timestamp.
/// </summary>
public static partial class LrcParser
{
    private static readonly Regex TimedLine = new(
        @"^(?<times>(?:\[\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?\])+)(?<text>.*)$",
        RegexOptions.Compiled);

    private static readonly Regex TimeTag = new(
        @"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]",
        RegexOptions.Compiled);

    public static IReadOnlyList<LrcLine> Parse(string content)
    {
        var result = new List<LrcLine>();
        if (string.IsNullOrWhiteSpace(content)) return result;
        content = content.TrimStart('\uFEFF');

        foreach (var raw in content.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var match = TimedLine.Match(line);
            if (!match.Success) continue;
            var text = match.Groups["text"].Value.Trim();

            foreach (Match time in TimeTag.Matches(match.Groups["times"].Value))
            {
                if (!long.TryParse(time.Groups[1].Value, out var minutes) ||
                    !long.TryParse(time.Groups[2].Value, out var seconds))
                    continue;
                if (seconds >= 60) continue;

                var fraction = time.Groups[3].Value;
                var milliseconds = fraction.Length switch
                {
                    0 => 0L,
                    1 => (fraction[0] - '0') * 100L,
                    2 => (fraction[0] - '0') * 100L + (fraction[1] - '0') * 10L,
                    _ => (fraction[0] - '0') * 100L + (fraction[1] - '0') * 10L + (fraction[2] - '0'),
                };
                result.Add(new LrcLine
                {
                    StartMs = minutes * 60_000L + seconds * 1_000L + milliseconds,
                    Text = text,
                });
            }
        }

        return result;
    }
}
