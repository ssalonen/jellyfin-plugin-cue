using System;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// The CRC-16 a FLAC frame ends with.
/// </summary>
public static class FlacCrc16
{
    private static readonly ushort[] _table = BuildTable();

    /// <summary>
    /// Folds more bytes into a running value.
    /// </summary>
    /// <param name="crc">The value so far, starting at zero.</param>
    /// <param name="data">The bytes to fold in.</param>
    /// <returns>The new value.</returns>
    public static ushort Update(ushort crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc = Update(crc, value);
        }

        return crc;
    }

    /// <summary>
    /// Folds one byte into a running value.
    /// </summary>
    /// <param name="crc">The value so far, starting at zero.</param>
    /// <param name="value">The byte to fold in.</param>
    /// <returns>The new value.</returns>
    public static ushort Update(ushort crc, byte value) =>
        (ushort)((crc << 8) ^ _table[(crc >> 8) ^ value]);

    /// <summary>
    /// Computes the value of a whole frame.
    /// </summary>
    /// <param name="data">The frame bytes in front of the CRC.</param>
    /// <returns>The CRC-16 value.</returns>
    public static ushort Compute(ReadOnlySpan<byte> data) => Update(0, data);

    private static ushort[] BuildTable()
    {
        var table = new ushort[256];
        for (var i = 0; i < 256; i++)
        {
            var value = (ushort)(i << 8);
            for (var bit = 0; bit < 8; bit++)
            {
                value = (ushort)((value & 0x8000) != 0 ? (value << 1) ^ 0x8005 : value << 1);
            }

            table[i] = value;
        }

        return table;
    }
}
