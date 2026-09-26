namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// What looking at one folder found.
/// </summary>
/// <param name="Cue">The cue sheet, when the folder holds exactly one cue and one audio file.</param>
/// <param name="Audio">The audio file, when the folder holds exactly one cue and one audio file.</param>
/// <param name="Unreadable">Whether the folder could not be listed at all.</param>
public readonly record struct CueDirectoryScan(string? Cue, string? Audio, bool Unreadable)
{
    /// <summary>
    /// Gets a value indicating whether the folder holds a single-file album.
    /// </summary>
    public bool IsAlbum => Cue is not null && Audio is not null;
}
