using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// Turns the bytes of a cue sheet into text.
/// </summary>
public static class CueTextReader
{
    /// <summary>
    /// The code page used when nothing else fits and the configuration names nothing.
    /// </summary>
    public const string DefaultFallbackEncoding = "windows-1250";

    private static readonly string[] _candidates = ["shift_jis", "windows-1250", "windows-1251", "windows-1252"];

    /// <summary>
    /// Makes the single-byte and Japanese code pages available to <see cref="Encoding.GetEncoding(string)"/>.
    /// </summary>
    public static void RegisterCodePages()
    {
        // RegisterProvider ignores duplicates. Each caller must wait for actual
        // registration before it can look up an encoding on another thread.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>
    /// Decodes the bytes of a cue sheet.
    /// </summary>
    /// <param name="bytes">The raw file.</param>
    /// <param name="forcedEncoding">An encoding name that overrides detection, or null.</param>
    /// <param name="fallbackEncoding">The encoding to prefer when detection is ambiguous.</param>
    /// <returns>The text and the name of the encoding it was read with.</returns>
    public static (string Text, string Encoding) Read(ReadOnlySpan<byte> bytes, string? forcedEncoding, string? fallbackEncoding)
    {
        RegisterCodePages();

        if (TryBom(bytes, out var bomEncoding, out var bomLength))
        {
            return (bomEncoding.GetString(bytes[bomLength..]), bomEncoding.WebName);
        }

        var forced = Resolve(forcedEncoding);
        if (forced is not null)
        {
            return (Decode(forced, bytes) ?? Encoding.UTF8.GetString(bytes), forced.WebName);
        }

        if (IsAscii(bytes))
        {
            return (Encoding.UTF8.GetString(bytes), "us-ascii");
        }

        var utf8 = Decode(Strict(Encoding.UTF8), bytes);
        if (utf8 is not null)
        {
            return (utf8, "utf-8");
        }

        var order = new List<string>(_candidates.Length + 1);
        var preferred = Resolve(fallbackEncoding) ?? Resolve(DefaultFallbackEncoding);
        if (preferred is not null)
        {
            order.Add(preferred.WebName);
        }

        foreach (var candidate in _candidates)
        {
            var resolved = Resolve(candidate);
            if (resolved is not null && !order.Contains(resolved.WebName, StringComparer.Ordinal))
            {
                order.Add(resolved.WebName);
            }
        }

        string? bestText = null;
        var bestName = "utf-8";
        var bestScore = int.MinValue;
        var rank = order.Count;

        foreach (var name in order)
        {
            var encoding = Resolve(name);
            var text = encoding is null ? null : Decode(encoding, bytes);
            if (text is not null)
            {
                var score = (Score(text) * 16) + rank;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestText = text;
                    bestName = encoding!.WebName;
                }
            }

            rank--;
        }

        return bestText is null
            ? (Encoding.UTF8.GetString(bytes), "utf-8")
            : (bestText, bestName);
    }

    private static bool TryBom(ReadOnlySpan<byte> bytes, out Encoding encoding, out int length)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = Encoding.UTF8;
            length = 3;
            return true;
        }

        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
        {
            encoding = new UTF32Encoding(false, true);
            length = 4;
            return true;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = Encoding.Unicode;
            length = 2;
            return true;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = Encoding.BigEndianUnicode;
            length = 2;
            return true;
        }

        encoding = Encoding.UTF8;
        length = 0;
        return false;
    }

    private static Encoding? Resolve(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        RegisterCodePages();
        try
        {
            var trimmed = name.Trim();
            return int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var codePage)
                ? Strict(Encoding.GetEncoding(codePage))
                : Strict(Encoding.GetEncoding(trimmed));
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static Encoding Strict(Encoding encoding) =>
        Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ReplacementFallback, DecoderFallback.ExceptionFallback);

    private static string? Decode(Encoding encoding, ReadOnlySpan<byte> bytes)
    {
        try
        {
            return encoding.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static bool IsAscii(ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            if (b >= 0x80)
            {
                return false;
            }
        }

        return true;
    }

    private static int Score(string text)
    {
        var score = 0;
        foreach (var c in text)
        {
            if (c < 0x80)
            {
                continue;
            }

            if (c is >= '\u0080' and <= '\u009F')
            {
                score -= 8;
            }
            else if (char.IsLetter(c))
            {
                score += 2;
            }
            else if (char.IsPunctuation(c) || char.IsSymbol(c))
            {
                score -= 1;
            }
            else
            {
                score -= 2;
            }
        }

        return score;
    }
}
