using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// The outcome of parsing a cue sheet.
/// </summary>
public sealed class CueParseResult
{
    private CueParseResult(CueSheet? sheet, string? error, IReadOnlyList<string> warnings)
    {
        Sheet = sheet;
        Error = error;
        Warnings = warnings;
    }

    /// <summary>
    /// Gets the parsed sheet, or null when the sheet was rejected.
    /// </summary>
    public CueSheet? Sheet { get; }

    /// <summary>
    /// Gets the reason the sheet was rejected, or null.
    /// </summary>
    public string? Error { get; }

    /// <summary>
    /// Gets the lines and directives that were skipped.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// Gets a value indicating whether the sheet was accepted.
    /// </summary>
    [MemberNotNullWhen(true, nameof(Sheet))]
    public bool Success => Sheet is not null;

    /// <summary>
    /// Builds an accepted result.
    /// </summary>
    /// <param name="sheet">The parsed sheet.</param>
    /// <param name="warnings">The warnings collected while parsing.</param>
    /// <returns>An accepted result.</returns>
    public static CueParseResult Ok(CueSheet sheet, IReadOnlyList<string> warnings) => new(sheet, null, warnings);

    /// <summary>
    /// Builds a rejected result.
    /// </summary>
    /// <param name="error">The reason the sheet was rejected.</param>
    /// <param name="warnings">The warnings collected while parsing.</param>
    /// <returns>A rejected result.</returns>
    public static CueParseResult Fail(string error, IReadOnlyList<string> warnings) => new(null, error, warnings);
}
