using System;
using System.IO;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Resolvers;
using MediaBrowser.Model.IO;

namespace Jellyfin.Plugin.Cue.Resolvers;

/// <summary>
/// Hides the audio file of a single-file cue album so the album does not also show one long track.
/// </summary>
public class CueImageFileIgnoreRule : IResolverIgnoreRule
{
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

        var directory = Path.GetDirectoryName(fileInfo.FullName);
        return directory is not null && CueDirectory.Match(directory) is not null;
    }
}
