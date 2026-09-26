using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Cue.Api;

/// <summary>
/// Admin endpoints backing the configuration page.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("CueSheets")]
[Produces(MediaTypeNames.Application.Json)]
public class CueController : ControllerBase
{
    private readonly CueSheetStore _store;
    private readonly CueReconciler _reconciler;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueController"/> class.
    /// </summary>
    /// <param name="store">The cue sheet store.</param>
    /// <param name="reconciler">The reconciler.</param>
    public CueController(CueSheetStore store, CueReconciler reconciler)
    {
        _store = store;
        _reconciler = reconciler;
    }

    /// <summary>
    /// Re-reads every cue sheet and brings the track items in step.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">The counts of the pass.</response>
    /// <returns>What the pass changed.</returns>
    [HttpPost("Rebuild")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<CueStatusDto>> Rebuild(CancellationToken cancellationToken)
    {
        _store.Clear();
        var summary = await _reconciler.RunAsync(null, cancellationToken).ConfigureAwait(false);
        return new CueStatusDto
        {
            Albums = summary.Albums,
            Created = summary.Created,
            Updated = summary.Updated,
            Removed = summary.Removed,
            Rejected = summary.Rejected,
            Skipped = summary.Skipped
        };
    }

    /// <summary>
    /// Removes every track item the plugin owns.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">The counts of the pass.</response>
    /// <returns>How many items were removed.</returns>
    [HttpPost("RemoveAll")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<CueStatusDto> RemoveAll(CancellationToken cancellationToken) =>
        new CueStatusDto { Removed = _reconciler.RemoveAll(cancellationToken) };
}
