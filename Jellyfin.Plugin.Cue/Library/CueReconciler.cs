using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Cue.Cue;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Cue.Library;

/// <summary>
/// Keeps the plugin's track items in step with the cue sheets on disk.
/// </summary>
public sealed class CueReconciler
{
    private const int Attempts = 3;

    private readonly IFileSystem _fs;
    private readonly IProviderManager _providers;
    private readonly ILibraryManager _libraryManager;
    private readonly IMediaStreamRepository _mediaStreamRepository;
    private readonly CueSheetStore _store;
    private readonly ILogger<CueReconciler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueReconciler"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="mediaStreamRepository">The media stream repository.</param>
    /// <param name="store">The cue sheet store.</param>
    /// <param name="fs">Filesystem.</param>
    /// <param name="providers">Refreshes a single album from its children.</param>
    /// <param name="logger">The logger.</param>
    public CueReconciler(
        ILibraryManager libraryManager,
        IMediaStreamRepository mediaStreamRepository,
        CueSheetStore store,
        IFileSystem fs,
        IProviderManager providers,
        ILogger<CueReconciler> logger)
    {
        _libraryManager = libraryManager;
        _mediaStreamRepository = mediaStreamRepository;
        _store = store;
        _fs = fs;
        _providers = providers;
        _logger = logger;
    }

    /// <summary>
    /// Brings every album in the library in step with its cue sheet.
    /// </summary>
    /// <param name="progress">Progress, reported over the album count.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the pass changed.</returns>
    public async Task<CueReconcileSummary> RunAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var summary = new CueReconcileSummary();
        var albums = _libraryManager
            .GetItemList(new InternalItemsQuery { IncludeItemTypes = [BaseItemKind.MusicAlbum], Recursive = true })
            .OfType<MusicAlbum>()
            .ToList();

