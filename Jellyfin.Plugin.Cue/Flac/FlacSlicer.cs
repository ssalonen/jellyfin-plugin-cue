using System;
using System.IO;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// Cuts a sample range out of a FLAC file without decoding it.
/// </summary>
public static class FlacSlicer
{
    /// <summary>
    /// The length of the header a slice is prefixed with.
    /// </summary>
    public const int HeaderLength = 4 + 4 + FlacStreamInfo.BlockLength;

    /// <summary>
    /// Works out which whole frames cover a sample range.
    /// </summary>
    /// <param name="stream">A readable, seekable stream over the file.</param>
    /// <param name="index">The frame index of the file.</param>
    /// <param name="totalSamples">The total sample count of the file.</param>
    /// <param name="startSample">The first sample of the track.</param>
    /// <param name="endSample">The sample after the last sample of the track.</param>
    /// <param name="mode">How boundaries inside a frame are rounded.</param>
    /// <returns>The byte range to copy and the samples it carries.</returns>
    public static FlacSlicePlan Plan(
        Stream stream,
        FlacFrameIndex index,
        long totalSamples,
        long startSample,
        long endSample,
        FlacSliceMode mode)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentOutOfRangeException.ThrowIfNegative(startSample);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(endSample, startSample);

        var startFrame = mode == FlacSliceMode.Exclusive && startSample > 0
            ? index.FrameAtOrAfter(stream, startSample) ?? index.FrameContaining(stream, startSample)
            : index.FrameContaining(stream, startSample);

        long endOffset;
        long endSampleActual;

        if (endSample >= totalSamples)
        {
            endOffset = index.AudioEnd;
            endSampleActual = totalSamples;
        }
        else if (mode == FlacSliceMode.Exclusive)
        {
            var endFrame = index.FrameContaining(stream, endSample);
            endOffset = endFrame.Offset;
            endSampleActual = endFrame.StartSample;
        }
        else
        {
            var endFrame = index.FrameAtOrAfter(stream, endSample);
            endOffset = endFrame?.Offset ?? index.AudioEnd;
            endSampleActual = endFrame?.StartSample ?? totalSamples;
        }

        if (endOffset <= startFrame.Offset || endSampleActual <= startFrame.StartSample)
        {
            endOffset = index.AudioEnd;
            endSampleActual = totalSamples;
        }

        return new FlacSlicePlan(startFrame.Offset, endOffset, startFrame.StartSample, endSampleActual - startFrame.StartSample);
    }

    /// <summary>
    /// Builds the <c>fLaC</c> magic and STREAMINFO block a slice is prefixed with.
    /// </summary>
    /// <param name="streamInfo">The STREAMINFO block of the whole file.</param>
    /// <param name="sampleCount">The sample count of the slice.</param>
    /// <returns>The header bytes.</returns>
    public static byte[] BuildHeader(FlacStreamInfo streamInfo, long sampleCount)
    {
        ArgumentNullException.ThrowIfNull(streamInfo);

        var body = streamInfo.WithTotalSamples(sampleCount);
        var header = new byte[HeaderLength];
        header[0] = (byte)'f';
        header[1] = (byte)'L';
        header[2] = (byte)'a';
        header[3] = (byte)'C';
        header[4] = 0x80;
        header[5] = 0x00;
        header[6] = 0x00;
        header[7] = FlacStreamInfo.BlockLength;
        body.CopyTo(header, 8);
        return header;
    }
}
