namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// One entry of the SEEKTABLE metadata block.
/// </summary>
/// <param name="SampleNumber">The first sample of the target frame.</param>
/// <param name="ByteOffset">The offset of the target frame from the first frame header.</param>
/// <param name="FrameSamples">The sample count of the target frame.</param>
public readonly record struct FlacSeekPoint(long SampleNumber, long ByteOffset, int FrameSamples);
