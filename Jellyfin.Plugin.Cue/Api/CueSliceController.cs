using System;
using System.IO;
using Jellyfin.Plugin.Cue.Flac;
using Jellyfin.Plugin.Cue.Playback;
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
    private readonly SliceTokenSigner _signer;
    private readonly FlacSliceLayoutCache _layouts;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueSliceController"/> class.
    /// </summary>
    /// <param name="signer">The token signer.</param>
    /// <param name="layouts">The cache of renumbered frame maps.</param>
    public CueSliceController(SliceTokenSigner signer, FlacSliceLayoutCache layouts)
    {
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
    /// <returns>The track audio as a FLAC stream.</returns>
    [HttpGet(CueSliceRoutes.Stream + "/{token}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult Get([FromRoute] string token)
    {
        if (!_signer.TryValidate(token, DateTimeOffset.UtcNow, out var slice))
        {
            return Forbid();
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
                file.Dispose();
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
            file.Dispose();
            throw;
        }
    }
}
