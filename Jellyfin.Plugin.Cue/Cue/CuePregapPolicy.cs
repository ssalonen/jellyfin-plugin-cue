namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// Where the audio between <c>INDEX 00</c> and <c>INDEX 01</c> ends up.
/// </summary>
public enum CuePregapPolicy
{
    /// <summary>
    /// The pregap stays at the tail of the track in front of it.
    /// </summary>
    AppendToPrevious = 0,

    /// <summary>
    /// The pregap goes to the head of the track it belongs to.
    /// </summary>
    PrependToNext = 1,

    /// <summary>
    /// The pregap is played by neither track.
    /// </summary>
    Discard = 2
}
