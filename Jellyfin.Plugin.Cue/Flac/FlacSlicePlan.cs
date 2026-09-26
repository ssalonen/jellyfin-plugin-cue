namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// The byte range of the file one track is served from.
/// </summary>
/// <param name="StartOffset">The offset of the first frame to copy.</param>
/// <param name="EndOffset">The offset just past the last frame to copy.</param>
/// <param name="StartSample">The first sample the slice actually carries.</param>
/// <param name="SampleCount">The sample count the slice actually carries.</param>
public readonly record struct FlacSlicePlan(long StartOffset, long EndOffset, long StartSample, long SampleCount)
{
    /// <summary>
    /// Gets the number of audio bytes the slice copies.
    /// </summary>
    public long ByteCount => EndOffset - StartOffset;
}
