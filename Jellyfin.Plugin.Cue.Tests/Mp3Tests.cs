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

    [Fact]
    public void CopiesReservoirAndRoundsOutwardAtCuts()
    {
        var data = Frames();
        data[416] = 123;
        data[417 + 5] = 128;
        using var source = new MemoryStream(data);
        var index = Mp3Index.Read(source);
        Assert.NotNull(index);
        Assert.Equal(3456, index.Total);
        Assert.Equal(44100, index.Rate);
        var slices = index.Plan(source, [new CueTrackBoundary(1, 0, 2352), new CueTrackBoundary(2, 2352, 3456)]);
        var second = slices[2352];
        Assert.Equal(417, second.Range.StartOffset);
        Assert.Equal(data.Length, second.Range.EndOffset);
        Assert.Equal(123, second.Prefix[^1]);
        Assert.Equal("Xing"u8.ToArray(), second.Prefix[36..40]);
        Assert.Equal(1104, second.Range.SampleCount);
    }

    [Theory]
    [InlineData(0x64)]
    [InlineData(0xc4)]
    public void PrefixMatchesOriginalModeAndSetsExactDelayAndPadding(int mode)
    {
        var data = Frames();
        data[3] = data[420] = data[838] = (byte)mode;
        using var source = new MemoryStream(data);
        var index = Mp3Index.Read(source)!;
        var prefix = index.Plan(source, [new CueTrackBoundary(1, 0, 1176)])[0].Prefix;

        Assert.Equal(mode, prefix[3]);
        Assert.Equal(mode, prefix[(prefix.Length / 2) + 3]);
        var gap = (mode == 0xc4 ? 21 : 36) + 120 + 21;
        Assert.Equal("LAME"u8.ToArray(), prefix[(gap - 21)..(gap - 17)]);
        Assert.Equal(1152 - 529, (prefix[gap] << 4) + (prefix[gap + 1] >> 4));
        Assert.Equal(2304 - 1176 + 529, ((prefix[gap + 1] & 15) << 8) + prefix[gap + 2]);
    }

    [Theory]
    [InlineData(-294)]
    [InlineData(0)]
    [InlineData(294)]
    public void TaggedJoinRestartsDecoderAndSnapsWithinHalfACueFrame(int delta)
    {
        var frames = Frames();
        frames[^1] = 123;
        var tag = frames[..417];
        "Xing"u8.CopyTo(tag.AsSpan(36));
        byte[] data = [.. frames, .. tag, .. frames];
        using var source = new MemoryStream(data);
        var index = Mp3Index.Read(source)!;
        Assert.Equal(6912, index.Total);
        var cut = 3456 + delta;
        var tracks = index.Align([new CueTrackBoundary(1, 0, cut), new CueTrackBoundary(2, cut, index.Total)])!;
        Assert.Equal(3456, tracks[0].EndSample);
        Assert.Equal(3456, tracks[1].StartSample);
        var slices = index.Plan(source, tracks);
        Assert.Equal(frames.Length, slices[0].Range.EndOffset);
        Assert.Equal(frames.Length + tag.Length, slices[3456].Range.StartOffset);
        Assert.Equal(0, slices[3456].Prefix[^1]);
    }

    [Fact]
    public void RejectsUnalignedInternalHeadersAndTruncatedId3()
    {
        byte[] id3 = [.. "ID3"u8, 3, 0, 0, 0, 0, 0, 1, 0];
        using var source = new MemoryStream([.. Frames(), .. id3, .. Frames()]);
        var index = Mp3Index.Read(source)!;
        Assert.Null(index.Align([new CueTrackBoundary(1, 0, index.Total)]));
        Assert.Null(index.Align([new CueTrackBoundary(1, 0, 3751), new CueTrackBoundary(2, 3751, index.Total)]));
        using var broken = new MemoryStream([.. Frames(), .. id3[..^1]]);
        Assert.Null(Mp3Index.Read(broken));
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
