using System.IO;
using Jellyfin.Plugin.Cue.Flac;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class FlacSlicerTests
{
    private static (MemoryStream Stream, FlacMetadata Metadata, FlacFrameIndex Index, FlacBuilder Builder) Open(bool seekTable)
    {
        var builder = new FlacBuilder { Frames = 64, WithSeekTable = seekTable };
        var bytes = builder.Build();
        var stream = new MemoryStream(bytes);
        var metadata = FlacReader.Read(stream)!;
        return (stream, metadata, new FlacFrameIndex(metadata, bytes.Length), builder);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FindsTheFrameHoldingASample(bool seekTable)
    {
        var (stream, _, index, builder) = Open(seekTable);
        using (stream)
        {
            foreach (var frame in new[] { 0, 1, 7, 8, 33, 63 })
            {
                var position = index.FrameContaining(stream, (frame * FlacBuilder.BlockSize) + 17);

                Assert.Equal((long)frame * FlacBuilder.BlockSize, position.StartSample);
                Assert.Equal(FlacBuilder.BlockSize, position.BlockSize);
                Assert.Equal(builder.AudioOffset + ((long)frame * builder.FrameLength), position.Offset);
            }
        }
    }

    [Fact]
    public void FindsTheFirstFrameAtOrAfterASample()
    {
        var (stream, _, index, builder) = Open(true);
        using (stream)
        {
            Assert.Equal(
                builder.AudioOffset + (5L * builder.FrameLength),
                index.FrameAtOrAfter(stream, 5 * FlacBuilder.BlockSize)!.Value.Offset);

            Assert.Equal(
                builder.AudioOffset + (6L * builder.FrameLength),
                index.FrameAtOrAfter(stream, (5 * FlacBuilder.BlockSize) + 1)!.Value.Offset);
        }
    }

    [Fact]
    public void AnInclusiveSliceCoversTheWholeTrack()
    {
        var (stream, metadata, index, builder) = Open(true);
        using (stream)
        {
            var start = (4 * FlacBuilder.BlockSize) + 100;
            var end = (9 * FlacBuilder.BlockSize) - 100;

            var plan = FlacSlicer.Plan(stream, index, metadata.StreamInfo.TotalSamples, start, end, FlacSliceMode.Inclusive);

            Assert.Equal(builder.AudioOffset + (4L * builder.FrameLength), plan.StartOffset);
            Assert.Equal(builder.AudioOffset + (9L * builder.FrameLength), plan.EndOffset);
            Assert.Equal(4L * FlacBuilder.BlockSize, plan.StartSample);
            Assert.Equal(5L * FlacBuilder.BlockSize, plan.SampleCount);
            Assert.True(plan.StartSample <= start);
            Assert.True(plan.StartSample + plan.SampleCount >= end);
        }
    }

    [Fact]
    public void AnExclusiveSliceStaysInsideTheTrack()
    {
        var (stream, metadata, index, builder) = Open(true);
        using (stream)
        {
            var start = (4 * FlacBuilder.BlockSize) + 100;
            var end = (9 * FlacBuilder.BlockSize) - 100;

            var plan = FlacSlicer.Plan(stream, index, metadata.StreamInfo.TotalSamples, start, end, FlacSliceMode.Exclusive);

            Assert.Equal(builder.AudioOffset + (5L * builder.FrameLength), plan.StartOffset);
            Assert.Equal(builder.AudioOffset + (8L * builder.FrameLength), plan.EndOffset);
            Assert.True(plan.StartSample >= start);
            Assert.True(plan.StartSample + plan.SampleCount <= end);
        }
    }

    [Fact]
    public void TheLastTrackRunsToTheEndOfTheFile()
    {
        var (stream, metadata, index, _) = Open(true);
        using (stream)
        {
            var total = metadata.StreamInfo.TotalSamples;

            var plan = FlacSlicer.Plan(stream, index, total, 60 * FlacBuilder.BlockSize, total, FlacSliceMode.Inclusive);

            Assert.Equal(stream.Length, plan.EndOffset);
            Assert.Equal(4L * FlacBuilder.BlockSize, plan.SampleCount);
        }
    }

    [Fact]
    public void TheSlicedStreamIsTheHeaderFollowedByTheFrameBytes()
    {
        var builder = new FlacBuilder { Frames = 64, WithSeekTable = true };
        var bytes = builder.Build();
        var stream = new MemoryStream(bytes);
        var metadata = FlacReader.Read(stream)!;
        var index = new FlacFrameIndex(metadata, bytes.Length);

        var plan = FlacSlicer.Plan(
            stream,
            index,
            metadata.StreamInfo.TotalSamples,
            10 * FlacBuilder.BlockSize,
            12 * FlacBuilder.BlockSize,
            FlacSliceMode.Inclusive);

        var header = FlacSlicer.BuildHeader(metadata.StreamInfo, plan.SampleCount);
        using var slice = new FlacSliceStream(header, stream, plan);
        using var copy = new MemoryStream();
        slice.CopyTo(copy);
        var produced = copy.ToArray();

        Assert.Equal(header.Length + (2 * builder.FrameLength), slice.Length);
        Assert.Equal(slice.Length, produced.Length);
        Assert.Equal(header, produced[..header.Length]);
        Assert.Equal(
            bytes[(int)plan.StartOffset..(int)plan.EndOffset],
            produced[header.Length..]);

        using var parsed = new MemoryStream(produced);
        var reread = FlacReader.Read(parsed);
        Assert.NotNull(reread);
        Assert.Equal(2L * FlacBuilder.BlockSize, reread.StreamInfo.TotalSamples);
    }

    [Fact]
    public void TheSlicedStreamSeeksAndReadsPartially()
    {
        var builder = new FlacBuilder { Frames = 32 };
        var bytes = builder.Build();
        var stream = new MemoryStream(bytes);
        var metadata = FlacReader.Read(stream)!;
        var index = new FlacFrameIndex(metadata, bytes.Length);
        var plan = FlacSlicer.Plan(
            stream,
            index,
            metadata.StreamInfo.TotalSamples,
            4 * FlacBuilder.BlockSize,
            6 * FlacBuilder.BlockSize,
            FlacSliceMode.Inclusive);

        var header = FlacSlicer.BuildHeader(metadata.StreamInfo, plan.SampleCount);
        using var slice = new FlacSliceStream(header, stream, plan);

        slice.Seek(header.Length, SeekOrigin.Begin);
        var buffer = new byte[16];
        var read = slice.Read(buffer, 0, buffer.Length);

        Assert.Equal(16, read);
        Assert.Equal(bytes[(int)plan.StartOffset..((int)plan.StartOffset + 16)], buffer);

        slice.Seek(0, SeekOrigin.End);
        Assert.Equal(0, slice.Read(buffer, 0, buffer.Length));
    }
}
