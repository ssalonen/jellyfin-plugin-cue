using Jellyfin.Plugin.Cue.Library;
using Jellyfin.Plugin.Cue.Resolvers;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueImageFileIgnoreRuleTests
{
    private static CueSheetStore Store() => new(NullLogger<CueSheetStore>.Instance);

    private static FileSystemMetadata File(string path) => new() { FullName = path, IsDirectory = false };

    [Fact]
    public void TheImageFileOfASingleFileAlbumIsHidden()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        var flac = library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000 }.Build());
        var album = new MusicAlbum { Path = library.PathOf("Album") };

        Assert.True(new CueImageFileIgnoreRule(Store()).ShouldIgnore(File(flac), album));
    }

    [Fact]
    public void TheCueSheetItselfIsNeverHidden()
    {
        using var library = new TempLibrary();
        var cue = library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000 }.Build());
        var album = new MusicAlbum { Path = library.PathOf("Album") };

        Assert.False(new CueImageFileIgnoreRule(Store()).ShouldIgnore(File(cue), album));
    }

    [Fact]
    public void ADiscSubfolderKeepsItsAudioBecauseTheReconcilerNeverVisitsIt()
    {
        using var library = new TempLibrary();
        library.Write("Album/CD1/disc.cue", Samples.Simple);
        var first = library.WriteBytes("Album/CD1/disc.flac", new FlacBuilder { Frames = 3000 }.Build());
        library.Write("Album/CD2/disc.cue", Samples.Simple);
        library.WriteBytes("Album/CD2/disc.flac", new FlacBuilder { Frames = 3000 }.Build());

        var rule = new CueImageFileIgnoreRule(Store());
        var disc = new Folder { Path = library.PathOf("Album/CD1") };
        var album = new MusicAlbum { Path = library.PathOf("Album") };

        Assert.False(rule.ShouldIgnore(File(first), disc));
        Assert.False(rule.ShouldIgnore(File(first), album));
    }

    [Fact]
    public void ASheetTheParserRejectsKeepsItsAudio()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.MultiFile);
        var flac = library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000 }.Build());
        var album = new MusicAlbum { Path = library.PathOf("Album") };

        Assert.False(new CueImageFileIgnoreRule(Store()).ShouldIgnore(File(flac), album));
    }

    [Fact]
    public void AFolderThatCannotBeReadKeepsItsAudio()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        var flac = library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000 }.Build());
        var album = new MusicAlbum { Path = library.PathOf("Album") };

        var store = new Mock<CueSheetStore>(NullLogger<CueSheetStore>.Instance) { CallBase = true };
        store.Setup(s => s.Read(album.Path)).Returns(CueAlbumResult.FromReadFailure("Input/output error"));

        Assert.False(new CueImageFileIgnoreRule(store.Object).ShouldIgnore(File(flac), album));
    }

    [Fact]
    public void AFolderOutsideAMusicAlbumKeepsItsAudio()
    {
        using var library = new TempLibrary();
        library.Write("Audiobook/book.cue", Samples.Simple);
        var flac = library.WriteBytes("Audiobook/book.flac", new FlacBuilder { Frames = 3000 }.Build());

        var rule = new CueImageFileIgnoreRule(Store());

        Assert.False(rule.ShouldIgnore(File(flac), new Folder { Path = library.PathOf("Audiobook") }));
        Assert.False(rule.ShouldIgnore(File(flac), null));
    }

    [Fact]
    public void AnOrdinaryMultiTrackAlbumKeepsItsFiles()
    {
        using var library = new TempLibrary();
        var first = library.WriteBytes("Album/01.flac", new FlacBuilder { Frames = 2 }.Build());
        library.WriteBytes("Album/02.flac", new FlacBuilder { Frames = 2 }.Build());
        var album = new MusicAlbum { Path = library.PathOf("Album") };

        Assert.False(new CueImageFileIgnoreRule(Store()).ShouldIgnore(File(first), album));
    }

    [Fact]
    public void DirectoriesAreNeverHidden()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 3000 }.Build());

        var entry = new FileSystemMetadata { FullName = library.PathOf("Album"), IsDirectory = true };

        Assert.False(new CueImageFileIgnoreRule(Store()).ShouldIgnore(entry, new MusicAlbum { Path = library.Root }));
    }
}
