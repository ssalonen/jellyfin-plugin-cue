using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Jellyfin.Plugin.Cue.Flac;

namespace Jellyfin.Plugin.Cue.Tests;

internal sealed class FlacBuilder
{
    public const int BlockSize = 4096;
    public const int PayloadLength = 96;

    public int SampleRate { get; set; } = 44100;

    public int Frames { get; set; } = 64;

    public bool WithSeekTable { get; set; }

    public string? CueSheetTag { get; set; }

    public int AudioOffset { get; private set; }

    public long TotalSamples => (long)Frames * BlockSize;

    public int FrameLength { get; private set; }

    public byte[] Build()
    {
        var frames = new List<byte[]>(Frames);
        for (var i = 0; i < Frames; i++)
        {
            frames.Add(Frame(i));
        }

        FrameLength = frames[0].Length;

        using var buffer = new MemoryStream();
        buffer.Write("fLaC"u8);

        var blocks = new List<(int Type, byte[] Body)> { (0, StreamInfo()) };
        if (WithSeekTable)
        {
            blocks.Add((3, SeekTable(frames)));
        }

        if (CueSheetTag is not null)
        {
            blocks.Add((4, VorbisComment(CueSheetTag)));
        }

        for (var i = 0; i < blocks.Count; i++)
        {
            var (type, body) = blocks[i];
            var last = i == blocks.Count - 1;
            buffer.WriteByte((byte)((last ? 0x80 : 0x00) | type));
            buffer.WriteByte((byte)((body.Length >> 16) & 0xFF));
            buffer.WriteByte((byte)((body.Length >> 8) & 0xFF));
            buffer.WriteByte((byte)(body.Length & 0xFF));
            buffer.Write(body);
        }

        AudioOffset = (int)buffer.Length;
        foreach (var frame in frames)
        {
            buffer.Write(frame);
        }

        return buffer.ToArray();
    }

    private byte[] StreamInfo()
    {
        var body = new byte[FlacStreamInfo.BlockLength];
        body[0] = (byte)(BlockSize >> 8);
        body[1] = (byte)(BlockSize & 0xFF);
        body[2] = body[0];
        body[3] = body[1];
        body[10] = (byte)((SampleRate >> 12) & 0xFF);
        body[11] = (byte)((SampleRate >> 4) & 0xFF);
        body[12] = (byte)(((SampleRate & 0x0F) << 4) | (1 << 1) | 0);
        body[13] = (byte)((15 << 4) | (byte)((TotalSamples >> 32) & 0x0F));
        body[14] = (byte)((TotalSamples >> 24) & 0xFF);
        body[15] = (byte)((TotalSamples >> 16) & 0xFF);
        body[16] = (byte)((TotalSamples >> 8) & 0xFF);
        body[17] = (byte)(TotalSamples & 0xFF);
        return body;
    }

    private static byte[] SeekTable(List<byte[]> frames)
    {
        var points = new List<byte>();
        var offset = 0L;
        for (var i = 0; i < frames.Count; i++)
        {
            if (i % 8 == 0)
            {
                points.AddRange(BigEndian((long)i * BlockSize));
                points.AddRange(BigEndian(offset));
                points.Add((byte)(BlockSize >> 8));
                points.Add((byte)(BlockSize & 0xFF));
            }

            offset += frames[i].Length;
        }

        return [.. points];
    }

    private static byte[] VorbisComment(string cueSheet)
    {
        var vendor = "cue-plugin-tests"u8.ToArray();
        var entry = Encoding.UTF8.GetBytes("CUESHEET=" + cueSheet);
        using var buffer = new MemoryStream();
        buffer.Write(LittleEndian(vendor.Length));
        buffer.Write(vendor);
        buffer.Write(LittleEndian(1));
        buffer.Write(LittleEndian(entry.Length));
        buffer.Write(entry);
        return buffer.ToArray();
    }

    private byte[] Frame(int number)
    {
        var header = new List<byte> { 0xFF, 0xF8, 0xC9, 0x18 };
        header.AddRange(CodedNumber(number));
        header.Add(FlacFrameHeader.Crc8([.. header]));

        var frame = new byte[header.Count + PayloadLength + 2];
        header.CopyTo(frame);
        for (var i = 0; i < PayloadLength; i++)
        {
            frame[header.Count + i] = (byte)(0x11 + ((number + i) % 0x40));
        }

        var crc = FlacCrc16.Compute(frame.AsSpan(0, header.Count + PayloadLength));
        frame[^2] = (byte)(crc >> 8);
        frame[^1] = (byte)(crc & 0xFF);
        return frame;
    }

    private static IEnumerable<byte> CodedNumber(long value)
    {
        if (value < 0x80)
        {
            return [(byte)value];
        }

        var lengths = new (long Limit, int Bytes, int Prefix)[]
        {
            (0x800L, 2, 0xC0),
            (0x10000L, 3, 0xE0),
            (0x200000L, 4, 0xF0)
        };

        foreach (var (limit, bytes, prefix) in lengths)
        {
            if (value >= limit)
            {
                continue;
            }

            var result = new byte[bytes];
            for (var i = bytes - 1; i > 0; i--)
            {
                result[i] = (byte)(0x80 | (value & 0x3F));
                value >>= 6;
            }

            result[0] = (byte)(prefix | (int)value);
            return result;
        }

        throw new ArgumentOutOfRangeException(nameof(value));
    }

    private static byte[] BigEndian(long value)
    {
        var bytes = BitConverter.GetBytes(value);
        Array.Reverse(bytes);
        return bytes;
    }

    private static byte[] LittleEndian(int value)
    {
        var bytes = BitConverter.GetBytes(value);
        if (!BitConverter.IsLittleEndian)
        {
            Array.Reverse(bytes);
        }

        return bytes;
    }
}
