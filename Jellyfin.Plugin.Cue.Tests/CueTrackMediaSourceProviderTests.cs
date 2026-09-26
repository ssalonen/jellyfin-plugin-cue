using System;
using System.Globalization;
using System.Net;
using Jellyfin.Plugin.Cue.Library;
using Jellyfin.Plugin.Cue.Playback;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueTrackMediaSourceProviderTests
{
    private const string Host = "http://127.0.0.1:8096";

    private readonly SliceTokenSigner _signer = new();

    public CueTrackMediaSourceProviderTests() => Jellyfin.Plugin.Cue.Cue.CueTextReader.RegisterCodePages();

    [Fact]
    public void TheSourcePointsAtTheSliceEndpointOverPlainHttp()
    {
        using var library = new TempLibrary();
        var (provider, image, track) = Build(library);

        var source = provider.Build(track, image.AudioPath);

        Assert.NotNull(source);
        Assert.StartsWith(Host + "/CueSlice/Stream/", source.Path, StringComparison.Ordinal);
        Assert.Equal(source.Path, source.EncoderPath);
        Assert.Equal(MediaProtocol.Http, source.Protocol);
        Assert.Equal(MediaProtocol.Http, source.EncoderProtocol);
        Assert.False(source.IsRemote);
    }

    [Fact]
    public void TheSourceIdMatchesTheItemSoAClientEchoingItStillResolves()
    {
        using var library = new TempLibrary();
        var (provider, image, track) = Build(library);

        var source = provider.Build(track, image.AudioPath)!;

        Assert.Equal(track.Id.ToString("N", CultureInfo.InvariantCulture), source.Id);
        Assert.Equal(MediaSourceType.Default, source.Type);
        Assert.NotEmpty(source.Path);
    }

    [Fact]
    public void TheSourceDescribesTheTrackNotTheWholeImage()
    {
        using var library = new TempLibrary();
        var (provider, image, track) = Build(library);
        var boundary = image.Boundaries[1];

        var source = provider.Build(track, image.AudioPath)!;

        Assert.Equal("flac", source.Container);
        Assert.Equal(track.RunTimeTicks, source.RunTimeTicks);
        Assert.True(source.SupportsDirectPlay);
        Assert.True(source.SupportsDirectStream);
        Assert.False(source.SupportsProbing);
        Assert.False(source.RequiresOpening);
        Assert.Equal(0, source.DefaultAudioStreamIndex);

        var stream = Assert.Single(source.MediaStreams);
        Assert.Equal(MediaStreamType.Audio, stream.Type);
        Assert.Equal("flac", stream.Codec);
        Assert.Equal(image.Metadata.StreamInfo.SampleRate, stream.SampleRate);
        Assert.Equal(image.Metadata.StreamInfo.Channels, stream.Channels);

        Assert.True(_signer.TryValidate(source.Path[(source.Path.LastIndexOf('/') + 1)..], DateTimeOffset.UtcNow, out var slice));
        Assert.Equal(track.Id, slice.ItemId);
        Assert.Equal(image.AudioPath, slice.AudioPath);
        Assert.Equal(boundary.StartSample, slice.StartSample);
        Assert.Equal(boundary.EndSample, slice.EndSample);
    }

    [Fact]
    public void AnItemWithoutUsableSampleBoundsGetsNoSource()
    {
        using var library = new TempLibrary();
        var (provider, image, track) = Build(library);

        track.ProviderIds.Remove(CueTrackIds.EndKey);
        Assert.Null(provider.Build(track, image.AudioPath));

        track.ProviderIds[CueTrackIds.EndKey] = track.ProviderIds[CueTrackIds.StartKey];
        Assert.Null(provider.Build(track, image.AudioPath));

        track.ProviderIds[CueTrackIds.EndKey] = "not a number";
        Assert.Null(provider.Build(track, image.AudioPath));
    }

    private (CueTrackMediaSourceProvider Provider, CueAlbumImage Image, Audio Track) Build(TempLibrary library)
    {
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000, WithSeekTable = true }.Build());

        var store = new CueSheetStore(NullLogger<CueSheetStore>.Instance);
        var image = store.Read(library.PathOf("Album")).Image!;
        var track = CueItemFactory.Build(image, image.Boundaries[1], null);

        var host = new Mock<IServerApplicationHost>();
        host.Setup(h => h.GetApiUrlForLocalAccess(It.IsAny<IPAddress?>(), false)).Returns(Host + "/");

        return (new CueTrackMediaSourceProvider(host.Object, store, _signer), image, track);
    }
}
