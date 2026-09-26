using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueItemFactoryTests
{
    private static CueAlbumImage Image(TempLibrary library)
    {
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000, WithSeekTable = true }.Build());
        return new CueSheetStore(NullLogger<CueSheetStore>.Instance).Get(library.PathOf("Album"))!;
    }

    [Fact]
    public void ATrackItemCarriesNoPathAndIsNotVirtual()
    {
        using var library = new TempLibrary();
        var image = Image(library);

        var item = CueItemFactory.Build(image, image.Boundaries[1], null);

        Assert.Equal(string.Empty, item.Path);
        Assert.False(item.IsVirtualItem);
        Assert.Equal(typeof(MediaBrowser.Controller.Entities.Audio.Audio), item.GetType());
    }

    [Fact]
    public void ATrackItemCarriesThePresentationUniqueKeyJellyfinGroupsOn()
    {
        using var library = new TempLibrary();
        var image = Image(library);

        var item = CueItemFactory.Build(image, image.Boundaries[1], null);

        Assert.Equal(item.Id.ToString("N", System.Globalization.CultureInfo.InvariantCulture), item.PresentationUniqueKey);
        Assert.Equal(item.CreatePresentationUniqueKey(), item.PresentationUniqueKey);
    }

    [Fact]
    public void TwoTracksOfTheSameAlbumDoNotSharePresentationUniqueKeys()
    {
        using var library = new TempLibrary();
        var image = Image(library);

        var keys = image.Boundaries.Select(b => CueItemFactory.Build(image, b, null).PresentationUniqueKey).ToList();

        Assert.Equal(keys.Count, new HashSet<string>(keys, StringComparer.Ordinal).Count);
    }

    [Fact]
    public void ATrackItemCarriesTheSheetMetadata()
    {
        using var library = new TempLibrary();
        var image = Image(library);

        var item = CueItemFactory.Build(image, image.Boundaries[1], null);

        Assert.Equal("Breathe", item.Name);
        Assert.Equal(2, item.IndexNumber);
        Assert.Equal(1, item.ParentIndexNumber);
        Assert.Equal("The Dark Side of the Moon", item.Album);
        Assert.Equal(1973, item.ProductionYear);
        Assert.Equal(["Pink Floyd"], item.Artists);
        Assert.Equal(["Pink Floyd"], item.AlbumArtists);
        Assert.Equal(["Progressive Rock"], item.Genres);
        Assert.Equal("flac", item.Container);
    }

    [Fact]
    public void TheAlbumsOwnNamingBeatsTheSheets()
    {
        using var library = new TempLibrary();
        var image = Image(library);
        var album = new MediaBrowser.Controller.Entities.Audio.MusicAlbum
        {
            Id = Guid.NewGuid(),
            Name = "The Dark Side of the Moon (1994 remaster)",
            ProductionYear = 1994,
            AlbumArtists = ["Pink Floyd feat. Clare Torry"],
            Genres = ["Art Rock"]
        };

        var item = CueItemFactory.Build(image, image.Boundaries[1], album);

        Assert.Equal("The Dark Side of the Moon (1994 remaster)", item.Album);
        Assert.Equal(1994, item.ProductionYear);
        Assert.Equal(["Pink Floyd feat. Clare Torry"], item.AlbumArtists);
        Assert.Equal(["Art Rock"], item.Genres);
        Assert.Equal(["Pink Floyd"], item.Artists);
    }

    [Fact]
    public void AnAlbumThatCarriesNoNamingLeavesTheSheetsInPlace()
    {
        using var library = new TempLibrary();
        var image = Image(library);
        var album = new MediaBrowser.Controller.Entities.Audio.MusicAlbum { Id = Guid.NewGuid(), Name = "Album" };

        var item = CueItemFactory.Build(image, image.Boundaries[1], album);

        Assert.Equal(["Pink Floyd"], item.AlbumArtists);
        Assert.Equal(["Progressive Rock"], item.Genres);
    }

    [Fact]
    public void ATrackItemCarriesTheSliceAsProviderIds()
    {
        using var library = new TempLibrary();
        var image = Image(library);
        var boundary = image.Boundaries[1];

        var item = CueItemFactory.Build(image, boundary, null);

        Assert.Equal(image.AudioPath, item.ProviderIds[CueTrackIds.SourceKey]);
        Assert.Equal("2", item.ProviderIds[CueTrackIds.TrackKey]);
        Assert.Equal(boundary.StartSample.ToString(System.Globalization.CultureInfo.InvariantCulture), item.ProviderIds[CueTrackIds.StartKey]);
        Assert.Equal(boundary.EndSample.ToString(System.Globalization.CultureInfo.InvariantCulture), item.ProviderIds[CueTrackIds.EndKey]);
        Assert.Equal(image.CueHash, item.ProviderIds[CueTrackIds.HashKey]);
    }

    [Fact]
    public void TheItemIdIsDerivedFromTheAudioFileAndTrackNumber()
    {
        using var library = new TempLibrary();
        var image = Image(library);

        var item = CueItemFactory.Build(image, image.Boundaries[2], null);

        Assert.Equal(CueTrackIds.TrackId(image.AudioPath, 3), item.Id);
    }

    [Fact]
    public void TheRunTimeFollowsTheSampleRange()
    {
        using var library = new TempLibrary();
        var image = Image(library);
        var boundary = image.Boundaries[0];

        var item = CueItemFactory.Build(image, boundary, null);

        var expected = (long)(boundary.SampleCount * (double)TimeSpan.TicksPerSecond / 44100);
        Assert.Equal(expected, item.RunTimeTicks);
    }

    [Fact]
    public void TheSyntheticStreamDescribesTheAudioFile()
    {
        using var library = new TempLibrary();
        var image = Image(library);

        var stream = CueItemFactory.BuildStream(image);

        Assert.Equal(MediaStreamType.Audio, stream.Type);
        Assert.Equal("flac", stream.Codec);
        Assert.Equal(44100, stream.SampleRate);
        Assert.Equal(16, stream.BitDepth);
        Assert.Equal(2, stream.Channels);
    }
}
