namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// What reading a folder's cue album produced.
/// </summary>
public enum CueAlbumStatus
{
    /// <summary>
    /// The folder does not hold one cue sheet beside one audio file.
    /// </summary>
    NotAnAlbum,

    /// <summary>
    /// The folder or its files could not be read, so nothing is known about it.
    /// </summary>
    Unreadable,

    /// <summary>
    /// The folder holds a single-file album whose sheet yields no usable boundaries.
    /// </summary>
    Rejected,

    /// <summary>
    /// The folder holds a single-file album that resolved to sample ranges.
    /// </summary>
    Ready
}
