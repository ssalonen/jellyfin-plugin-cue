namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// The sample range one cue track occupies in the audio file.
/// </summary>
/// <param name="Number">The track number.</param>
/// <param name="StartSample">The first sample of the track.</param>
/// <param name="EndSample">The sample after the last sample of the track.</param>
public readonly record struct CueTrackBoundary(int Number, long StartSample, long EndSample)
{
    /// <summary>
    /// Gets the length of the track in samples.
    /// </summary>
    public long SampleCount => EndSample - StartSample;
}
