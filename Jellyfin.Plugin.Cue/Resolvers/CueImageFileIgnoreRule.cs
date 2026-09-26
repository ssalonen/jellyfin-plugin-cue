using System;
using System.IO;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Resolvers;
using MediaBrowser.Model.IO;

namespace Jellyfin.Plugin.Cue.Resolvers;

/// <summary>
/// Hides the audio file of a single-file cue album, only where <see cref="CueReconciler"/> will create the tracks
/// that replace it: a direct child of a <see cref="MusicAlbum"/> folder whose sheet resolved to boundaries.
/// </summary>
public class CueImageFileIgnoreRule : IResolverIgnoreRule
{
    private readonly CueSheetStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueImageFileIgnoreRule"/> class.
    /// </summary>
    /// <param name="store">The cue sheet store the reconciler reads from.</param>
    public CueImageFileIgnoreRule(CueSheetStore store)
    {
        _store = store;
    }

    /// <inheritdoc />
    public bool ShouldIgnore(FileSystemMetadata fileInfo, BaseItem? parent)
    {
        ArgumentNullException.ThrowIfNull(fileInfo);

        if (fileInfo.IsDirectory || !Plugin.CurrentConfiguration.Enabled || !Plugin.CurrentConfiguration.HideImageFile)
        {
            return false;
        }

        if (!string.Equals(Path.GetExtension(fileInfo.FullName), CueDirectory.AudioExtension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (parent is not MusicAlbum album || string.IsNullOrEmpty(album.Path))
        {
            return false;
        }

        var directory = Path.GetDirectoryName(fileInfo.FullName);
        if (directory is null || !string.Equals(directory, album.Path, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var result = _store.Read(album.Path);
        return result.Status == CueAlbumStatus.Ready
            && string.Equals(result.Image!.AudioPath, fileInfo.FullName, StringComparison.OrdinalIgnoreCase);
    }
}
