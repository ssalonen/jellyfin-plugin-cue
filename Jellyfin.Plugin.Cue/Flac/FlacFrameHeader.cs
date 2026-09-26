using System;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// The header of one FLAC frame.
/// </summary>
/// <param name="Length">The length of the header in bytes.</param>
/// <param name="BlockSize">The sample count of the frame.</param>
/// <param name="SampleRate">The sample rate the frame declares, or zero when it defers to STREAMINFO.</param>
/// <param name="VariableBlockSize">Whether the coded number is a sample number instead of a frame number.</param>
/// <param name="CodedNumber">The frame number or the sample number, as the blocking strategy decides.</param>
public readonly record struct FlacFrameHeader(int Length, int BlockSize, int SampleRate, bool VariableBlockSize, long CodedNumber)
{
    private static readonly int[] _blockSizes = [0, 192, 576, 1152, 2304, 4608, 0, 0, 256, 512, 1024, 2048, 4096, 8192, 16384, 32768];

    private static readonly int[] _sampleRates = [0, 88200, 176400, 192000, 8000, 16000, 22050, 24000, 32000, 44100, 48000, 96000, 0, 0, 0, -1];

    /// <summary>
    /// Gets the first sample of the frame.
    /// </summary>
    public long StartSample => VariableBlockSize ? CodedNumber : CodedNumber * BlockSize;

    /// <summary>
    /// Reads a frame header.
    /// </summary>
    /// <param name="data">The bytes starting at the sync code.</param>
    /// <param name="header">The header that was read.</param>
    /// <returns>True when the bytes hold a well formed header with a matching CRC.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, out FlacFrameHeader header)
    {
        header = default;
        if (data.Length < 5 || data[0] != 0xFF || (data[1] & 0xFE) != 0xF8)
        {
            return false;
        }

        var variable = (data[1] & 0x01) != 0;
        var blockSizeBits = data[2] >> 4;
        var sampleRateBits = data[2] & 0x0F;
        var channelBits = data[3] >> 4;
        var sampleSizeBits = (data[3] >> 1) & 0x07;

        if (blockSizeBits == 0 || sampleRateBits == 0x0F || channelBits > 10 || sampleSizeBits == 3 || (data[3] & 0x01) != 0)
        {
            return false;
        }

        var position = 4;
        if (!TryReadCodedNumber(data, ref position, out var codedNumber))
        {
            return false;
        }

        var blockSize = _blockSizes[blockSizeBits];
        if (blockSizeBits == 6)
        {
            if (position >= data.Length)
            {
                return false;
            }

            blockSize = data[position] + 1;
            position += 1;
        }
        else if (blockSizeBits == 7)
        {
            if (position + 1 >= data.Length)
            {
                return false;
            }

            blockSize = ((data[position] << 8) | data[position + 1]) + 1;
            position += 2;
        }

        var sampleRate = _sampleRates[sampleRateBits];
        if (sampleRateBits == 12)
        {
            if (position >= data.Length)
            {
                return false;
            }

            sampleRate = data[position] * 1000;
            position += 1;
        }
        else if (sampleRateBits is 13 or 14)
        {
            if (position + 1 >= data.Length)
            {
                return false;
            }

            sampleRate = (data[position] << 8) | data[position + 1];
            if (sampleRateBits == 14)
            {
                sampleRate *= 10;
            }

            position += 2;
        }

        if (position >= data.Length || data[position] != Crc8(data[..position]))
        {
            return false;
        }

        position += 1;
        header = new FlacFrameHeader(position, blockSize, sampleRate, variable, codedNumber);
        return true;
    }

    /// <summary>
    /// Computes the CRC-8 a frame header is checked with.
    /// </summary>
    /// <param name="data">The header bytes in front of the CRC.</param>
    /// <returns>The CRC-8 value.</returns>
    public static byte Crc8(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (byte)((crc & 0x80) != 0 ? (crc << 1) ^ 0x07 : crc << 1);
            }
        }

        return crc;
    }

    private static bool TryReadCodedNumber(ReadOnlySpan<byte> data, ref int position, out long value)
    {
        value = 0;
        if (position >= data.Length)
        {
            return false;
        }

        var first = data[position];
        position += 1;

        if ((first & 0x80) == 0)
        {
            value = first;
            return true;
        }

        var extra = 0;
        var mask = 0x40;
        while ((first & mask) != 0 && extra < 6)
        {
            extra++;
            mask >>= 1;
        }

        if (extra == 0 || extra > 6)
        {
            return false;
        }

        value = first & (mask - 1);
        for (var i = 0; i < extra; i++)
        {
            if (position >= data.Length || (data[position] & 0xC0) != 0x80)
            {
                return false;
            }

            value = (value << 6) | (long)(data[position] & 0x3F);
            position += 1;
        }

        return true;
    }
}
