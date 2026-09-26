using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.Cue.Tasks;

/// <summary>
/// Rebuilds the cue track items without a library scan.
/// </summary>
public class CueRebuildTask : IScheduledTask
{
    /// <summary>
    /// The task key.
    /// </summary>
    public const string TaskKey = "CueSheetsRebuild";

    private readonly CueSheetStore _store;
    private readonly CueReconciler _reconciler;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueRebuildTask"/> class.
    /// </summary>
    /// <param name="store">The cue sheet store.</param>
    /// <param name="reconciler">The reconciler.</param>
    public CueRebuildTask(CueSheetStore store, CueReconciler reconciler)
    {
        _store = store;
        _reconciler = reconciler;
    }

    /// <inheritdoc />
    public string Name => "Rebuild cue tracks";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description => "Re-reads the cue sheets of single-file albums and brings their tracks in step, without a library scan.";

    /// <inheritdoc />
    public string Category => "Library";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        _store.Clear();
        await _reconciler.RunAsync(progress, cancellationToken).ConfigureAwait(false);
    }
}
