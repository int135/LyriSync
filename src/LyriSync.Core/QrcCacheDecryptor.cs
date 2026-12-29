using System.IO.Compression;
using System.Text;

namespace LyriSync.Core;

/// <summary>
/// Decrypts QQ Music's local QQMusicLyricNew/*.qrc cache files (the "new" QMC1 wrapper):
///   whole-file QMC1 XOR stream → drop the 11-byte decoded "[offset:0]\n" prefix →
///   QRC Triple-DES variant (ECB, 8-byte blocks) → zlib → UTF-8 text
///   (_qm/_qmRoma are &lt;QrcInfos&gt; XML; _qmts is LRC translation).
/// QMC1 is a fixed-key XOR and the QRC cipher is the MIT-licensed WXRIW/QQMusicDecoder
/// DES variant in DesHelper.cs. No QQ Music process or network is needed for this path.
/// </summary>
public static class QrcCacheDecryptor
{
    private const int LocalHeaderLength = 11;

    private static readonly byte[] DesKey = Encoding.ASCII.GetBytes("!@#)(*$%123ZXC!@!@#)(NHL");

    // 128-byte QMC1 mask table. For offsets up to 0x7FFF (all real QRC cache files here:
    // maximum observed is 13 KB), it is simply Qmc1Key[offset & 0x7F].
    private static readonly byte[] Qmc1Key = Convert.FromHexString(
        "c34ad6ca9067f752d8a166629f5b0900c35e95239f13117ed8923fbc90bb740e" +
        "c347743d90aa3f51d8f411849fde951dc3c609d59ffa66f9d8f0f7a090a1d6f3" +
        "c3f3d6a190a0f7f0d8f966fa9fd509c6c31d95de9f8411f4d8513faa903d7447" +
        "c30e74bb90bc3f92d87e11139f23955ec300095b9f6266a1d852f76790cad64a");

    public static bool TryDecrypt(byte[] fileBytes, out string xml, out string? error)
    {
        xml = "";
        error = null;
        if (!TryDecryptText(fileBytes, out var text, out error)) return false;
        if (!text.Contains("<QrcInfos>", StringComparison.Ordinal))
        {
            error = "解密结果不是 QRC XML";
            return false;
        }
        xml = text;
        return true;
    }

    /// <summary>
    /// Decrypt a local cache file to its text payload. _qm/_qmRoma are QRC XML; _qmts is LRC,
    /// so the caller decides which format to parse. The cryptographic pipeline is identical.
    /// </summary>
    public static bool TryDecryptText(byte[] fileBytes, out string text, out string? error)
    {
        text = "";
        error = null;
        if (fileBytes is null || fileBytes.Length < LocalHeaderLength + 8)
        {
            error = "QRC 缓存文件过短";
            return false;
        }

        try
        {
            var decoded = (byte[])fileBytes.Clone();
            for (var i = 0; i < decoded.Length; i++)
            {
                var index = i > 0x7FFF ? (i % 0x7FFF) & 0x7F : i & 0x7F;
                decoded[i] ^= Qmc1Key[index];
            }

            var payloadLength = decoded.Length - LocalHeaderLength;
            payloadLength -= payloadLength % 8;
            if (payloadLength < 8)
            {
                error = "QRC 缓存加密主体过短";
                return false;
            }

            var payload = new byte[payloadLength];
            Buffer.BlockCopy(decoded, LocalHeaderLength, payload, 0, payloadLength);

            var schedule = new byte[3][][];
            for (var i = 0; i < 3; i++)
            {
                schedule[i] = new byte[16][];
                for (var j = 0; j < 16; j++) schedule[i][j] = new byte[6];
            }
            DesHelper.TripleDESKeySetup(DesKey, schedule, DesHelper.DECRYPT);

            var compressed = new byte[payloadLength];
            var inputBlock = new byte[8];
            var outputBlock = new byte[8];
            for (var offset = 0; offset < payloadLength; offset += 8)
            {
                Buffer.BlockCopy(payload, offset, inputBlock, 0, 8);
                DesHelper.TripleDESCrypt(inputBlock, outputBlock, schedule);
                Buffer.BlockCopy(outputBlock, 0, compressed, offset, 8);
            }

            using var compressedStream = new MemoryStream(compressed, writable: false);
            using var zlib = new ZLibStream(compressedStream, CompressionMode.Decompress);
            using var inflated = new MemoryStream();
            zlib.CopyTo(inflated);
            var xmlBytes = inflated.ToArray();
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            text = strictUtf8.GetString(xmlBytes);
            return true;
        }
        catch (Exception ex)
        {
            error = "QRC 缓存解密失败：" + ex.Message;
            return false;
        }
    }
}
