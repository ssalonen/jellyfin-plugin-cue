using System;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Plugin.Cue.Cue;

namespace Jellyfin.Plugin.Cue.Mp3;

/// <summary>Scans MPEG-1 Layer III frames once, retaining only the album cuts after resolution.</summary>
internal sealed class Mp3Index
{
    private const int Samples = 1152;
    private readonly List<(long Offset, bool Independent)> _frames = [];
    private bool _canCopy = true;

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
        var firstBitrate = 0;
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
            var side = (frame[1] & 1) == 0 ? 6 : 4;
            if (index._frames.Count == 0)
            {
                firstBitrate = bitrate;
                var tag = frame[(channels == 1 ? 21 : 36)..length];
                if (tag.StartsWith("Xing"u8) || tag.StartsWith("Info"u8))
                {
                    // FFmpeg skips the information frame and honors LAME gapless metadata.
                    index._canCopy = false;
                    trim = Samples;
                    var flags = tag[7];
                    // Skip the optional frame count, byte count, seek table and quality.
                    var encoder = 8 + ((flags & 1) != 0 ? 4 : 0) + ((flags & 2) != 0 ? 4 : 0)
                        + ((flags & 4) != 0 ? 100 : 0) + ((flags & 8) != 0 ? 4 : 0);
                    if (tag.Length >= encoder + 24 && (tag[encoder..].StartsWith("LAME"u8) || tag[encoder..].StartsWith("Lav"u8)))
                    {
                        var gap = tag[(encoder + 21)..];
                        trim += (gap[0] << 4) + (gap[1] >> 4) + ((gap[1] & 15) << 8) + gap[2];
                    }
                }
            }

            index._canCopy &= bitrate == firstBitrate;
            index._frames.Add((offset, frame[side] == 0 && frame[side + 1] < 128));
            offset += length;
        }

        index.Total = ((long)index._frames.Count * Samples) - trim;
        index._frames.Add((offset, true));
        return index.Total > Samples ? index : null;
    }

    internal Dictionary<long, long>? CopyOffsets(IReadOnlyList<CueTrackBoundary> tracks)
    {
        if (!_canCopy)
        {
            return null;
        }

        var offsets = new Dictionary<long, long>();
        foreach (var track in tracks)
        {
            var start = _frames[(int)((track.StartSample + 576) / Samples)];
            var end = _frames[(int)((track.EndSample + 576) / Samples)];
            if (!start.Independent || !end.Independent || end.Offset <= start.Offset)
            {
                return null;
            }

            offsets[track.StartSample] = start.Offset;
            offsets[track.EndSample] = end.Offset;
        }

        return offsets;
    }
}
