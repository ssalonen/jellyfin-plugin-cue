using System;
using System.Collections.Generic;
using System.IO;

namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// Decides whether a folder holds a single-file cue album.
/// </summary>
public static class CueDirectory
{
    /// <summary>
    /// The audio container the plugin can cut without decoding.
    /// </summary>
    public const string AudioExtension = ".flac";

    /// <summary>
    /// The extension of a sidecar cue sheet.
    /// </summary>
    public const string CueExtension = ".cue";

    internal static bool IsAudio(string? extension) =>
        string.Equals(extension, AudioExtension, StringComparison.OrdinalIgnoreCase)
        || string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Finds the cue sheet and the audio file of a single-file album.
    /// </summary>
    /// <param name="files">The names of the files in one folder.</param>
    /// <returns>The cue sheet and the audio file, or null when the folder is not a single-file album.</returns>
    public static (string Cue, string Audio)? Match(IEnumerable<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        string? cue = null;
        string? audio = null;
        var cueCount = 0;
        var audioCount = 0;

        foreach (var file in files)
        {
            var extension = Path.GetExtension(file);
            if (string.Equals(extension, CueExtension, StringComparison.OrdinalIgnoreCase))
            {
                cue = file;
                cueCount++;
            }
            else if (IsAudio(extension))
            {
                audio = file;
                audioCount++;
            }
        }

        return cueCount == 1 && audioCount == 1 && cue is not null && audio is not null ? (cue, audio) : null;
    }

    /// <summary>
    /// Finds the cue sheet and the audio file of a single-file album on disk.
    /// </summary>
    /// <param name="directory">The folder to look in.</param>
    /// <returns>What the folder holds, and whether it could be listed at all.</returns>
    public static CueDirectoryScan Scan(string directory)
    {
        if (string.IsNullOrEmpty(directory))
        {
            return default;
        }

        try
        {
            var match = Match(Directory.EnumerateFiles(directory));
            return match is null ? default : new CueDirectoryScan(match.Value.Cue, match.Value.Audio, false);
        }
        catch (DirectoryNotFoundException)
        {
            return default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new CueDirectoryScan(null, null, true);
        }
    }
}
