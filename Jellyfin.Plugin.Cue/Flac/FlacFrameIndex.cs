using System;
using System.Collections.Generic;
using System.IO;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// Maps sample positions to frame offsets in a FLAC file.
/// </summary>
public sealed class FlacFrameIndex
{
    private const int ScanWindow = 64 * 1024;
    private const int MaxFrameSpan = 8 * 1024 * 1024;

    private readonly FlacMetadata _metadata;
    private readonly long _audioEnd;
    private readonly List<FlacFramePosition> _known;

    /// <summary>
    /// Initializes a new instance of the <see cref="FlacFrameIndex"/> class.
    /// </summary>
    /// <param name="metadata">The metadata of the file.</param>
    /// <param name="fileLength">The length of the file in bytes.</param>
    public FlacFrameIndex(FlacMetadata metadata, long fileLength)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        _metadata = metadata;
        _audioEnd = fileLength;
        _known = [new FlacFramePosition(metadata.AudioOffset, 0, 0)];

        foreach (var point in metadata.SeekPoints)
        {
            var offset = metadata.AudioOffset + point.ByteOffset;
            if (point.SampleNumber > 0 && offset > metadata.AudioOffset && offset < fileLength)
            {
                _known.Add(new FlacFramePosition(offset, point.SampleNumber, point.FrameSamples));
            }
        }

        _known.Sort(static (a, b) => a.StartSample.CompareTo(b.StartSample));
    }

    /// <summary>
    /// Gets the byte offset just past the last frame.
    /// </summary>
    public long AudioEnd => _audioEnd;

    /// <summary>
    /// Finds the frame that holds a sample.
    /// </summary>
    /// <param name="stream">A readable, seekable stream over the file.</param>
    /// <param name="sample">The sample to locate.</param>
    /// <returns>The frame that holds the sample, or the last frame of the file.</returns>
    public FlacFramePosition FrameContaining(Stream stream, long sample)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var anchor = Anchor(sample);
        var current = anchor;

        while (current.EndSample <= sample || current.BlockSize == 0)
        {
            var next = NextFrame(stream, current);
            if (next is null)
            {
                break;
            }

            current = next.Value;
            Remember(current);
            if (current.StartSample > sample)
            {
                break;
            }
        }

        return current;
    }

    /// <summary>
    /// Finds the first frame that starts at or after a sample.
    /// </summary>
    /// <param name="stream">A readable, seekable stream over the file.</param>
    /// <param name="sample">The sample to reach.</param>
    /// <returns>The frame, or null when the file ends first.</returns>
    public FlacFramePosition? FrameAtOrAfter(Stream stream, long sample)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (sample <= 0)
        {
            return FrameContaining(stream, 0);
        }

        var frame = FrameContaining(stream, sample);
        if (frame.StartSample >= sample)
        {
            return frame;
        }

        var next = NextFrame(stream, frame);
        if (next is null)
        {
            return null;
        }

        Remember(next.Value);
        return next.Value;
    }

    private FlacFramePosition Anchor(long sample)
    {
        var best = _known[0];
        foreach (var candidate in _known)
        {
            if (candidate.StartSample <= sample && candidate.StartSample >= best.StartSample)
            {
                best = candidate;
            }
        }

        return best;
    }

    private void Remember(FlacFramePosition frame)
    {
        foreach (var known in _known)
        {
            if (known.Offset == frame.Offset)
            {
                return;
            }
        }

        _known.Add(frame);
    }

    private FlacFramePosition? NextFrame(Stream stream, FlacFramePosition current)
    {
        var searchFrom = current.Offset + (current.BlockSize == 0 ? 0 : 4);
        var expectedSample = current.BlockSize == 0 ? current.StartSample : current.EndSample;
        var expectedNumber = current.BlockSize == 0 ? 0 : (current.StartSample / Math.Max(current.BlockSize, 1)) + 1;

        var buffer = new byte[ScanWindow];
        var position = searchFrom;
        var limit = Math.Min(_audioEnd, searchFrom + MaxFrameSpan);

        while (position < limit)
        {
            stream.Seek(position, SeekOrigin.Begin);
            var read = ReadAtLeast(stream, buffer);
            if (read < 5)
            {
                return null;
            }

            var usable = Math.Max(position + read >= _audioEnd ? read : read - 32, 1);
            for (var i = 0; i + 5 <= read; i++)
            {
                if (buffer[i] != 0xFF || (buffer[i + 1] & 0xFE) != 0xF8)
                {
                    continue;
                }

                if (!FlacFrameHeader.TryParse(buffer.AsSpan(i, read - i), out var header))
                {
                    continue;
                }

                var startSample = header.VariableBlockSize ? header.CodedNumber : header.CodedNumber * header.BlockSize;
                var matches = current.BlockSize == 0
                    || (header.VariableBlockSize ? startSample == expectedSample : header.CodedNumber == expectedNumber);
                if (matches && i < usable)
                {
                    return new FlacFramePosition(position + i, startSample, header.BlockSize);
                }
            }

            position += usable;
        }

        return null;
    }

    private static int ReadAtLeast(Stream stream, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var got = stream.Read(buffer, read, buffer.Length - read);
            if (got <= 0)
            {
                break;
            }

            read += got;
        }

        return read;
    }
}
