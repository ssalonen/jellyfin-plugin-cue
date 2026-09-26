using System;
using System.IO;
using Jellyfin.Plugin.Cue.Library;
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
    public void ScanningAnAlbumFolderFindsBothFiles()
    {
        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 4 }.Build());

        var scan = CueDirectory.Scan(library.PathOf("Album"));

        Assert.True(scan.IsAlbum);
        Assert.False(scan.Unreadable);
        Assert.Equal(library.PathOf("Album/album.flac"), scan.Audio);
    }

    [Fact]
    public void AMissingFolderIsNotAnAlbumAndIsNotAReadFailure()
    {
        using var library = new TempLibrary();

        var scan = CueDirectory.Scan(library.PathOf("Missing"));

        Assert.False(scan.IsAlbum);
        Assert.False(scan.Unreadable);
        Assert.False(CueDirectory.Scan(string.Empty).Unreadable);
    }

    [Fact]
    public void AFolderThatCannotBeListedIsReportedAsUnreadable()
    {
        if (Environment.IsPrivilegedProcess || OperatingSystem.IsWindows())
        {
            return;
        }

        using var library = new TempLibrary();
        library.Write("Album/album.cue", Samples.Simple);
        library.WriteBytes("Album/album.flac", new FlacBuilder { Frames = 4 }.Build());
        var directory = library.PathOf("Album");

        File.SetUnixFileMode(directory, UnixFileMode.None);
        try
        {
            var scan = CueDirectory.Scan(directory);

            Assert.True(scan.Unreadable);
            Assert.False(scan.IsAlbum);
        }
        finally
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
