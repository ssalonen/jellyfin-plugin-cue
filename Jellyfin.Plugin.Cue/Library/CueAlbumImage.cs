using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Cue.Cue;
using Jellyfin.Plugin.Cue.Flac;
using Jellyfin.Plugin.Cue.Mp3;

namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// A single-file album: one cue sheet bound to one audio file, resolved to sample ranges.
/// </summary>
public sealed class CueAlbumImage
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CueAlbumImage"/> class.
    /// </summary>
    /// <param name="cuePath">The cue sheet, or the audio file when the sheet was embedded.</param>
    /// <param name="audioPath">The audio file.</param>
    /// <param name="sheet">The parsed sheet.</param>
    /// <param name="metadata">The metadata of the audio file.</param>
    /// <param name="boundaries">The sample range of every audio track.</param>
    /// <param name="cueHash">A hash of the bytes the sheet was parsed from.</param>
    /// <param name="warnings">The warnings collected while parsing.</param>
    public CueAlbumImage(
        string cuePath,
        string audioPath,
        CueSheet sheet,
        FlacMetadata? metadata,
        IReadOnlyList<CueTrackBoundary> boundaries,
        string cueHash,
        IReadOnlyList<string> warnings)
    {
        CuePath = cuePath;
        AudioPath = audioPath;
        Sheet = sheet;
        Metadata = metadata;
        SampleRate = metadata?.StreamInfo.SampleRate ?? 0;
        Channels = metadata?.StreamInfo.Channels ?? 0;
        Boundaries = boundaries;
        CueHash = cueHash;
        Warnings = warnings;
    }

    /// <summary>
    /// Gets the cue sheet path, or the audio file when the sheet was embedded.
    /// </summary>
    public string CuePath { get; }

    /// <summary>
    /// Gets the audio file.
    /// </summary>
    public string AudioPath { get; }

    /// <summary>
    /// Gets the parsed sheet.
    /// </summary>
    public CueSheet Sheet { get; }

    /// <summary>
    /// Gets the metadata of the audio file.
    /// </summary>
    public FlacMetadata? Metadata { get; }

    internal int SampleRate { get; init; }

    internal int Channels { get; init; }

    internal IReadOnlyDictionary<long, Mp3Slice>? Mp3Slices { get; init; }

    internal string Container => Mp3Slices is null ? "flac" : "mp3";

    /// <summary>
    /// Gets the sample range of every audio track.
    /// </summary>
    public IReadOnlyList<CueTrackBoundary> Boundaries { get; }

    /// <summary>
    /// Gets a hash of the bytes the sheet was parsed from.
    /// </summary>
    public string CueHash { get; }

    /// <summary>
    /// Gets the warnings collected while parsing.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// Gets the track written for a number, if the sheet has one.
    /// </summary>
    /// <param name="number">The track number.</param>
    /// <returns>The track, or null.</returns>
    public CueSheetTrack? Track(int number)
    {
        foreach (var track in Sheet.Tracks)
        {
            if (track.Number == number)
            {
                return track;
            }
        }

        return null;
    }

    /// <summary>
    /// Converts a sample count to ticks at the sample rate of the audio file.
    /// </summary>
    /// <param name="samples">The sample count.</param>
    /// <returns>The duration in ticks.</returns>
    public long SamplesToTicks(long samples) =>
        SampleRate <= 0 ? 0 : (long)(samples * (double)TimeSpan.TicksPerSecond / SampleRate);
}
