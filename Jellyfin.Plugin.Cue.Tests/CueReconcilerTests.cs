using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueReconcilerTests
{
    private readonly Mock<IProviderManager> _providers = new();
    private readonly Mock<ILibraryManager> _library = new();
    private readonly Mock<IMediaStreamRepository> _streams = new();
    private readonly List<BaseItem> _created = [];
    private readonly List<BaseItem> _createParents = [];
    private readonly List<BaseItem> _deleteParents = [];
    private readonly List<BaseItem> _deleted = [];
    private readonly List<BaseItem> _updated = [];

    public CueReconcilerTests()
    {
        Jellyfin.Plugin.Cue.Cue.CueTextReader.RegisterCodePages();

        _library
            .Setup(m => m.CreateItems(It.IsAny<IReadOnlyList<BaseItem>>(), It.IsAny<BaseItem>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<BaseItem> items, BaseItem parent, CancellationToken token) =>
            {
                _created.AddRange(items);
                _createParents.Add(parent);
            });

        _library
            .Setup(m => m.DeleteItem(It.IsAny<BaseItem>(), It.IsAny<DeleteOptions>(), It.IsAny<BaseItem>(), It.IsAny<bool>()))
            .Callback((BaseItem item, DeleteOptions options, BaseItem parent, bool notify) =>
            {
                _deleted.Add(item);
                _deleteParents.Add(parent);
            });

        _library
            .Setup(m => m.UpdateItemAsync(It.IsAny<BaseItem>(), It.IsAny<BaseItem>(), It.IsAny<ItemUpdateType>(), It.IsAny<CancellationToken>()))
            .Callback((BaseItem item, BaseItem parent, ItemUpdateType reason, CancellationToken token) => _updated.Add(item))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task UnchangedAlbumWithMissingDurationIsSkipped()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();

        var summary = await Reconcile(album, existing, store).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(0, summary.Recalculated);
        Assert.Empty(_providers.Invocations);
        Assert.Empty(_streams.Invocations);
    }

    [Fact]
    public async Task LockedAlbumDoesNotRefreshAfterTrackCreation()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        album.IsLocked = true;

        var summary = await Reconcile(album, [], Store()).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(3, summary.Created);
        Assert.Equal(0, summary.Recalculated);
        Assert.Empty(_providers.Invocations);
    }

    [Fact]
    public async Task ANewCueAlbumGetsOneItemPerBoundary()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var reconciler = Reconcile(album, [], Store());

        var summary = await reconciler.RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(1, summary.Albums);
        Assert.Equal(1, summary.Recalculated);
        Assert.Equal(3, summary.Created);
        Assert.Equal(0, summary.Removed);
        Assert.Equal(3, _created.Count);
        Assert.Empty(_deleted);
        Assert.All(_created, item => Assert.Equal(album.Id, item.ParentId));
        Assert.All(_created, item => Assert.Equal(string.Empty, item.Path));
        Assert.Equal(new[] { "Speak to Me", "Breathe", "On the Run" }, _created.Select(i => i.Name).ToArray());
    }

    [Fact]
    public async Task AnExistingTrackWhoseTitleChangedIsUpdatedNotRecreated()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();
        existing[1].Name = "Stale title";

        var summary = await Reconcile(album, existing, store).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(0, summary.Created);
        Assert.Equal(1, summary.Updated);
        Assert.Equal(1, summary.Recalculated);
        Assert.Equal(0, summary.Removed);
        Assert.Empty(_created);
        Assert.Empty(_deleted);
        Assert.Equal("Breathe", Assert.Single(_updated).Name);
    }

    [Fact]
    public async Task TracksOfAFolderThatStoppedBeingACueAlbumAreRemoved()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();

        System.IO.File.Delete(image.CuePath);

        var summary = await Reconcile(album, existing, store).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(0, summary.Albums);
        Assert.Equal(3, summary.Removed);
        Assert.Equal(1, summary.Recalculated);
        Assert.Equal(0, summary.Skipped);
        Assert.Equal(3, _deleted.Count);
    }

    [Fact]
    public async Task ASheetThatDroppedATrackRemovesOnlyThatTrack()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();

        await Task.Delay(20).ConfigureAwait(true);
        library.Write("Album/album.cue", Samples.SingleDigitIndex);

        var summary = await Reconcile(album, existing, store).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(2, summary.Updated);
        Assert.Equal(1, summary.Removed);
        Assert.Equal(3, Assert.Single(_deleted).IndexNumber);
    }

    [Fact]
    public async Task AFolderThatCannotBeReadDeletesNothing()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();

        var unreadable = new Mock<CueSheetStore>(NullLogger<CueSheetStore>.Instance) { CallBase = true };
        unreadable.Setup(s => s.Read(album.Path)).Returns(CueAlbumResult.FromReadFailure("Input/output error"));

        var summary = await Reconcile(album, existing, unreadable.Object).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(1, summary.Skipped);
        Assert.Equal(0, summary.Removed);
        Assert.Equal(0, summary.Rejected);
        Assert.Empty(_deleted);
        Assert.Empty(_created);
        Assert.Empty(_updated);
        _library.Verify(
            m => m.DeleteItem(It.IsAny<BaseItem>(), It.IsAny<DeleteOptions>(), It.IsAny<BaseItem>(), It.IsAny<bool>()),
            Times.Never);
    }

    [Fact]
    public async Task ARejectedSheetIsCountedAndItsStaleTracksGoAway()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();

        await Task.Delay(20).ConfigureAwait(true);
        library.Write("Album/album.cue", Samples.MultiFile);

        var summary = await Reconcile(album, existing, store).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(1, summary.Rejected);
        Assert.Equal(0, summary.Skipped);
        Assert.Equal(3, summary.Removed);
        Assert.Equal(1, summary.Recalculated);
    }

    [Fact]
    public async Task RemoveAllDropsEveryOwnedItem()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();

        var summary = await Reconcile(album, existing, store).RemoveAllAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(3, summary.Removed);
        Assert.Equal(1, summary.Recalculated);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(3, _deleted.Count);
    }

    [Fact]
    public async Task RemoveAllKeepsGoingWhenOneItemRefusesToGo()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();
        var reconciler = Reconcile(album, existing, store);

        _library
            .Setup(m => m.DeleteItem(It.IsAny<BaseItem>(), It.IsAny<DeleteOptions>(), It.IsAny<BaseItem>(), It.IsAny<bool>()))
            .Callback((BaseItem item, DeleteOptions options, BaseItem parent, bool notify) =>
            {
                if (item.IndexNumber == 2)
                {
                    throw new InvalidOperationException("database is locked");
                }

                _deleted.Add(item);
            });

        var summary = await reconciler.RemoveAllAsync(CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(2, summary.Removed);
        Assert.Equal(1, summary.Failed);
        Assert.Equal(2, _deleted.Count);
    }

    [Fact]
    public async Task AnAlbumWhoseFirstWriteIsRefusedIsRetried()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var reconciler = Reconcile(album, [], Store());
        var calls = 0;

        _library
            .Setup(m => m.CreateItems(It.IsAny<IReadOnlyList<BaseItem>>(), It.IsAny<BaseItem>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<BaseItem> items, BaseItem parent, CancellationToken token) =>
            {
                calls++;
                if (calls == 1)
                {
                    throw new InvalidOperationException("database is locked");
                }

                _created.AddRange(items);
            });

        var summary = await reconciler.RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(0, summary.Failed);
        Assert.Equal(1, summary.Albums);
        Assert.Equal(1, summary.Recalculated);
        Assert.Equal(3, summary.Created);
        Assert.Equal(3, _created.Count);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task AnAlbumThatKeepsFailingIsCountedAndTheRestOfThePassStillRuns()
    {
        using var library = new TempLibrary();
        var bad = AlbumOnDisk(library, Samples.Simple, "Bad");
        var good = AlbumOnDisk(library, Samples.Simple, "Good");

        _library
            .Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery query) => query.ParentId == Guid.Empty
                ? (IReadOnlyList<BaseItem>)new BaseItem[] { bad, good }
                : []);

        _library
            .Setup(m => m.CreateItems(It.IsAny<IReadOnlyList<BaseItem>>(), It.IsAny<BaseItem>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<BaseItem> items, BaseItem parent, CancellationToken token) =>
            {
                if (parent.Id == bad.Id)
                {
                    throw new InvalidOperationException("database is locked");
                }

                _created.AddRange(items);
            });

        var reconciler = new CueReconciler(_library.Object, _streams.Object, Store(), Mock.Of<IFileSystem>(), _providers.Object, NullLogger<CueReconciler>.Instance);
        var summary = await reconciler.RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(1, summary.Failed);
        Assert.Equal(1, summary.Albums);
        Assert.Equal(1, summary.Recalculated);
        Assert.Equal(3, summary.Created);
        Assert.Equal(3, _created.Count);
    }

    [Fact]
    public async Task ItemsThePluginDoesNotOwnAreNeverTouched()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var foreign = new Audio { Id = Guid.NewGuid(), Name = "A real file", Path = "/music/real.flac" };

        System.IO.File.Delete(library.PathOf("Album/album.cue"));

        var summary = await Reconcile(album, [foreign], Store()).RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(0, summary.Removed);
        Assert.Empty(_deleted);
    }

    [Fact]
    public async Task TracksAreParentedOnTheAlbumInstanceTheLibraryManagerHandsOut()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var cached = new MusicAlbum { Id = album.Id, Name = album.Name, Path = album.Path, Children = [] };
        var reconciler = Reconcile(album, [], Store());
        _library.Setup(m => m.GetItemById(album.Id)).Returns(cached);

        await reconciler.RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Same(cached, Assert.Single(_createParents));
        Assert.All(_created, item => Assert.Equal(cached.Id, item.ParentId));
    }

    [Fact]
    public async Task OrphansAreRemovedFromTheAlbumInstanceTheLibraryManagerHandsOut()
    {
        using var library = new TempLibrary();
        var album = AlbumOnDisk(library, Samples.Simple);
        var store = Store();
        var image = store.Read(album.Path).Image!;
        var existing = image.Boundaries.Select(b => CueItemFactory.Build(image, b, album)).ToList();
        var cached = new MusicAlbum { Id = album.Id, Name = album.Name, Path = album.Path, Children = [] };
        var reconciler = Reconcile(album, existing, store);
        _library.Setup(m => m.GetItemById(album.Id)).Returns(cached);

        System.IO.File.Delete(image.CuePath);

        await reconciler.RunAsync(null, CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(3, _deleted.Count);
        Assert.All(_deleteParents, parent => Assert.Same(cached, parent));
        _providers.Verify(m => m.RefreshSingleItem(
            cached,
            It.Is<MetadataRefreshOptions>(o => o.ForceSave && o.MetadataRefreshMode == MetadataRefreshMode.None && o.ImageRefreshMode == MetadataRefreshMode.None),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private static CueSheetStore Store() => new(NullLogger<CueSheetStore>.Instance);

    private static MusicAlbum AlbumOnDisk(TempLibrary library, string sheet, string folder = "Album")
    {
        library.Write(folder + "/album.cue", sheet);
        library.WriteBytes(folder + "/album.flac", new FlacBuilder { Frames = 3000, WithSeekTable = true }.Build());
        return new MusicAlbum { Id = Guid.NewGuid(), Name = folder, Path = library.PathOf(folder) };
    }

    private CueReconciler Reconcile(MusicAlbum album, IReadOnlyList<Audio> owned, CueSheetStore store)
    {
        _library
            .Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery query) => query.ParentId == Guid.Empty
                ? (IReadOnlyList<BaseItem>)new BaseItem[] { album }
                : owned);

        return new CueReconciler(_library.Object, _streams.Object, store, Mock.Of<IFileSystem>(), _providers.Object, NullLogger<CueReconciler>.Instance);
    }
}
