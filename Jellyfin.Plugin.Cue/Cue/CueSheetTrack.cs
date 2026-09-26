using System.Collections.Generic;

namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// One <c>TRACK</c> block of a cue sheet, as written.
/// </summary>
public sealed class CueSheetTrack
{
    /// <summary>
    /// Gets or sets the track number.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets the track type, uppercased, for example <c>AUDIO</c>.
    /// </summary>
    public string Type { get; set; } = "AUDIO";

    /// <summary>
    /// Gets or sets the track title.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the track performer.
    /// </summary>
    public string? Performer { get; set; }

    /// <summary>
    /// Gets or sets the track songwriter.
    /// </summary>
    public string? SongWriter { get; set; }

    /// <summary>
    /// Gets or sets the track ISRC.
    /// </summary>
    public string? Isrc { get; set; }

    /// <summary>
    /// Gets or sets the <c>INDEX 00</c> position in CD frames.
    /// </summary>
    public int? PregapFrames { get; set; }

    /// <summary>
    /// Gets or sets the <c>INDEX 01</c> position in CD frames, falling back to the first index seen.
    /// </summary>
    public int? StartFrames { get; set; }

    /// <summary>
    /// Gets a value indicating whether the track holds audio.
    /// </summary>
    public bool IsAudio => string.Equals(Type, "AUDIO", System.StringComparison.Ordinal);

    /// <summary>
    /// Gets the track-level <c>REM</c> entries, keyed by their uppercased name.
    /// </summary>
    public Dictionary<string, string> Remarks { get; } = new(System.StringComparer.Ordinal);
}
