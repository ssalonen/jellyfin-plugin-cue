using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Plugin.Cue.Cue;
using Jellyfin.Plugin.Cue.Flac;

namespace Jellyfin.Plugin.Cue.Mp3;

/// <summary>Scans MPEG-1 Layer III frames once, retaining only the album cuts after resolution.</summary>
internal sealed class Mp3Index
{
    private const int Samples = 1152;
    private const int DecoderDelay = 529;
    private readonly List<(long Offset, int HeaderSize)> _frames = [];
    private int _leading;
    private int _rateIndex;

    private Mp3Index()
    {
    }

    internal int Rate { get; private set; }

    internal int Channels { get; private set; }

    internal long Total { get; private set; }

    internal static Mp3Index? Read(Stream source)
    {
        var index = new Mp3Index();
        Span<byte> frame = stackalloc byte[1441];
        ReadOnlySpan<int> rates = [44100, 48000, 32000];
        ReadOnlySpan<int> bitrates = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0];
        long trim = 0;
        long offset = 0;
        while (offset < source.Length)
        {
            if (source.Length - offset < 10)
            {
                return null;
            }

            source.ReadExactly(frame[..10]);
            if (offset == 0 && frame[..3].SequenceEqual("ID3"u8))
            {
                if ((frame[6] | frame[7] | frame[8] | frame[9]) >= 128)
                {
                    return null;
                }

                offset = 10 + (frame[6] << 21) + (frame[7] << 14) + (frame[8] << 7) + frame[9];
                source.Position = offset;
                continue;
            }

            if (source.Length - offset == 128 && frame[..3].SequenceEqual("TAG"u8))
            {
                break;
            }

            var rate = (frame[2] >> 2) & 3;
            var bitrate = bitrates[frame[2] >> 4];
            if (frame[0] != 255 || (frame[1] & 254) != 250 || rate == 3 || bitrate == 0)
            {
                return null;
            }

            var channels = (frame[3] >> 6) == 3 ? 1 : 2;
            if (index.Rate != 0 && (index.Rate != rates[rate] || index.Channels != channels))
            {
                return null;
            }

            index.Rate = rates[rate];
            index.Channels = channels;
            var length = (144000 * bitrate / index.Rate) + ((frame[2] >> 1) & 1);
            if (offset + length > source.Length)
            {
                return null;
            }

            source.ReadExactly(frame[10..length]);
            var side = channels == 1 ? 21 : 36;
            index._rateIndex = rate;
            if (index._frames.Count == 0)
            {
                var tag = frame[side..length];
                if (tag.StartsWith("Xing"u8) || tag.StartsWith("Info"u8))
                {
                    // FFmpeg skips the information frame and honors LAME gapless metadata.
                    var flags = tag[7];
                    // Skip the optional frame count, byte count, seek table and quality.
                    var encoder = 8 + ((flags & 1) != 0 ? 4 : 0) + ((flags & 2) != 0 ? 4 : 0)
                        + ((flags & 4) != 0 ? 100 : 0) + ((flags & 8) != 0 ? 4 : 0);
                    if (tag.Length >= encoder + 24 && (tag[encoder..].StartsWith("LAME"u8) || tag[encoder..].StartsWith("Lav"u8)))
                    {
                        var gap = tag[(encoder + 21)..];
                        var delay = (gap[0] << 4) + (gap[1] >> 4);
                        var padding = ((gap[1] & 15) << 8) + gap[2];
                        index._leading = delay + DecoderDelay;
                        trim = delay + Math.Max(DecoderDelay, padding);
                    }

                    offset += length;
                    continue;
                }
            }

            index._frames.Add((offset, side + ((frame[1] & 1) == 0 ? 2 : 0)));
            offset += length;
        }

        index.Total = ((long)index._frames.Count * Samples) - trim;
        index._frames.Add((offset, 0));
        return index.Total > Samples ? index : null;
    }

    internal Dictionary<long, Mp3Slice> Plan(Stream source, IReadOnlyList<CueTrackBoundary> tracks)
    {
        var slices = new Dictionary<long, Mp3Slice>();
        foreach (var track in tracks)
        {
            var start = track.StartSample + _leading;
            var end = track.EndSample + _leading;

            // One original frame warms up the synthesis filter. A preceding silent
            // frame carries the reservoir so even a low bitrate cut can start independently.
            var first = Math.Max(0, (int)(start / Samples) - 1);
            var last = (int)((end + Samples - 1) / Samples);
            var delay = (int)(start - ((long)first * Samples)) + Samples - DecoderDelay;
            var padding = (int)(((long)last * Samples) - end) + DecoderDelay;
            var range = new FlacSlicePlan(_frames[first].Offset, _frames[last].Offset, track.StartSample, track.SampleCount);
            var header = BuildPrefix(source, first, last, delay, padding);
            slices.Add(track.StartSample, new Mp3Slice(header, range));
        }

        return slices;
    }

    private byte[] BuildPrefix(Stream source, int first, int last, int delay, int padding)
    {
        // Two legal 320 kb/s frames provide space for Xing metadata and up to
        // 511 bytes of Layer III main data at every MPEG-1 sample rate.
        var size = 144000 * 320 / Rate;
        var prefix = new byte[size * 2];
        prefix[0] = 0xff;
        prefix[1] = 0xfb;
        prefix[2] = (byte)(0xe0 | (_rateIndex << 2));
        // Match mode, copyright, original and emphasis bits. Demuxers can skip
        // the reservoir frame as junk if these differ at synchronization.
        source.Position = _frames[first].Offset + 3;
        source.ReadExactly(prefix.AsSpan(3, 1));
        prefix.AsSpan(0, 4).CopyTo(prefix.AsSpan(size));

        var pending = prefix.AsSpan(prefix.Length - 511);
        for (var i = first - 1; i >= 0 && !pending.IsEmpty; i--)
        {
            var end = _frames[i + 1].Offset;
            var take = (int)Math.Min(pending.Length, end - _frames[i].Offset - _frames[i].HeaderSize);
            source.Position = end - take;
            source.ReadExactly(pending[^take..]);
            pending = pending[..^take];
        }

        var tag = prefix.AsSpan(Channels == 1 ? 21 : 36);
        "Xing"u8.CopyTo(tag);
        var count = last - first + 1;
        var bytes = prefix.Length + _frames[last].Offset - _frames[first].Offset;
        tag[7] = 15;
        BinaryPrimitives.WriteInt32BigEndian(tag[8..], count);
        BinaryPrimitives.WriteUInt32BigEndian(tag[12..], (uint)Math.Min(bytes, uint.MaxValue));
        for (var i = 1; i < 100; i++)
        {
            var frame = (int)((long)i * count / 100);
            var position = frame == 0 ? size : prefix.Length + _frames[first + frame - 1].Offset - _frames[first].Offset;
            tag[16 + i] = (byte)(position * 256 / bytes);
        }

        // LAME-style gapless fields: two 12-bit values, excluding decoder delay.
        var encoder = tag[120..];
        "LAME"u8.CopyTo(encoder);
        encoder[21] = (byte)(delay >> 4);
        encoder[22] = (byte)(((delay & 15) << 4) | (padding >> 8));
        encoder[23] = (byte)padding;
        return prefix;
    }
}
