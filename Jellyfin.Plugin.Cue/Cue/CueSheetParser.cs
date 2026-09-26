using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// Reads the text of a cue sheet.
/// </summary>
public static partial class CueSheetParser
{
    private static readonly char[] _lineSeparators = ['\n', '\r'];

    private static readonly HashSet<string> _ignoredKeywords = new(StringComparer.Ordinal)
    {
        "CDTEXTFILE", "FLAGS", "PREGAP", "POSTGAP", "POSTGAB", "TRACK_ISRC"
    };

    /// <summary>
    /// Parses the text of a cue sheet.
    /// </summary>
    /// <param name="text">The whole cue sheet.</param>
    /// <returns>The parsed sheet, or the reason it was rejected.</returns>
    public static CueParseResult Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var warnings = new List<string>();
        var sheet = new CueSheet();
        CueSheetTrack? track = null;
        var fileCount = 0;
        var hasIndex01 = false;

        foreach (var raw in text.Split(_lineSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var line = raw.TrimStart('﻿').Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var space = line.IndexOfAny([' ', '\t']);
            var keyword = (space < 0 ? line : line[..space]).ToUpperInvariant();
            var rest = space < 0 ? string.Empty : line[(space + 1)..].Trim();

            if (_ignoredKeywords.Contains(keyword))
            {
                continue;
            }

            switch (keyword)
            {
                case "REM":
                    ReadRemark(rest, track, sheet);
                    break;

                case "FILE":
                    fileCount++;
                    if (fileCount == 1)
                    {
                        var operands = Operands(rest);
                        sheet.FileName = operands.First;
                        sheet.FileType = operands.Second?.ToUpperInvariant();
                    }

                    break;

                case "TRACK":
                {
                    var operands = Operands(rest);
                    if (operands.First is null
                        || !int.TryParse(operands.First, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                    {
                        return CueParseResult.Fail(FormattableString.Invariant($"TRACK without a number: {line}"), warnings);
                    }

                    track = new CueSheetTrack
                    {
                        Number = number,
                        Type = operands.Second?.ToUpperInvariant() ?? "AUDIO"
                    };
                    hasIndex01 = false;
                    sheet.Tracks.Add(track);
                    break;
                }

                case "INDEX":
                {
                    if (track is null)
                    {
                        warnings.Add(FormattableString.Invariant($"INDEX outside a TRACK: {line}"));
                        break;
                    }

                    var operands = Operands(rest);
                    if (operands.First is null
                        || !int.TryParse(operands.First, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                        || operands.Second is null)
                    {
                        return CueParseResult.Fail(FormattableString.Invariant($"Malformed INDEX: {line}"), warnings);
                    }

                    if (!TryParseTimecode(operands.Second, out var frames))
                    {
                        return CueParseResult.Fail(FormattableString.Invariant($"Malformed INDEX timecode: {line}"), warnings);
                    }

                    if (index == 0)
                    {
                        track.PregapFrames = frames;
                    }
                    else if (index == 1)
                    {
                        track.StartFrames = frames;
                        hasIndex01 = true;
                    }
                    else if (!hasIndex01 && track.StartFrames is null)
                    {
                        track.StartFrames = frames;
                    }

                    break;
                }

                case "TITLE":
                    SetText(rest, v => track!.Title = v, v => sheet.Title = v, track);
                    break;

                case "PERFORMER":
                    SetText(rest, v => track!.Performer = v, v => sheet.Performer = v, track);
                    break;

                case "SONGWRITER":
                    SetText(rest, v => track!.SongWriter = v, v => sheet.SongWriter = v, track);
                    break;

                case "ISRC":
                    if (track is not null)
                    {
                        track.Isrc = Unquote(rest);
                    }

                    break;

                case "CATALOG":
                    sheet.Catalog = Unquote(rest);
                    break;

                default:
                    warnings.Add(FormattableString.Invariant($"Unknown directive: {line}"));
                    break;
            }
        }

        return Validate(sheet, fileCount, warnings);
    }

    /// <summary>
    /// Converts a <c>mm:ss:ff</c> timecode to CD frames.
    /// </summary>
    /// <param name="value">The timecode.</param>
    /// <param name="frames">The position in CD frames.</param>
    /// <returns>True when the timecode was well formed.</returns>
    public static bool TryParseTimecode(string value, out int frames)
    {
        frames = 0;
        if (value is null)
        {
            return false;
        }

        var match = TimecodePattern().Match(value);
        if (!match.Success)
        {
            return false;
        }

        var minutes = int.Parse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
        var seconds = int.Parse(match.Groups[2].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
        var cdFrames = int.Parse(match.Groups[3].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
        if (seconds > 59 || cdFrames > 74)
        {
            return false;
        }

        frames = (((minutes * 60) + seconds) * 75) + cdFrames;
        return true;
    }

    [GeneratedRegex(@"^(\d{1,3}):(\d{2}):(\d{2})$")]
    private static partial Regex TimecodePattern();

    [GeneratedRegex(@"^(?:""([^""]*)""|(\S+))(?:[ \t]+(?:""([^""]*)""|(\S+)))?[ \t]*$")]
    private static partial Regex OperandPattern();

    private static CueParseResult Validate(CueSheet sheet, int fileCount, List<string> warnings)
    {
        if (fileCount == 0)
        {
            return CueParseResult.Fail("The sheet has no FILE directive.", warnings);
        }

        if (fileCount > 1)
        {
            return CueParseResult.Fail(
                FormattableString.Invariant($"The sheet spans {fileCount} FILE directives; only single-file images are supported."),
                warnings);
        }

        if (string.Equals(sheet.FileType, "BINARY", StringComparison.Ordinal)
            || string.Equals(sheet.FileType, "MOTOROLA", StringComparison.Ordinal))
        {
            return CueParseResult.Fail("The only FILE of the sheet is a data track.", warnings);
        }

        if (sheet.Tracks.Count == 0)
        {
            return CueParseResult.Fail("The sheet has no TRACK.", warnings);
        }

        var previousNumber = 0;
        var previousStart = -1;
        var audioTracks = 0;

        foreach (var track in sheet.Tracks)
        {
            track.StartFrames ??= track.PregapFrames;

            if (!track.IsAudio)
            {
                warnings.Add(FormattableString.Invariant($"Track {track.Number} is {track.Type} and was skipped."));
                continue;
            }

            if (track.StartFrames is null)
            {
                return CueParseResult.Fail(FormattableString.Invariant($"Track {track.Number} has no INDEX."), warnings);
            }

            if (track.Number <= previousNumber)
            {
                return CueParseResult.Fail(
                    FormattableString.Invariant($"Track numbers are not increasing at track {track.Number}."),
                    warnings);
            }

            if (track.StartFrames.Value < previousStart)
            {
                return CueParseResult.Fail(
                    FormattableString.Invariant($"Track {track.Number} starts before the track in front of it."),
                    warnings);
            }

            previousNumber = track.Number;
            previousStart = track.StartFrames.Value;
            audioTracks++;
        }

        return audioTracks == 0
            ? CueParseResult.Fail("The sheet has no audio track.", warnings)
            : CueParseResult.Ok(sheet, warnings);
    }

    private static void ReadRemark(string rest, CueSheetTrack? track, CueSheet sheet)
    {
        if (rest.Length == 0)
        {
            return;
        }

        var space = rest.IndexOfAny([' ', '\t']);
        if (space < 0)
        {
            return;
        }

        var name = rest[..space].ToUpperInvariant();
        var value = Unquote(rest[(space + 1)..].Trim());
        if (value.Length == 0)
        {
            return;
        }

        var target = track is null ? sheet.Remarks : track.Remarks;
        target[name] = value;
    }

    private static void SetText(string rest, Action<string> onTrack, Action<string> onDisc, CueSheetTrack? track)
    {
        var value = Unquote(rest);
        if (value.Length == 0)
        {
            return;
        }

        if (track is null)
        {
            onDisc(value);
        }
        else
        {
            onTrack(value);
        }
    }

    private static (string? First, string? Second) Operands(string rest)
    {
        if (rest.Length == 0)
        {
            return (null, null);
        }

        var match = OperandPattern().Match(rest);
        if (!match.Success)
        {
            return (Unquote(rest), null);
        }

        var first = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        var second = match.Groups[3].Success
            ? match.Groups[3].Value
            : match.Groups[4].Success ? match.Groups[4].Value : null;
        return (first, second);
    }

    private static string Unquote(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            return trimmed[1..^1].Trim();
        }

        return trimmed;
    }
}
