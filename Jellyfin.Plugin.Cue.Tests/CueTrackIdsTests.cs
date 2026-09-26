using Jellyfin.Plugin.Cue.Library;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueTrackIdsTests
{
    [Fact]
    public void TheSameFileAndTrackAlwaysGiveTheSameId()
    {
        Assert.Equal(
            CueTrackIds.TrackId("/media/Music/Album/album.flac", 3),
            CueTrackIds.TrackId("/media/Music/Album/album.flac", 3));
    }

    [Fact]
    public void DifferentTracksAndFilesGiveDifferentIds()
    {
        var first = CueTrackIds.TrackId("/media/Music/Album/album.flac", 3);

        Assert.NotEqual(first, CueTrackIds.TrackId("/media/Music/Album/album.flac", 4));
        Assert.NotEqual(first, CueTrackIds.TrackId("/media/Music/Other/album.flac", 3));
    }

    [Fact]
    public void TheIdIsNotEmpty()
    {
        Assert.NotEqual(System.Guid.Empty, CueTrackIds.TrackId("/media/Music/Album/album.flac", 1));
    }

    [Fact]
    public void SheetHashesFollowTheBytes()
    {
        var first = CueTrackIds.SheetHash("TITLE \"a\""u8);

        Assert.Equal(first, CueTrackIds.SheetHash("TITLE \"a\""u8));
        Assert.NotEqual(first, CueTrackIds.SheetHash("TITLE \"b\""u8));
        Assert.Equal(64, first.Length);
    }
}
