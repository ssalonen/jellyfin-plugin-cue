using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using Jellyfin.Plugin.Cue.Cue;
using Jellyfin.Plugin.Cue.Flac;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// Parses and caches the cue sheets of single-file albums.
/// </summary>
public class CueSheetStore
{
    private readonly ConcurrentDictionary<string, (string Stamp, CueAlbumResult Result)> _cache =
        new(StringComparer.Ordinal);

    private readonly ILogger<CueSheetStore> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueSheetStore"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public CueSheetStore(ILogger<CueSheetStore> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Forgets everything that was read.
    /// </summary>
    public void Clear() => _cache.Clear();

    /// <summary>
    /// Gets the reason the sheet of a folder was rejected, if it was.
    /// </summary>
    /// <param name="directory">The album folder.</param>
    /// <returns>The reason, or null.</returns>
    public string? ErrorFor(string directory) =>
        directory is not null && _cache.TryGetValue(directory, out var entry) ? entry.Result.Error : null;

    /// <summary>
    /// Reads the single-file album of a folder.
    /// </summary>
    /// <param name="directory">The album folder.</param>
    /// <returns>The resolved album, or null when the folder holds no usable single-file album.</returns>
    public CueAlbumImage? Get(string directory) => Read(directory).Image;

    /// <summary>
    /// Reads the single-file album of a folder, saying why it produced nothing.
    /// </summary>
    /// <param name="directory">The album folder.</param>
    /// <returns>The outcome. A read failure is reported as such and is never cached.</returns>
    public virtual CueAlbumResult Read(string directory)
    {
        if (string.IsNullOrEmpty(directory))
        {
            return CueAlbumResult.NotAnAlbum;
        }

        var scan = CueDirectory.Scan(directory);
        if (scan.Unreadable)
        {
            _logger.LogWarning("Folder {Path} could not be listed", directory);
            return CueAlbumResult.FromReadFailure("The folder could not be listed.");
        }

        if (!scan.IsAlbum)
        {
            _cache.TryRemove(directory, out _);
            return CueAlbumResult.NotAnAlbum;
        }

        var cuePath = scan.Cue!;
        var audioPath = scan.Audio!;
        var stamp = Stamp(cuePath, audioPath);
        if (_cache.TryGetValue(directory, out var cached) && string.Equals(cached.Stamp, stamp, StringComparison.Ordinal))
        {
            return cached.Result;
        }

        var result = Build(cuePath, audioPath);
        if (result.Unreadable)
        {
            _logger.LogWarning("Cue album {Path} could not be read: {Reason}", directory, result.Error);
            return result;
        }

        _cache[directory] = (stamp, result);
        if (result.Error is not null)
        {
            _logger.LogWarning("Cue sheet {Path} was not used: {Reason}", cuePath, result.Error);
        }

        return result;
    }

    private CueAlbumResult Build(string cuePath, string audioPath)
    {
        try
        {
            using var audio = File.Open(audioPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var metadata = FlacReader.Read(audio);
            if (metadata is null)
            {
                return CueAlbumResult.FromRejection("The audio file is not a readable FLAC file.");
            }

            var streamInfo = metadata.StreamInfo;
            if (streamInfo.SampleRate <= 0)
            {
                return CueAlbumResult.FromRejection("The audio file declares no sample rate.");
            }

            var totalSamples = streamInfo.TotalSamples;
            if (totalSamples <= 0)
            {
                return CueAlbumResult.FromRejection("The audio file declares no sample count.");
            }

            var config = Plugin.CurrentConfiguration;
            var bytes = File.ReadAllBytes(cuePath);
            var (text, encoding) = CueTextReader.Read(bytes, config.ForceEncoding, config.FallbackEncoding);
            var result = CueSheetParser.Parse(text);
            var hash = CueTrackIds.SheetHash(bytes);
            var sheetPath = cuePath;

            if (!result.Success && config.UseEmbeddedCueSheet && metadata.EmbeddedCueSheetText is { Length: > 0 } embedded)
            {
                var fallback = CueSheetParser.Parse(embedded);
                if (fallback.Success)
                {
                    result = fallback;
                    hash = CueTrackIds.SheetHash(System.Text.Encoding.UTF8.GetBytes(embedded));
                    sheetPath = audioPath;
                }
            }

            if (!result.Success)
            {
                return CueAlbumResult.FromRejection(result.Error);
            }

            _logger.LogDebug("Read {Path} as {Encoding}", cuePath, encoding);

            var boundaries = CueTimeline.Resolve(result.Sheet, streamInfo.SampleRate, totalSamples, config.PregapPolicy);
            return boundaries.Count == 0
                ? CueAlbumResult.FromRejection("The sheet resolved to no playable track.")
                : CueAlbumResult.FromImage(
                    new CueAlbumImage(sheetPath, audioPath, result.Sheet, metadata, boundaries, hash, result.Warnings));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return CueAlbumResult.FromReadFailure(ex.Message);
        }
    }

    private static string Stamp(string cuePath, string audioPath)
    {
        static long Ticks(string path)
        {
            try
            {
                return File.GetLastWriteTimeUtc(path).Ticks;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return 0;
            }
        }

        return string.Create(CultureInfo.InvariantCulture, $"{cuePath}|{Ticks(cuePath)}|{audioPath}|{Ticks(audioPath)}");
    }
}
