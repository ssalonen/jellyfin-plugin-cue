using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// A parsed cue sheet.
/// </summary>
public sealed class CueSheet
{
    /// <summary>
    /// Gets or sets the disc title.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the disc performer.
    /// </summary>
    public string? Performer { get; set; }

    /// <summary>
    /// Gets or sets the disc songwriter.
    /// </summary>
    public string? SongWriter { get; set; }

    /// <summary>
    /// Gets or sets the media catalog number.
    /// </summary>
    public string? Catalog { get; set; }

    /// <summary>
    /// Gets or sets the operand of the single <c>FILE</c> directive.
    /// </summary>
    public string? FileName { get; set; }

    /// <summary>
    /// Gets or sets the type of the single <c>FILE</c> directive, uppercased.
    /// </summary>
    public string? FileType { get; set; }

    /// <summary>
    /// Gets the disc-level <c>REM</c> entries, keyed by their uppercased name.
    /// </summary>
    public Dictionary<string, string> Remarks { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the tracks in the order they were written.
    /// </summary>
    public Collection<CueSheetTrack> Tracks { get; } = [];

    /// <summary>
    /// Gets the release year taken from <c>REM DATE</c>, if it holds one.
    /// </summary>
    public int? Year
    {
        get
        {
            if (!Remarks.TryGetValue("DATE", out var date) || date.Length < 4)
            {
                return null;
            }

            return int.TryParse(date.AsSpan(0, 4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var year)
                && year is > 1000 and < 3000
                    ? year
                    : null;
        }
    }

    /// <summary>
    /// Gets the disc number taken from <c>REM DISCNUMBER</c>, if it holds one.
    /// </summary>
    public int? DiscNumber =>
        Remarks.TryGetValue("DISCNUMBER", out var value)
        && int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var disc)
        && disc > 0
            ? disc
            : null;

    /// <summary>
    /// Gets the genre taken from <c>REM GENRE</c>.
    /// </summary>
    public string? Genre => Remarks.TryGetValue("GENRE", out var value) ? value : null;
}
