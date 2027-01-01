using System.Globalization;
using System.Text.RegularExpressions;
using LyriSync.Core;

namespace LyriSync.App.Services;

/// <summary>
/// Fallback for songs whose decrypted QRC block is no longer in QQ Music's memory:
/// match the current SMTC metadata against the filenames in QQMusicLyricNew, decrypt the
/// matching local .qrc cache files, and let LyricsSelector pick the best version.
/// </summary>
internal sealed class QrcCacheReader
{
    private static readonly Regex CacheName = new(
        @"^(?<base>.+)_(?<kind>qmRoma|qmts|qm)\.qrc$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ArtistSplit = new(
        @"\s*(?:/|,|，|、|&|;|；|\bfeat\.?\b|\bft\.?\b|\bwith\b|\bx\b)\s*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private sealed record CacheEntry(string Path, string Title, string Artist, string Album, int DurationSec,
        double Score, string Kind);

    public QrcScanResult Scan(
        string title, string artist, string album, long durationMs, CancellationToken cancellationToken)
    {
        try
        {
            var directory = FindCacheDirectory();
            if (directory is null)
                return new QrcScanResult { Error = "未找到 QQMusicLyricNew 本地歌词缓存目录" };

            var entries = CollectEntries(directory, title, artist, album, durationMs, cancellationToken);

            if (entries.Count == 0)
                return new QrcScanResult { Error = "本地 QRC 缓存中没有与当前歌曲标题/歌手/时长匹配的文件" };

            var candidates = new List<LyricsCandidate>();
            var blocks = 0;
            string? lastError = null;
            foreach (var entry in entries.OrderByDescending(e => e.Score).Take(8))
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[] bytes;
                try
                {
                    bytes = ReadAllBytesShared(entry.Path);
                }
                catch (Exception ex)
                {
                    lastError = "读取 QRC 缓存失败：" + ex.Message;
                    continue;
                }

                if (!QrcCacheDecryptor.TryDecrypt(bytes, out var xml, out var decryptError))
                {
                    lastError = decryptError;
                    continue;
                }

                var extracted = QrcParser.ExtractCandidatesFromXml(xml, "QQ 音乐本地 QRC 缓存");
                if (extracted.Count == 0)
                {
                    lastError = "QRC 缓存解密结果为空";
                    continue;
                }

                blocks++;
                var source = entry.Kind switch
                {
                    "qmroma" => "QQ 音乐本地缓存 · 音译版",
                    "qmts" => "QQ 音乐本地缓存 · 译词版",
                    _ => "QQ 音乐本地缓存 · QRC",
                };
                foreach (var item in extracted)
                {
                    // Some AI-generated/cold songs store empty [ti:]/[ar:] in QRC. The cache
                    // filename still carries artist/title/duration/album, so use that metadata
                    // for candidate matching and variant classification.
                    candidates.Add(new LyricsCandidate(entry.Title, entry.Artist, entry.Album, item.Content, source,
                        entry.Kind switch { "qm" => "original", "qmroma" => "romanization", "qmts" => "translation", _ => null }));
                }
            }

            if (candidates.Count == 0)
                return new QrcScanResult
                {
                    Blocks = blocks,
                    Error = lastError ?? "本地 QRC 缓存文件无法解密",
                };

            var document = LyricsSelector.Select(candidates, title, artist);
            if (document is null)
                return new QrcScanResult
                {
                    Blocks = blocks,
                    Candidates = candidates.Count,
                    Error = "QRC 缓存已解密，但标题/歌手/版本评分没有选出可用歌词",
                };

            // Prefer the UI's SMTC metadata for display; the QRC payload often has empty [ti:].
            document.Title = title;
            document.Artist = artist;
            document.Album = album;
            document.Source = "QQ 音乐本地 QRC 缓存 · 已解密";
            AttachCompanion(document, entries, cancellationToken);
            return new QrcScanResult
            {
                Lyrics = document,
                Blocks = blocks,
                Candidates = candidates.Count,
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new QrcScanResult { Error = "扫描本地 QRC 缓存失败：" + ex.Message };
        }
    }

