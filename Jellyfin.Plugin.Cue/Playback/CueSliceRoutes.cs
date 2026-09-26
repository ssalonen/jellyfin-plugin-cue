namespace Jellyfin.Plugin.Cue.Playback;

/// <summary>
/// The route the slice endpoint is served at.
/// </summary>
public static class CueSliceRoutes
{
    /// <summary>
    /// The controller route.
    /// </summary>
    public const string Base = "CueSlice";

    /// <summary>
    /// The action route.
    /// </summary>
    public const string Stream = "Stream";
}
