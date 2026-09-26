using System;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// The STREAMINFO metadata block of a FLAC file.
/// </summary>
public sealed class FlacStreamInfo
{
    /// <summary>
    /// The size of the block body in bytes.
    /// </summary>
    public const int BlockLength = 34;

    /// <summary>
    /// Initializes a new instance of the <see cref="FlacStreamInfo"/> class.
    /// </summary>
    /// <param name="raw">The 34 bytes of the block body.</param>
    public FlacStreamInfo(ReadOnlySpan<byte> raw)
    {
        if (raw.Length != BlockLength)
        {
            throw new ArgumentException("A STREAMINFO block is 34 bytes.", nameof(raw));
        }

        Raw = raw.ToArray();
        MinBlockSize = (raw[0] << 8) | raw[1];
        MaxBlockSize = (raw[2] << 8) | raw[3];
        MinFrameSize = (raw[4] << 16) | (raw[5] << 8) | raw[6];
        MaxFrameSize = (raw[7] << 16) | (raw[8] << 8) | raw[9];
        SampleRate = (raw[10] << 12) | (raw[11] << 4) | (raw[12] >> 4);
        Channels = ((raw[12] >> 1) & 0x07) + 1;
        BitsPerSample = (((raw[12] & 0x01) << 4) | (raw[13] >> 4)) + 1;
        TotalSamples = ((long)(raw[13] & 0x0F) << 32)
            | ((long)raw[14] << 24)
            | ((long)raw[15] << 16)
            | ((long)raw[16] << 8)
            | raw[17];
    }

    internal byte[] Raw { get; }

    /// <summary>
    /// Gets the smallest block size in samples.
    /// </summary>
    public int MinBlockSize { get; }

    /// <summary>
    /// Gets the largest block size in samples.
    /// </summary>
    public int MaxBlockSize { get; }

    /// <summary>
    /// Gets the smallest frame size in bytes, or zero when unknown.
    /// </summary>
    public int MinFrameSize { get; }

    /// <summary>
    /// Gets the largest frame size in bytes, or zero when unknown.
    /// </summary>
    public int MaxFrameSize { get; }

    /// <summary>
    /// Gets the sample rate in Hz.
    /// </summary>
    public int SampleRate { get; }

    /// <summary>
    /// Gets the channel count.
    /// </summary>
    public int Channels { get; }

    /// <summary>
    /// Gets the bit depth.
    /// </summary>
    public int BitsPerSample { get; }

    /// <summary>
    /// Gets the total sample count, or zero when unknown.
    /// </summary>
    public long TotalSamples { get; }

    /// <summary>
    /// Gets a value indicating whether the block size is the same for every frame.
    /// </summary>
    public bool HasFixedBlockSize => MinBlockSize == MaxBlockSize && MinBlockSize > 0;

    /// <summary>
    /// Builds a copy of the block body that claims a different sample count and carries no signature.
    /// </summary>
    /// <param name="totalSamples">The sample count to write.</param>
    /// <returns>A new 34 byte block body.</returns>
    public byte[] WithTotalSamples(long totalSamples)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(totalSamples);

        var copy = (byte[])Raw.Clone();
        copy[13] = (byte)((copy[13] & 0xF0) | (byte)((totalSamples >> 32) & 0x0F));
        copy[14] = (byte)((totalSamples >> 24) & 0xFF);
        copy[15] = (byte)((totalSamples >> 16) & 0xFF);
        copy[16] = (byte)((totalSamples >> 8) & 0xFF);
        copy[17] = (byte)(totalSamples & 0xFF);
        Array.Clear(copy, 18, 16);
        return copy;
    }
}
