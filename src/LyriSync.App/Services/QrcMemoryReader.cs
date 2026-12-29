using System.Buffers;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using LyriSync.Core;

namespace LyriSync.App.Services;

internal sealed class QrcScanResult
{
    public LyricsDocument? Lyrics { get; init; }
    public int Blocks { get; init; }
    public int Candidates { get; init; }
    public long BytesScanned { get; init; }
    public string? Error { get; init; }
    public bool Cancelled { get; init; }
}

/// <summary>
/// Read-only miner for the decrypted QRC XML that QQ Music keeps in its own address space while
/// a song with word-level lyrics is loaded. It never writes to QQ Music and requires no DLL injection.
/// </summary>
internal sealed class QrcMemoryReader
{
    private const ulong ScanLimit = 0x80000000UL;
    private const ulong MaxRegionBytes = 64UL * 1024 * 1024;
    private static readonly byte[] OpenTag = "<QrcInfos>"u8.ToArray();
    private static readonly byte[] CloseTag = "</QrcInfos>"u8.ToArray();

    public QrcScanResult Scan(string title, string artist, CancellationToken cancellationToken)
    {
        var candidates = new List<LyricsCandidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        long bytesScanned = 0;
        var blocks = 0;
        var sawProcess = false;
        var denied = false;
        var pids = new List<int>();

        try
        {
            var processes = Process.GetProcessesByName("QQMusic");
            try
            {
                foreach (var process in processes)
                {
                    pids.Add(process.Id);
                    process.Dispose();
                }
            }
            finally
            {
                // individual processes were already disposed
            }
        }
        catch (Exception ex)
        {
            return new QrcScanResult { Error = "无法枚举 QQ 音乐进程：" + ex.Message };
        }

        if (pids.Count == 0)
            return new QrcScanResult { Error = "QQ 音乐未运行" };

        foreach (var pid in pids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sawProcess = true;
            var handle = NativeMethods.OpenProcess(
                NativeMethods.ProcessVmRead | NativeMethods.ProcessQueryInformation, false, pid);
            if (handle == IntPtr.Zero)
            {
                denied = true;
                continue;
            }

            try
            {
                ScanProcess(handle, candidates, seen, ref blocks, ref bytesScanned, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // A region can disappear while the media session is changing songs; keep going.
            }
            finally
            {
                NativeMethods.CloseHandle(handle);
            }
        }

        if (candidates.Count == 0)
        {
            var error = denied && !sawProcess
                ? "无法打开 QQ 音乐进程"
                : blocks == 0
                    ? "QQ 音乐内存中尚未找到已加载的 QRC 歌词"
                    : "内存中找到了歌词，但标题/歌手与当前歌曲不匹配";
            return new QrcScanResult
            {
                Blocks = blocks,
                Candidates = candidates.Count,
                BytesScanned = bytesScanned,
                Error = error,
            };
        }

        var document = LyricsSelector.Select(candidates, title, artist);
        if (document is null)
        {
            return new QrcScanResult
            {
                Blocks = blocks,
                Candidates = candidates.Count,
                BytesScanned = bytesScanned,
                Error = "已读到 QRC 块，但没有与当前歌曲标题/歌手匹配的版本",
            };
        }

        document.Source = "QQ 音乐内存 · 已解密 QRC";
        return new QrcScanResult
        {
            Lyrics = document,
            Blocks = blocks,
            Candidates = candidates.Count,
            BytesScanned = bytesScanned,
        };
    }

    private static void ScanProcess(
        IntPtr handle,
        List<LyricsCandidate> candidates,
        HashSet<string> seen,
        ref int blocks,
        ref long bytesScanned,
        CancellationToken cancellationToken)
    {
        ulong address = 0;
        var mbiSize = (nuint)Marshal.SizeOf<NativeMethods.MemoryBasicInformation>();

        while (address < ScanLimit)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (NativeMethods.VirtualQueryEx(
                    handle, (IntPtr)(long)address, out var info, mbiSize) == 0)
                break;

            var baseAddress = (ulong)info.BaseAddress.ToInt64();
            var regionSize = (ulong)info.RegionSize;
            if (regionSize == 0) break;
            var next = baseAddress + regionSize;

            var readable = info.State == NativeMethods.MemCommit &&
                           (info.Protect & (NativeMethods.PageGuard | NativeMethods.PageNoAccess)) == 0 &&
                           IsReadable(info.Protect);
            if (readable && regionSize <= MaxRegionBytes && baseAddress < ScanLimit)
            {
                var capped = Math.Min(regionSize, ScanLimit - baseAddress);
                var buffer = ArrayPool<byte>.Shared.Rent((int)capped);
                try
                {
                    if (NativeMethods.ReadProcessMemory(
                            handle, (IntPtr)(long)baseAddress, buffer, (nuint)capped, out var read) &&
                        read > 0)
                    {
                        bytesScanned += (long)read;
                        ExtractBlocks(buffer.AsSpan(0, (int)read), candidates, seen, ref blocks);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }

            if (next <= address) break;
            address = next;
        }
    }

    private static void ExtractBlocks(
        ReadOnlySpan<byte> data,
        List<LyricsCandidate> candidates,
        HashSet<string> seen,
        ref int blocks)
    {
        var position = 0;
        while (position < data.Length)
        {
            var relativeStart = data[position..].IndexOf(OpenTag);
            if (relativeStart < 0) break;
            var start = position + relativeStart;
            var afterOpen = start + OpenTag.Length;
            if (afterOpen >= data.Length) break;

            var relativeEnd = data[afterOpen..].IndexOf(CloseTag);
            if (relativeEnd < 0) break;
            var end = afterOpen + relativeEnd + CloseTag.Length;
            position = end;

            if (end - start > 4 * 1024 * 1024) continue;
            string xml;
            try
            {
                // Lenient decoding is deliberate: a block can be caught mid-rewrite and
                // contain invalid bytes in one line. QrcParser drops damaged lines, so the
                // rest of the lyric remains usable.
                xml = Encoding.UTF8.GetString(data[start..end]);
            }
            catch
            {
                continue;
            }

            var extracted = QrcParser.ExtractCandidatesFromXml(xml, "QQ 音乐内存");
            if (extracted.Count == 0) continue;
            blocks++;
            foreach (var candidate in extracted)
            {
                if (seen.Add(candidate.Content)) candidates.Add(candidate);
            }
        }
    }

    private static bool IsReadable(uint protect)
    {
        var baseProtect = protect & 0xFF;
        return baseProtect is NativeMethods.PageReadOnly or NativeMethods.PageReadWrite
            or NativeMethods.PageWriteCopy or NativeMethods.PageExecuteRead
            or NativeMethods.PageExecuteReadWrite or NativeMethods.PageExecuteWriteCopy;
    }
}
