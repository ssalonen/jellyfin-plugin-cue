namespace Jellyfin.Plugin.Cue.Api;

/// <summary>
/// What the last reconciliation pass changed.
/// </summary>
public class CueStatusDto
{
    /// <summary>
    /// Gets or sets the number of albums that hold a single-file cue album.
    /// </summary>
    public int Albums { get; set; }

    /// <summary>
    /// Gets or sets the number of track items created.
    /// </summary>
    public int Created { get; set; }

    /// <summary>
    /// Gets or sets the number of track items updated.
    /// </summary>
    public int Updated { get; set; }

    /// <summary>
    /// Gets or sets the number of track items removed.
    /// </summary>
    public int Removed { get; set; }

    /// <summary>
    /// Gets or sets the number of albums recalculated after track writes.
    /// </summary>
    public int Recalculated { get; set; }

    /// <summary>
    /// Gets or sets the number of albums whose sheet was rejected.
    /// </summary>
    public int Rejected { get; set; }

    /// <summary>
    /// Gets or sets the number of albums left untouched because their folder could not be read.
    /// </summary>
    public int Skipped { get; set; }

    /// <summary>
    /// Gets or sets the number of albums the pass gave up on after the library refused its writes.
    /// </summary>
    public int Failed { get; set; }
}
