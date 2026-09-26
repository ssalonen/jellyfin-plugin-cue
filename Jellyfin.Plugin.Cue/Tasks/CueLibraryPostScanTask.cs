using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Cue.Tasks;

/// <summary>
/// Rebuilds the cue track items at the end of every library scan.
/// </summary>
public class CueLibraryPostScanTask : ILibraryPostScanTask
{
    private readonly CueReconciler _reconciler;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueLibraryPostScanTask"/> class.
    /// </summary>
    /// <param name="reconciler">The reconciler.</param>
    public CueLibraryPostScanTask(CueReconciler reconciler)
    {
        _reconciler = reconciler;
    }

    /// <inheritdoc />
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (!Plugin.CurrentConfiguration.Enabled)
        {
            return;
        }

        await _reconciler.RunAsync(progress, cancellationToken).ConfigureAwait(false);
    }
}
