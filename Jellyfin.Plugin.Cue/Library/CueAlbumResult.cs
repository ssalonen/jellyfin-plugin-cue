namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// The outcome of reading one folder's cue album.
/// </summary>
/// <param name="Status">What reading the folder produced.</param>
/// <param name="Image">The resolved album, set only when the status is <see cref="CueAlbumStatus.Ready"/>.</param>
/// <param name="Error">Why the folder yielded no album.</param>
public readonly record struct CueAlbumResult(CueAlbumStatus Status, CueAlbumImage? Image, string? Error)
{
    /// <summary>
    /// Gets the result of a folder that holds no single-file album.
    /// </summary>
    public static CueAlbumResult NotAnAlbum => new(CueAlbumStatus.NotAnAlbum, null, null);

    /// <summary>
    /// Gets a value indicating whether the folder could not be read.
    /// </summary>
    public bool Unreadable => Status == CueAlbumStatus.Unreadable;

    /// <summary>
    /// Builds the result of a folder that could not be read.
    /// </summary>
    /// <param name="error">Why the folder could not be read.</param>
    /// <returns>The result.</returns>
    public static CueAlbumResult FromReadFailure(string? error) => new(CueAlbumStatus.Unreadable, null, error);

    /// <summary>
    /// Builds the result of a sheet that yielded no usable boundaries.
    /// </summary>
    /// <param name="error">Why the sheet was rejected.</param>
    /// <returns>The result.</returns>
    public static CueAlbumResult FromRejection(string? error) => new(CueAlbumStatus.Rejected, null, error);

    /// <summary>
    /// Builds the result of a folder that resolved to sample ranges.
    /// </summary>
    /// <param name="image">The resolved album.</param>
    /// <returns>The result.</returns>
    public static CueAlbumResult FromImage(CueAlbumImage image) => new(CueAlbumStatus.Ready, image, null);
}
