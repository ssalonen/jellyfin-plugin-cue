using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Cue.Cue;

/// <summary>
/// Turns cue sheet index positions into sample ranges in the audio file.
/// </summary>
public static class CueTimeline
{
    /// <summary>
    /// Converts a CD frame position to a sample position.
    /// </summary>
    /// <param name="frames">The position in CD frames.</param>
    /// <param name="sampleRate">The sample rate of the audio file.</param>
    /// <returns>The position in samples.</returns>
    public static long FramesToSamples(int frames, int sampleRate) => (((long)frames * sampleRate) + 37) / 75;

    /// <summary>
    /// Resolves the sample range of every audio track of a sheet.
    /// </summary>
    /// <param name="sheet">The parsed sheet.</param>
    /// <param name="sampleRate">The sample rate of the audio file.</param>
    /// <param name="totalSamples">The total sample count of the audio file.</param>
    /// <param name="policy">Where pregap audio goes.</param>
    /// <returns>One boundary per audio track, in track order.</returns>
    public static IReadOnlyList<CueTrackBoundary> Resolve(CueSheet sheet, int sampleRate, long totalSamples, CuePregapPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(totalSamples, 1);

        var ordered = new List<(int Number, long Start, long Pregap, bool IsAudio)>(sheet.Tracks.Count);
        foreach (var track in sheet.Tracks)
        {
            if (track.StartFrames is not { } startFrames)
            {
                continue;
            }

            var start = FramesToSamples(startFrames, sampleRate);
            var pregap = track.PregapFrames is { } pregapFrames ? FramesToSamples(pregapFrames, sampleRate) : start;
            ordered.Add((track.Number, start, Math.Min(pregap, start), track.IsAudio));
        }

        var boundaries = new List<CueTrackBoundary>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            if (!ordered[i].IsAudio)
            {
                continue;
            }

            var start = i == 0
                ? 0
                : policy == CuePregapPolicy.PrependToNext ? ordered[i].Pregap : ordered[i].Start;

            var end = i == ordered.Count - 1
                ? totalSamples
                : policy == CuePregapPolicy.AppendToPrevious ? ordered[i + 1].Start : ordered[i + 1].Pregap;

            start = Math.Clamp(start, 0, totalSamples);
            end = Math.Clamp(end, 0, totalSamples);
            if (end > start)
            {
                boundaries.Add(new CueTrackBoundary(ordered[i].Number, start, end));
            }
        }

        return boundaries;
    }
}
