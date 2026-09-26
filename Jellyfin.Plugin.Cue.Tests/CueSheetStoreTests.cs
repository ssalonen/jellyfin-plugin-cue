using System.Text;
using Jellyfin.Plugin.Cue.Library;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueSheetStoreTests
{
    public CueSheetStoreTests() => Jellyfin.Plugin.Cue.Cue.CueTextReader.RegisterCodePages();

    private static CueSheetStore Store() => new(NullLogger<CueSheetStore>.Instance);

    [Fact]
    public void AnAlbumFolderResolvesToSampleRanges()
    {
        using var library = new TempLibrary();
        var builder = new FlacBuilder { Frames = 3000, WithSeekTable = true };
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", builder.Build());

        var image = Store().Get(library.PathOf("Album"));

        Assert.NotNull(image);
        Assert.Equal(library.PathOf("Album/album.flac"), image.AudioPath);
        Assert.Equal(3, image.Boundaries.Count);
        Assert.Equal(0, image.Boundaries[0].StartSample);
        Assert.Equal(builder.TotalSamples, image.Boundaries[^1].EndSample);
        Assert.Equal("Speak to Me", image.Track(1)!.Title);
    }

    [Fact]
    public void TheFileOperandIsIgnoredAndTheSoleFlacIsUsed()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/completely different name.flac", new FlacBuilder { Frames = 3000 }.Build());

        var image = Store().Get(library.PathOf("Album"));

        Assert.NotNull(image);
        Assert.Equal(library.PathOf("Album/completely different name.flac"), image.AudioPath);
    }

    [Fact]
    public void ANonUtf8SheetIsRead()
    {
        using var library = new TempLibrary();
        library.WriteBytes("Album/album.cue", Encoding.GetEncoding("windows-1250").GetBytes(Samples.Polish));
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000 }.Build());

        var image = Store().Get(library.PathOf("Album"));

        Assert.NotNull(image);
        Assert.Equal("Śmieciarze", image.Track(1)!.Title);
    }

    [Fact]
    public void AMultiFileSheetIsRejectedAndTheReasonIsKept()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.MultiFile);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 8 }.Build());
        var store = Store();

        Assert.Null(store.Get(library.PathOf("Album")));
        Assert.Contains("FILE", store.ErrorFor(library.PathOf("Album")), System.StringComparison.Ordinal);
    }

    [Fact]
    public void TheEmbeddedSheetIsUsedWhenTheSidecarIsBroken()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.NoIndex);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000, CueSheetTag = Samples.Simple }.Build());

        var image = Store().Get(library.PathOf("Album"));

        Assert.NotNull(image);
        Assert.Equal(3, image.Boundaries.Count);
        Assert.Equal(library.PathOf("Album/album.flac"), image.CuePath);
    }

    [Fact]
    public void AFolderThatIsNotASingleFileAlbumResolvesToNothing()
    {
        using var library = new TempLibrary();
        library.WriteBytes("Album/01.flac", new FlacBuilder { Frames = 4 }.Build());
        library.WriteBytes("Album/02.flac", new FlacBuilder { Frames = 4 }.Build());

        Assert.Null(Store().Get(library.PathOf("Album")));
        Assert.Null(Store().Get(library.PathOf("Missing")));
        Assert.Null(Store().Get(string.Empty));
    }

    [Fact]
    public void ACorruptAudioFileIsRejectedWithoutThrowing()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", "not a flac file"u8.ToArray());
        var store = Store();

        Assert.Null(store.Get(library.PathOf("Album")));
        Assert.NotNull(store.ErrorFor(library.PathOf("Album")));
    }

    [Fact]
    public void ARereadUsesTheCacheUntilTheSheetChanges()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000 }.Build());
        var store = Store();

        var first = store.Get(library.PathOf("Album"));
        Assert.Same(first, store.Get(library.PathOf("Album")));

        System.Threading.Thread.Sleep(20);
        library.Write("Album/album.cue", Samples.SingleDigitIndex);

        var second = store.Get(library.PathOf("Album"));
        Assert.NotSame(first, second);
        Assert.NotNull(second);
        Assert.Equal(2, second.Boundaries.Count);
        Assert.NotEqual(first!.CueHash, second.CueHash);
    }
}