    /// <summary>
    /// Attach QQ Music's translation or Cantonese romanization to an already loaded original.
    /// Used for a document found in memory: its companion files may still exist on disk.
    /// Failures are deliberately silent; the word-level lyrics remain fully usable.
    /// </summary>
    public void AttachCompanion(
        LyricsDocument document, string title, string artist, string album, long durationMs,
        CancellationToken cancellationToken)
    {
        try
        {
            if (document.Variant != "original") return;
            var japanese = BilingualLyrics.ContainsJapanese(document);
            if (document.HasSecondary && !japanese) return;
            var directory = FindCacheDirectory();
            if (directory is null) return;
            var entries = CollectEntries(directory, title, artist, album, durationMs, cancellationToken);
            AttachCompanion(document, entries, cancellationToken);
            if (document.HasSecondary &&
                (!japanese || document.Sentences.Any(s => !string.IsNullOrWhiteSpace(s.RomanizationText)))) return;

            // SMTC can briefly publish the previous track's duration while title/artist are
            // already current. Strict duration matching would then hide an existing companion
            // file. Retry without the duration gate; line-start alignment below still prevents
            // a companion from a different recording from being attached.
            var relaxedEntries = CollectEntries(directory, title, artist, album, 0, cancellationToken);
            AttachCompanion(document, relaxedEntries, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Companion data is optional.
        }
    }

    private static void AttachCompanion(
        LyricsDocument document, IReadOnlyList<CacheEntry> entries, CancellationToken cancellationToken)
    {
        if (document.Variant != "original") return;
        var japanese = BilingualLyrics.ContainsJapanese(document);
        if (!japanese && document.HasSecondary && document.SecondaryKind == "translation") return;

        // Prefer a real translation when QQ Music has one (English songs almost always
        // take this path). Japanese songs can carry both a translation and a supplied
        // reading, so a successful translation must not stop the reading lookup.
        var translation = entries.Where(entry => entry.Kind == "qmts")
            .OrderByDescending(entry => entry.Score).FirstOrDefault();
        var translated = translation is not null &&
            TryDecryptEntry(translation, out var translationText, cancellationToken) &&
            BilingualLyrics.FromTranslationLrc(translationText) is { } translationCompanion &&
            BilingualLyrics.Apply(document, translationCompanion) > 0;
        if (translated && !japanese) return;

        if (!japanese && document.HasSecondary) return;
        if (japanese && document.Sentences.Any(s => !string.IsNullOrWhiteSpace(s.RomanizationText))) return;
        if (!japanese && !BilingualLyrics.LooksLikeHanOriginal(document)) return;
        var romanization = entries.Where(entry => entry.Kind == "qmroma")
            .OrderByDescending(entry => entry.Score).FirstOrDefault();
        if (romanization is null ||
            !TryDecryptEntry(romanization, out var romanizationXml, cancellationToken))
            return;

        var extracted = QrcParser.ExtractCandidatesFromXml(romanizationXml, "QQ 音乐本地缓存 · 音译");
        foreach (var candidate in extracted)
        {
            var companion = BilingualLyrics.FromRomanizationQrc(candidate.Content, document);
            if (companion is not null && BilingualLyrics.Apply(document, companion) > 0) return;
        }
    }

    private static bool TryDecryptEntry(CacheEntry entry, out string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        text = "";
        try
        {
            var bytes = ReadAllBytesShared(entry.Path);
            return QrcCacheDecryptor.TryDecryptText(bytes, out text, out _);
        }
        catch
        {
            return false;
        }
    }

    private static List<CacheEntry> CollectEntries(
        string directory, string title, string artist, string album, long durationMs,
        CancellationToken cancellationToken)
    {
        var entries = new List<CacheEntry>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.qrc", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = CacheName.Match(System.IO.Path.GetFileName(path));
            if (!match.Success) continue;
            var parsed = ParseBaseName(match.Groups["base"].Value);
            if (parsed is null) continue;

            var titleScore = TitleScore(parsed.Value.Title, title);
            if (titleScore <= 0) continue;
            var artistScore = ArtistScore(parsed.Value.Artist, artist);
            if (artistScore < 0) continue;

            var durationDiff = 0.0;
            if (durationMs > 0 && parsed.Value.DurationSec > 0)
            {
                durationDiff = Math.Abs(parsed.Value.DurationSec - durationMs / 1000.0);
                if (durationDiff > 3.0) continue;
            }
            else
            {
                durationDiff = 1.0;
            }

            var albumScore = 0.0;
            var targetAlbum = LyricsSelector.Normalize(album);
            var fileAlbum = LyricsSelector.Normalize(parsed.Value.Album);
            if (targetAlbum.Length > 0 && fileAlbum.Length > 0)
                albumScore = targetAlbum == fileAlbum ? 15 : 0;

            var kind = match.Groups["kind"].Value.ToLowerInvariant();
            var kindPenalty = kind == "qm" ? 0 : -80;
            var score = titleScore + artistScore + albumScore +
                        Math.Max(0, 30 - durationDiff * 10) + kindPenalty;
            entries.Add(new CacheEntry(path, parsed.Value.Title, parsed.Value.Artist,
                parsed.Value.Album, parsed.Value.DurationSec, score, kind));
        }
        return entries;
    }

