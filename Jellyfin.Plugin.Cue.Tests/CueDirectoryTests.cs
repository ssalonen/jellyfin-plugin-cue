using Jellyfin.Plugin.Cue.Library;
using Jellyfin.Plugin.Cue.Resolvers;
using MediaBrowser.Model.IO;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueDirectoryTests
{
    [Fact]
    public void OneCueAndOneFlacMatch()
    {
        var match = CueDirectory.Match(["album.cue", "album.flac", "album.log", "album.txt"]);

        Assert.NotNull(match);
        Assert.Equal("album.cue", match.Value.Cue);
        Assert.Equal("album.flac", match.Value.Audio);
    }

    [Fact]
    public void ExtensionCaseDoesNotMatter()
    {
        Assert.NotNull(CueDirectory.Match(["Album.CUE", "Album.FLAC"]));
    }

    [Theory]
    [InlineData((object)new[] { "album.flac" })]
    [InlineData((object)new[] { "album.cue" })]
    [InlineData((object)new[] { "album.cue", "01.flac", "02.flac" })]
    [InlineData((object)new[] { "disc1.cue", "disc2.cue", "album.flac" })]
    [InlineData((object)new string[0])]
    public void EverythingElseDoesNotMatch(string[] files)
    {
        Assert.Null(CueDirectory.Match(files));
    }

    [Fact]
    public void TheIgnoreRuleHidesTheImageFileOfASingleFileAlbum()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        var flac = library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 4 }.Build());

        var rule = new CueImageFileIgnoreRule();

        Assert.True(rule.ShouldIgnore(new FileSystemMetadata { FullName = flac, IsDirectory = false }, null));
        Assert.False(rule.ShouldIgnore(
            new FileSystemMetadata { FullName = library.PathOf("Album/album.cue"), IsDirectory = false },
            null));
    }

    [Fact]
    public void TheIgnoreRuleLeavesOrdinaryAlbumsAlone()
    {
        using var library = new TempLibrary();
        var first = library.WriteBytes("Album/01.flac", new FlacBuilder { Frames = 2 }.Build());
        library.WriteBytes("Album/02.flac", new FlacBuilder { Frames = 2 }.Build());

        var rule = new CueImageFileIgnoreRule();

        Assert.False(rule.ShouldIgnore(new FileSystemMetadata { FullName = first, IsDirectory = false }, null));
    }

    [Fact]
    public void TheIgnoreRuleNeverHidesDirectories()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 2 }.Build());

        var rule = new CueImageFileIgnoreRule();

        Assert.False(rule.ShouldIgnore(
            new FileSystemMetadata { FullName = library.PathOf("Album"), IsDirectory = true },
            null));
    }
}