        var done = 0;
        foreach (var album in albums)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ReconcileWithRetryAsync(album, summary, cancellationToken).ConfigureAwait(false);
            done++;
            progress?.Report(albums.Count == 0 ? 100 : 100.0 * done / albums.Count);
        }

        _logger.LogInformation(
            "Cue sheets: {Albums} albums, {Created} tracks created, {Updated} updated, {Removed} removed, {Rejected} sheets rejected, {Skipped} folders unreadable, {Failed} albums failed",
            summary.Albums,
            summary.Created,
            summary.Updated,
            summary.Removed,
            summary.Rejected,
            summary.Skipped,
            summary.Failed);

        return summary;
    }

    /// <summary>
    /// Removes every item the plugin owns.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many items went away, and how many refused to.</returns>
    public async Task<CueReconcileSummary> RemoveAllAsync(CancellationToken cancellationToken)
    {
        var summary = new CueReconcileSummary();
        var albums = _libraryManager
            .GetItemList(new InternalItemsQuery { IncludeItemTypes = [BaseItemKind.MusicAlbum], Recursive = true })
            .OfType<MusicAlbum>()
            .ToList();

        foreach (var album in albums)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var owned = Owned(album);
            if (owned.Count == 0)
            {
                continue;
            }

            var parent = Canonical(album);
            var before = summary.Removed;
            foreach (var item in owned)
            {
                if (await TryDeleteAsync(item, parent, cancellationToken).ConfigureAwait(false))
                {
                    summary.Removed++;
                }
                else
                {
                    summary.Failed++;
                }
            }

            if (summary.Removed > before)
            {
                await RecalculateAsync(parent, summary, cancellationToken).ConfigureAwait(false);
            }
        }

        _store.Clear();
        _logger.LogInformation(
            "Cue sheets: removed {Count} plugin items, {Failed} refused",
            summary.Removed,
            summary.Failed);
        return summary;
    }

    private async Task RecalculateAsync(MusicAlbum album, CueReconcileSummary summary, CancellationToken cancellationToken)
    {
        // Tracks arrive after Jellyfin's album scan. Force only the local child aggregation.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var parent = Canonical(album);
                if (parent.IsLocked)
                {
                    return;
                }

                var options = new MetadataRefreshOptions(new DirectoryService(_fs))
                {
                    MetadataRefreshMode = MetadataRefreshMode.None,
                    ImageRefreshMode = MetadataRefreshMode.None,
                    ForceSave = true
                };
                await _providers.RefreshSingleItem(parent, options, cancellationToken).ConfigureAwait(false);
                summary.Recalculated++;
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (attempt >= Attempts)
                {
                    summary.Failed++;
                    _logger.LogWarning(ex, "Could not recalculate cue album {Path}", album.Path);
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ReconcileWithRetryAsync(MusicAlbum album, CueReconcileSummary summary, CancellationToken cancellationToken)
    {
        var attempted = new CueReconcileSummary();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ReconcileAsync(album, attempted, cancellationToken).ConfigureAwait(false);
                break;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (attempt >= Attempts)
                {
                    attempted.Failed++;
                    _logger.LogWarning(
                        ex,
                        "Cue album {Path} still failed after {Attempts} attempts, leaving it to the next pass",
                        album.Path,
                        Attempts);
                    break;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }

        if (attempted.Created + attempted.Updated + attempted.Removed > 0)
        {
            await RecalculateAsync(album, attempted, cancellationToken).ConfigureAwait(false);
        }

        summary.Add(attempted);
    }

    private async Task<bool> TryDeleteAsync(BaseItem item, BaseItem parent, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Delete(item, parent);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (attempt >= Attempts)
                {
                    _logger.LogWarning(
                        ex,
                        "Cue track {Id} still refused to go after {Attempts} attempts",
                        item.Id.ToString("N", CultureInfo.InvariantCulture),
                        Attempts);
                    return false;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ReconcileAsync(MusicAlbum album, CueReconcileSummary summary, CancellationToken cancellationToken)
    {
        var result = string.IsNullOrEmpty(album.Path) ? CueAlbumResult.NotAnAlbum : _store.Read(album.Path);

        if (result.Unreadable)
        {
            summary.Skipped++;
            _logger.LogWarning(
                "Cue album {Path} could not be read, leaving its tracks untouched: {Reason}",
                album.Path,
                result.Error);
            return;
        }

        var existing = Owned(album);
        var image = result.Image;

        if (image is null)
        {
            if (result.Status == CueAlbumStatus.Rejected)
            {
                summary.Rejected++;
            }

            if (existing.Count > 0)
            {
                var stale = Canonical(album);
                foreach (var orphan in existing)
                {
                    Delete(orphan, stale);
                    summary.Removed++;
                }
            }

            return;
        }

        var parent = Canonical(album);

        var byId = existing.ToDictionary(static i => i.Id);
        var create = new List<BaseItem>();

        foreach (var boundary in image.Boundaries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var desired = CueItemFactory.Build(image, boundary, parent);

            if (byId.Remove(desired.Id, out var current))
            {
                if (Apply(desired, current))
                {
                    await _libraryManager
                        .UpdateItemAsync(current, parent, ItemUpdateType.MetadataEdit, cancellationToken)
                        .ConfigureAwait(false);
                    summary.Updated++;
                }
            }
            else
            {
                create.Add(desired);
            }
        }

        if (create.Count > 0)
        {
            _libraryManager.CreateItems(create, parent, cancellationToken);
            summary.Created += create.Count;
        }

        foreach (var orphan in byId.Values)
        {
            Delete(orphan, parent);
            summary.Removed++;
        }

        if (Plugin.CurrentConfiguration.WriteMediaStreams && summary.Created + summary.Updated + summary.Removed > 0)
        {
            var stream = CueItemFactory.BuildStream(image);
            foreach (var boundary in image.Boundaries)
            {
                _mediaStreamRepository.SaveMediaStreams(
                    CueTrackIds.TrackId(image.AudioPath, boundary.Number),
                    [stream],
                    cancellationToken);
            }
        }

        summary.Albums = 1;
    }

    private static bool Apply(Audio desired, Audio current)
    {
        var changed = false;

        if (!string.Equals(current.Name, desired.Name, StringComparison.Ordinal))
        {
            current.Name = desired.Name;
            changed = true;
        }

        if (current.IndexNumber != desired.IndexNumber
            || current.ParentIndexNumber != desired.ParentIndexNumber
            || current.RunTimeTicks != desired.RunTimeTicks
            || current.ProductionYear != desired.ProductionYear)
        {
            current.IndexNumber = desired.IndexNumber;
            current.ParentIndexNumber = desired.ParentIndexNumber;
            current.RunTimeTicks = desired.RunTimeTicks;
            current.ProductionYear = desired.ProductionYear;
            changed = true;
        }

        if (!string.Equals(current.Album, desired.Album, StringComparison.Ordinal)
            || !current.Artists.SequenceEqual(desired.Artists, StringComparer.Ordinal)
            || !current.AlbumArtists.SequenceEqual(desired.AlbumArtists, StringComparer.Ordinal)
            || !current.Genres.SequenceEqual(desired.Genres, StringComparer.Ordinal))
        {
            current.Album = desired.Album;
            current.Artists = desired.Artists;
            current.AlbumArtists = desired.AlbumArtists;
            current.Genres = desired.Genres;
            changed = true;
        }

        foreach (var pair in desired.ProviderIds)
        {
            if (!current.ProviderIds.TryGetValue(pair.Key, out var value) || !string.Equals(value, pair.Value, StringComparison.Ordinal))
            {
                current.ProviderIds[pair.Key] = pair.Value;
                changed = true;
            }
        }

        if (!string.IsNullOrEmpty(current.Path))
        {
            current.Path = string.Empty;
            changed = true;
        }

        if (current.IsVirtualItem)
        {
            current.IsVirtualItem = false;
            changed = true;
        }

        if (!string.Equals(current.Container, desired.Container, StringComparison.Ordinal))
        {
            current.Container = desired.Container;
            changed = true;
        }

        if (!string.Equals(current.PresentationUniqueKey, desired.PresentationUniqueKey, StringComparison.Ordinal))
        {
            current.PresentationUniqueKey = desired.PresentationUniqueKey;
            changed = true;
        }

        return changed;
    }

    private MusicAlbum Canonical(MusicAlbum album) =>
        _libraryManager.GetItemById(album.Id) as MusicAlbum ?? album;

    private List<Audio> Owned(MusicAlbum album) =>
        _libraryManager
            .GetItemList(new InternalItemsQuery { ParentId = album.Id, IncludeItemTypes = [BaseItemKind.Audio] })
            .OfType<Audio>()
            .Where(static i => i.ProviderIds.ContainsKey(CueTrackIds.SourceKey))
            .ToList();

    private void Delete(BaseItem item, BaseItem parent)
    {
        _logger.LogDebug("Removing cue track {Name} ({Id})", item.Name, item.Id.ToString("N", CultureInfo.InvariantCulture));
        _libraryManager.DeleteItem(item, new DeleteOptions { DeleteFileLocation = false }, parent, false);
    }
}
