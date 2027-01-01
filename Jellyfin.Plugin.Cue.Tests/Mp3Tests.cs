using System;
using System.IO;
using Jellyfin.Plugin.Cue.Cue;
using Jellyfin.Plugin.Cue.Library;
using Jellyfin.Plugin.Cue.Mp3;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class Mp3Tests
{
    private static byte[] Frames()
    {
        // Three 128 kb/s stereo headers at 44.1 kHz, with one padding byte.
        var data = new byte[417 + 418 + 417];
        foreach (var offset in new[] { 0, 417, 835 })
        {
            data[offset] = 255;
            data[offset + 1] = 251;
            data[offset + 2] = offset == 417 ? (byte)146 : (byte)144;
        }

        return data;
    }

    [Fact]
    public void ScanRecognizesOnlyUnambiguousAlbums()
    {
        Assert.NotNull(CueDirectory.Match(["mix.MP3", "mix.cue"]));
        Assert.Null(CueDirectory.Match(["mix.mp3", "other.mp3", "mix.cue"]));
        Assert.Null(CueDirectory.Match(["mix.mp3", "mix.flac", "mix.cue"]));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(128, false)]
    public void ReservoirControlsTheWholeAlbum(int sideInfo, bool direct)
    {
        var data = Frames();
        data[417 + 5] = (byte)sideInfo;
        var index = Mp3Index.Read(new MemoryStream(data));
        Assert.NotNull(index);
        Assert.Equal(3456, index.Total);
        Assert.Equal(44100, index.Rate);
        var offsets = index.CopyOffsets([new CueTrackBoundary(1, 0, 1176), new CueTrackBoundary(2, 1176, 3456)]);
        Assert.Equal(direct, offsets != null);
        if (direct)
        {
            Assert.Equal(417, offsets![1176]);
            Assert.Equal(data.Length, offsets[3456]);
        }
    }

    [Fact]
    public void TruncatedAndMismatchedFilesRemainVisible()
    {
        var data = Frames();
        Assert.Null(Mp3Index.Read(new MemoryStream(data[..^1])));
        using var library = new TempLibrary();
        library.Write("Album/mix.cue", "FILE \"wrong.mp3\" MP3\n TRACK 01 AUDIO\n INDEX 01 00:00:00");
        library.WriteBytes("Album/mix.mp3", data);
        var store = new CueSheetStore(NullLogger<CueSheetStore>.Instance);
        Assert.Null(store.Get(library.PathOf("Album")));
    }
}
