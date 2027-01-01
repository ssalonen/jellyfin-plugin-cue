using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Cue.Flac;
using Jellyfin.Plugin.Cue.Library;
using Jellyfin.Plugin.Cue.Playback;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Cue.Api;

/// <summary>
/// Serves one cue track as a byte range of the album's audio file.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route(CueSliceRoutes.Base)]
public class CueSliceController : ControllerBase
{
    private static readonly SemaphoreSlim DecodeSlots = new(2, 2);
    private readonly CueSheetStore _store;
    private readonly IMediaEncoder _encoder;
    private readonly SliceTokenSigner _signer;
    private readonly FlacSliceLayoutCache _layouts;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueSliceController"/> class.
    /// </summary>
    /// <param name="signer">The token signer.</param>
    /// <param name="layouts">The cache of renumbered frame maps.</param>
    /// <param name="store">Current album plans.</param>
    /// <param name="encoder">Jellyfin's FFmpeg installation.</param>
    public CueSliceController(CueSheetStore store, IMediaEncoder encoder, SliceTokenSigner signer, FlacSliceLayoutCache layouts)
    {
        _store = store;
        _encoder = encoder;
        _signer = signer;
        _layouts = layouts;
    }

    /// <summary>
    /// Streams the audio of one cue track.
    /// </summary>
    /// <param name="token">The signed slice token.</param>
    /// <response code="200">The track audio.</response>
    /// <response code="403">The token is not valid.</response>
    /// <response code="404">The audio file is gone.</response>
    /// <returns>The track audio as a FLAC or MP3 stream.</returns>
    [HttpGet(CueSliceRoutes.Stream + "/{token}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Get([FromRoute] string token)
    {
        if (!_signer.TryValidate(token, DateTimeOffset.UtcNow, out var slice))
        {
            return Forbid();
        }

        if (slice.AudioPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            return await GetMp3Async(slice, HttpContext.RequestAborted).ConfigureAwait(false);
        }

        FileStream file;
        try
        {
            file = System.IO.File.Open(slice.AudioPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return NotFound();
        }

        try
        {
            var metadata = FlacReader.Read(file);
            if (metadata is null)
            {
                await file.DisposeAsync().ConfigureAwait(false);
                return NotFound();
            }

            var index = new FlacFrameIndex(metadata, file.Length);
            var plan = FlacSlicer.Plan(
                file,
                index,
                metadata.StreamInfo.TotalSamples,
                slice.StartSample,
                slice.EndSample,
                Plugin.CurrentConfiguration.SliceMode);

            var layout = plan.StartSample == 0 ? null : _layouts.Get(slice.AudioPath, file, plan);
            var header = FlacSlicer.BuildHeader(metadata.StreamInfo, plan.SampleCount);
            return File(new FlacSliceStream(header, file, plan, layout), "audio/flac", enableRangeProcessing: true);
        }
        catch (Exception)
        {
            await file.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<ActionResult> GetMp3Async(SliceToken slice, CancellationToken cancellationToken)
    {
        var image = _store.Get(Path.GetDirectoryName(slice.AudioPath) ?? string.Empty);
        if (image is null || !string.Equals(image.AudioPath, slice.AudioPath, StringComparison.Ordinal)
            || !image.Boundaries.Any(b => b.StartSample == slice.StartSample && b.EndSample == slice.EndSample))
        {
            return NotFound();
        }

        if (image.CopyOffsets is { } offsets)
        {
            var plan = new FlacSlicePlan(offsets[slice.StartSample], offsets[slice.EndSample], slice.StartSample, slice.EndSample - slice.StartSample);
            var file = System.IO.File.OpenRead(slice.AudioPath);
            return File(new FlacSliceStream([], file, plan), "audio/mpeg", enableRangeProcessing: true);
        }

        await DecodeSlots.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await DecodeAsync(slice, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            DecodeSlots.Release();
        }
    }

    private async Task<ActionResult> DecodeAsync(SliceToken slice, CancellationToken cancellationToken)
    {
        // Decode from the beginning to preserve the bit reservoir and filterbank state.
        // A seekable temporary output lets FFmpeg finalize STREAMINFO before HTTP range requests.
        var path = Path.GetTempFileName();
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _encoder.EncoderPath,
                UseShellExecute = false,
                ArgumentList =
                {
                    "-nostdin", "-v", "error", "-y", "-f", "mp3", "-i", slice.AudioPath,
                    "-map", "0:a:0", "-map_metadata", "-1", "-af",
                    string.Create(CultureInfo.InvariantCulture, $"atrim=start_sample={slice.StartSample}:end_sample={slice.EndSample},asetpts=PTS-STARTPTS"),
                    "-c:a", "flac", "-sample_fmt", "s32", "-compression_level", "0", "-f", "flac", path
                }
            };
            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("FFmpeg could not start.");
            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }

            if (process.ExitCode != 0)
            {
                return StatusCode(StatusCodes.Status502BadGateway);
            }

            var output = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            path = null;
            return File(output, "audio/flac", enableRangeProcessing: true);
        }
        finally
        {
            if (path is not null)
            {
                System.IO.File.Delete(path);
            }
        }
    }
}
