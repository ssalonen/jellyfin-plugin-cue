using System.IO;
using Jellyfin.Plugin.Cue.Flac;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class FlacReaderTests
{
    [Fact]
    public void ReadsStreamInfo()
    {
        var builder = new FlacBuilder { Frames = 16 };
        using var stream = new MemoryStream(builder.Build());

        var metadata = FlacReader.Read(stream);

        Assert.NotNull(metadata);
        Assert.Equal(44100, metadata.StreamInfo.SampleRate);
        Assert.Equal(2, metadata.StreamInfo.Channels);
        Assert.Equal(16, metadata.StreamInfo.BitsPerSample);
        Assert.Equal(builder.TotalSamples, metadata.StreamInfo.TotalSamples);
        Assert.Equal(FlacBuilder.BlockSize, metadata.StreamInfo.MinBlockSize);
        Assert.True(metadata.StreamInfo.HasFixedBlockSize);
        Assert.Equal(builder.AudioOffset, metadata.AudioOffset);
    }

    [Fact]
    public void ReadsTheSeekTable()
    {
        var builder = new FlacBuilder { Frames = 32, WithSeekTable = true };
        using var stream = new MemoryStream(builder.Build());

        var metadata = FlacReader.Read(stream);

        Assert.NotNull(metadata);
        Assert.Equal(4, metadata.SeekPoints.Count);
        Assert.Equal(0, metadata.SeekPoints[0].SampleNumber);
        Assert.Equal(8L * FlacBuilder.BlockSize, metadata.SeekPoints[1].SampleNumber);
    }

    [Fact]
    public void ReadsTheEmbeddedCueSheetTag()
    {
        var builder = new FlacBuilder { Frames = 8, CueSheetTag = Samples.Simple };
        using var stream = new MemoryStream(builder.Build());

        var metadata = FlacReader.Read(stream);

        Assert.NotNull(metadata);
        Assert.Equal(Samples.Simple, metadata.EmbeddedCueSheetText);
    }

    [Fact]
    public void NonFlacBytesReturnNull()
    {
        using var stream = new MemoryStream("ID3\u0004not a flac file at all"u8.ToArray());

        Assert.Null(FlacReader.Read(stream));
    }

    [Fact]
    public void TruncatedFilesReturnNullInsteadOfThrowing()
    {
        var bytes = new FlacBuilder { Frames = 4 }.Build();
        using var stream = new MemoryStream(bytes[..12]);

        Assert.Null(FlacReader.Read(stream));
    }

    [Fact]
    public void TheSyntheticHeaderKeepsEverythingButTheSampleCountAndSignature()
    {
        var builder = new FlacBuilder { Frames = 8 };
        using var stream = new MemoryStream(builder.Build());
        var metadata = FlacReader.Read(stream)!;

        var header = FlacSlicer.BuildHeader(metadata.StreamInfo, 12345);

        Assert.Equal(FlacSlicer.HeaderLength, header.Length);
        Assert.Equal("fLaC"u8.ToArray(), header[..4]);
        Assert.Equal(0x80, header[4]);
        Assert.Equal(FlacStreamInfo.BlockLength, header[7]);

        using var sliced = new MemoryStream(header);
        var reread = FlacReader.Read(sliced);
        Assert.NotNull(reread);
        Assert.Equal(12345, reread.StreamInfo.TotalSamples);
        Assert.Equal(44100, reread.StreamInfo.SampleRate);
        Assert.Equal(2, reread.StreamInfo.Channels);
        Assert.Equal(16, reread.StreamInfo.BitsPerSample);
    }
}
