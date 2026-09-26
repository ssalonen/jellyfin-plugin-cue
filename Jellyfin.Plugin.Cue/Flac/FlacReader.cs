using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// Reads the metadata blocks of a FLAC file.
/// </summary>
public static class FlacReader
{
    private const int StreamInfoType = 0;
    private const int SeekTableType = 3;
    private const int VorbisCommentType = 4;
    private const int CueSheetType = 5;
    private const int SeekPointLength = 18;
    private const int MaxBlockLength = 16 * 1024 * 1024;

    /// <summary>
    /// Reads the metadata blocks of a FLAC file.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the start of the file.</param>
    /// <returns>The metadata, or null when the stream is not a FLAC file.</returns>
    public static FlacMetadata? Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var magic = new byte[4];
        if (!TryFill(stream, magic) || magic[0] != (byte)'f' || magic[1] != (byte)'L' || magic[2] != (byte)'a' || magic[3] != (byte)'C')
        {
            return null;
        }

        FlacStreamInfo? streamInfo = null;
        var seekPoints = new List<FlacSeekPoint>();
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        var cueSheetTracks = new List<FlacCueSheetTrack>();
        var offset = 4L;
        var header = new byte[4];

        while (true)
        {
            if (!TryFill(stream, header))
            {
                return null;
            }

            offset += 4;
            var last = (header[0] & 0x80) != 0;
            var type = header[0] & 0x7F;
            var length = (header[1] << 16) | (header[2] << 8) | header[3];
            if (length < 0 || length > MaxBlockLength)
            {
                return null;
            }

            var body = new byte[length];
            if (!TryFill(stream, body))
            {
                return null;
            }

            offset += length;

            switch (type)
            {
                case StreamInfoType when length == FlacStreamInfo.BlockLength:
                    streamInfo = new FlacStreamInfo(body);
                    break;

                case SeekTableType:
                    ReadSeekTable(body, seekPoints);
                    break;

                case VorbisCommentType:
                    ReadVorbisComment(body, tags);
                    break;

                case CueSheetType:
                    ReadCueSheet(body, cueSheetTracks);
                    break;

                default:
                    break;
            }

            if (last)
            {
                break;
            }
        }

        return streamInfo is null ? null : new FlacMetadata(streamInfo, offset, seekPoints, tags, cueSheetTracks);
    }

    private static bool TryFill(Stream stream, Span<byte> buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var got = stream.Read(buffer[read..]);
            if (got <= 0)
            {
                return false;
            }

            read += got;
        }

        return true;
    }

    private static void ReadSeekTable(ReadOnlySpan<byte> body, List<FlacSeekPoint> points)
    {
        for (var i = 0; i + SeekPointLength <= body.Length; i += SeekPointLength)
        {
            var sample = BinaryPrimitives.ReadInt64BigEndian(body.Slice(i, 8));
            if (sample < 0)
            {
                continue;
            }

            var byteOffset = BinaryPrimitives.ReadInt64BigEndian(body.Slice(i + 8, 8));
            var frameSamples = BinaryPrimitives.ReadUInt16BigEndian(body.Slice(i + 16, 2));
            points.Add(new FlacSeekPoint(sample, byteOffset, frameSamples));
        }

        points.Sort(static (a, b) => a.SampleNumber.CompareTo(b.SampleNumber));
    }

    private static void ReadVorbisComment(ReadOnlySpan<byte> body, Dictionary<string, string> tags)
    {
        var position = 0;
        if (!TryReadLength(body, ref position, out var vendorLength))
        {
            return;
        }

        position += vendorLength;
        if (position > body.Length || !TryReadLength(body, ref position, out var count))
        {
            return;
        }

        for (var i = 0; i < count; i++)
        {
            if (!TryReadLength(body, ref position, out var length) || position + length > body.Length)
            {
                return;
            }

            var entry = Encoding.UTF8.GetString(body.Slice(position, length));
            position += length;

            var separator = entry.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            tags[entry[..separator].ToUpperInvariant()] = entry[(separator + 1)..];
        }
    }

    private static bool TryReadLength(ReadOnlySpan<byte> body, ref int position, out int length)
    {
        length = 0;
        if (position + 4 > body.Length)
        {
            return false;
        }

        var value = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(position, 4));
        position += 4;
        if (value > int.MaxValue)
        {
            return false;
        }

        length = (int)value;
        return length >= 0 && position + length <= body.Length;
    }

    private static void ReadCueSheet(ReadOnlySpan<byte> body, List<FlacCueSheetTrack> tracks)
    {
        const int HeaderLength = 396;
        if (body.Length < HeaderLength)
        {
            return;
        }

        var count = body[HeaderLength - 1];
        var position = HeaderLength;
        for (var i = 0; i < count; i++)
        {
            if (position + 36 > body.Length)
            {
                return;
            }

            var offset = BinaryPrimitives.ReadInt64BigEndian(body.Slice(position, 8));
            var number = body[position + 8];
            var isAudio = (body[position + 21] & 0x80) == 0;
            var indexPoints = body[position + 35];
            position += 36 + (indexPoints * 12);
            if (offset >= 0)
            {
                tracks.Add(new FlacCueSheetTrack(number, offset, isAudio));
            }
        }
    }
}
