using System;
using System.Collections.Generic;
using System.Globalization;
using Jellyfin.Plugin.Cue.Cue;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// Builds the library items of a single-file album.
/// </summary>
public static class CueItemFactory
{
    /// <summary>
    /// Builds the track item of one cue boundary.
    /// </summary>
    /// <param name="image">The resolved album.</param>
    /// <param name="boundary">The sample range of the track.</param>
    /// <param name="album">The album the track belongs to.</param>
    /// <returns>A track item that carries no path.</returns>
    public static Audio Build(CueAlbumImage image, CueTrackBoundary boundary, MusicAlbum? album)
    {
        ArgumentNullException.ThrowIfNull(image);

        var written = image.Track(boundary.Number);
        var performer = written?.Performer ?? image.Sheet.Performer;
        var albumArtist = image.Sheet.Performer ?? performer;

        var id = CueTrackIds.TrackId(image.AudioPath, boundary.Number);

        var audio = new Audio
        {
            Id = id,
            PresentationUniqueKey = id.ToString("N", CultureInfo.InvariantCulture),
            Path = string.Empty,
            IsVirtualItem = false,
            Name = written?.Title ?? string.Create(CultureInfo.InvariantCulture, $"Track {boundary.Number:00}"),
            IndexNumber = boundary.Number,
            ParentIndexNumber = image.Sheet.DiscNumber,
            RunTimeTicks = image.SamplesToTicks(boundary.SampleCount),
            Container = "flac",
            Album = image.Sheet.Title ?? album?.Name,
            ProductionYear = image.Sheet.Year,
            Artists = performer is null ? [] : [performer],
            AlbumArtists = albumArtist is null ? [] : [albumArtist],
            Genres = image.Sheet.Genre is null ? [] : [image.Sheet.Genre]
        };

        if (album is not null)
        {
            audio.ParentId = album.Id;
        }

        foreach (var pair in ProviderIds(image, boundary))
        {
            audio.ProviderIds[pair.Key] = pair.Value;
        }

        return audio;
    }

    /// <summary>
    /// Builds the provider ids that mark an item as owned by the plugin.
    /// </summary>
    /// <param name="image">The resolved album.</param>
    /// <param name="boundary">The sample range of the track.</param>
    /// <returns>The provider ids.</returns>
    public static IReadOnlyDictionary<string, string> ProviderIds(CueAlbumImage image, CueTrackBoundary boundary)
    {
        ArgumentNullException.ThrowIfNull(image);

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CueTrackIds.SourceKey] = image.AudioPath,
            [CueTrackIds.TrackKey] = boundary.Number.ToString(CultureInfo.InvariantCulture),
            [CueTrackIds.StartKey] = boundary.StartSample.ToString(CultureInfo.InvariantCulture),
            [CueTrackIds.EndKey] = boundary.EndSample.ToString(CultureInfo.InvariantCulture),
            [CueTrackIds.HashKey] = image.CueHash
        };
    }

    /// <summary>
    /// Builds the synthetic audio stream of a cue track.
    /// </summary>
    /// <param name="image">The resolved album.</param>
    /// <returns>One audio stream describing the audio file.</returns>
    public static MediaStream BuildStream(CueAlbumImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var info = image.Metadata.StreamInfo;
        return new MediaStream
        {
            Type = MediaStreamType.Audio,
            Index = 0,
            IsDefault = true,
            Codec = "flac",
            SampleRate = info.SampleRate,
            BitDepth = info.BitsPerSample,
            Channels = info.Channels
        };
    }
}
