using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// The identifiers the plugin mints for its own items.
/// </summary>
public static class CueTrackIds
{
    /// <summary>
    /// The provider id holding the audio file a track is cut from.
    /// </summary>
    public const string SourceKey = "CueSource";

    /// <summary>
    /// The provider id holding the track number.
    /// </summary>
    public const string TrackKey = "CueTrack";

    /// <summary>
    /// The provider id holding the first sample of the track.
    /// </summary>
    public const string StartKey = "CueStart";

    /// <summary>
    /// The provider id holding the sample after the last sample of the track.
    /// </summary>
    public const string EndKey = "CueEnd";

    /// <summary>
    /// The provider id holding the hash of the sheet the track was built from.
    /// </summary>
    public const string HashKey = "CueHash";

    /// <summary>
    /// Derives the stable item id of a cue track.
    /// </summary>
    /// <param name="audioPath">The audio file the track is cut from.</param>
    /// <param name="trackNumber">The track number.</param>
    /// <returns>The item id.</returns>
    public static Guid TrackId(string audioPath, int trackNumber)
    {
        ArgumentException.ThrowIfNullOrEmpty(audioPath);

        var key = string.Create(CultureInfo.InvariantCulture, $"cuetrack:{audioPath}#{trackNumber}");
#pragma warning disable CA5351
        return new Guid(MD5.HashData(Encoding.UTF8.GetBytes(key)));
#pragma warning restore CA5351
    }

    /// <summary>
    /// Hashes the bytes a sheet was parsed from.
    /// </summary>
    /// <param name="bytes">The bytes of the sheet.</param>
    /// <returns>The hash, lowercase hex.</returns>
    public static string SheetHash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
