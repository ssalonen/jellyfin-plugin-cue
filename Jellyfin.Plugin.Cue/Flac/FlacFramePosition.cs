namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// Where one frame sits in the file and in the stream of samples.
/// </summary>
/// <param name="Offset">The byte offset of the frame header.</param>
/// <param name="StartSample">The first sample of the frame.</param>
/// <param name="BlockSize">The sample count of the frame.</param>
public readonly record struct FlacFramePosition(long Offset, long StartSample, int BlockSize)
{
    /// <summary>
    /// Gets the sample after the last sample of the frame.
    /// </summary>
    public long EndSample => StartSample + BlockSize;
}
