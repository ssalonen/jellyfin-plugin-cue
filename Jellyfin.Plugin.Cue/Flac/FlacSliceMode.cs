namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// How a cue boundary that falls inside a FLAC frame is rounded.
/// </summary>
public enum FlacSliceMode
{
    /// <summary>
    /// Whole frames that cover the whole track, so no audio of the track is lost.
    /// </summary>
    Inclusive = 0,

    /// <summary>
    /// Whole frames that stay inside the track, so no audio of the neighbours leaks in.
    /// </summary>
    Exclusive = 1
}