    /// <summary>Locate QQMusicLyricNew, preferring the cache root configured by QQ Music itself.</summary>
    public static string? FindCacheDirectory()
    {
        var overrideDir = Environment.GetEnvironmentVariable("LYRISYNC_QRC_CACHE");
        if (!string.IsNullOrWhiteSpace(overrideDir) && Directory.Exists(overrideDir))
            return overrideDir;

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var config = System.IO.Path.Combine(appData, "Tencent", "QQMusic", "WebkitCachePath.ini");
        try
        {
            if (File.Exists(config))
            {
                foreach (var rawLine in File.ReadLines(config))
                {
                    var line = rawLine.Trim();
                    if (!line.StartsWith("Path=", StringComparison.OrdinalIgnoreCase)) continue;
                    var webkitCache = line["Path=".Length..].Trim().Trim('"');
                    var musicRoot = Directory.GetParent(webkitCache)?.FullName;
                    if (!string.IsNullOrEmpty(musicRoot))
                    {
                        var candidate = System.IO.Path.Combine(musicRoot, "QQMusicLyricNew");
                        if (Directory.Exists(candidate)) return candidate;
                    }
                }
            }
        }
        catch
        {
            // fall through to conventional locations
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var direct = new[]
        {
            System.IO.Path.Combine(appData, "Tencent", "QQMusic", "QQMusicLyricNew"),
            System.IO.Path.Combine(localAppData, "Tencent", "QQMusic", "QQMusicLyricNew"),
            System.IO.Path.Combine(userProfile, "Music", "QQMusicLyricNew"),
            System.IO.Path.Combine(userProfile, "Music", "QQMusic", "QQMusicLyricNew"),
        };
        foreach (var candidate in direct)
        {
            if (Directory.Exists(candidate)) return candidate;
        }

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                    continue;
                foreach (var relative in new[]
                         {
                             @"Cache\Music\QQMusicLyricNew", @"Music\QQMusicLyricNew",
                             @"QQMusic\QQMusicLyricNew", @"Tencent\QQMusic\QQMusicLyricNew",
                         })
                {
                    var candidate = System.IO.Path.Combine(drive.RootDirectory.FullName, relative);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }
        }
        catch
        {
            // no drive scan available
        }
        return null;
    }

    private static (string Artist, string Title, string Album, int DurationSec)? ParseBaseName(string baseName)
    {
        // "artist - title - durationSeconds - album"
        var last = baseName.LastIndexOf(" - ", StringComparison.Ordinal);
        if (last <= 0) return null;
        var album = baseName[(last + 3)..].Trim();
        var rest = baseName[..last];

        var previous = rest.LastIndexOf(" - ", StringComparison.Ordinal);
        if (previous <= 0) return null;
        var durationText = rest[(previous + 3)..].Trim();
        if (!int.TryParse(durationText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var duration) ||
            duration <= 0)
            return null;
        rest = rest[..previous];

        previous = rest.LastIndexOf(" - ", StringComparison.Ordinal);
        if (previous <= 0) return null;
        var title = rest[(previous + 3)..].Trim();
        var artist = rest[..previous].Trim();
        if (artist.Length == 0 || title.Length == 0) return null;
        return (artist, title, album, duration);
    }

    private static double TitleScore(string fileTitle, string targetTitle)
    {
        var file = LyricsSelector.Normalize(fileTitle);
        var target = LyricsSelector.Normalize(targetTitle);
        if (file.Length == 0 || target.Length == 0) return 0;
        if (file == target) return 100;
        if (file.Contains(target, StringComparison.Ordinal) || target.Contains(file, StringComparison.Ordinal))
            return 55 + 20.0 * Math.Min(file.Length, target.Length) / Math.Max(file.Length, target.Length);
        return 0;
    }

    private static double ArtistScore(string fileArtist, string targetArtist)
    {
        var file = SplitArtists(fileArtist);
        var target = SplitArtists(targetArtist);
        if (file.Count == 0 || target.Count == 0) return 0;
        return target.Any(t => file.Any(f =>
            f == t || (f.Length >= 2 && t.Length >= 2 && (f.Contains(t) || t.Contains(f))))) ? 40 : -1;
    }

    private static List<string> SplitArtists(string? artist)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(artist)) return list;
        var whole = LyricsSelector.Normalize(artist);
        if (whole.Length > 0) list.Add(whole);
        foreach (var part in ArtistSplit.Split(artist))
        {
            var normalized = LyricsSelector.Normalize(part);
            if (normalized.Length > 0 && !list.Contains(normalized)) list.Add(normalized);
        }
        return list;
    }

    private static byte[] ReadAllBytesShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
