using System;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Plugin.Cue.Flac;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class FlacSliceLayoutTests
{
    private const int Frames = 300;
    private const int FirstFrame = 200;
    private const int LastFrame = 260;

    [Fact]
    public void TheServedSliceStartsAtFrameZero()
    {
        var served = Serve(out _);

        Assert.Equal(0, ReadFrames(served)[0].Number);
    }

    [Fact]
    public void EveryFrameIsRenumberedAndKeepsItsAudio()
    {
        var served = Serve(out var source);
        var original = ReadFrames(source, source.AudioStart(FirstFrame), source.AudioStart(LastFrame));

        var frames = ReadFrames(served);

        Assert.Equal(LastFrame - FirstFrame, frames.Count);
        for (var i = 0; i < frames.Count; i++)
        {
            Assert.Equal(i, frames[i].Number);
            Assert.Equal(original[i].Body, frames[i].Body);
        }
    }

    [Fact]
    public void TheHeaderClaimsTheSampleCountTheFramesCarry()
    {
        var served = Serve(out _);

        using var stream = new MemoryStream(served);
        var metadata = FlacReader.Read(stream);

        Assert.NotNull(metadata);
        Assert.Equal((long)(LastFrame - FirstFrame) * FlacBuilder.BlockSize, metadata.StreamInfo.TotalSamples);
    }

    [Fact]
    public void ReadingInSmallChunksGivesTheSameBytes()
    {
        var whole = Serve(out _);
        var piecemeal = Serve(out _, 7);

        Assert.Equal(whole, piecemeal);
    }

    [Fact]
    public void SeekingIntoTheStreamLandsOnTheSameBytes()
    {
        var whole = Serve(out var source);
        var plan = Plan(source);
        using var stream = new MemoryStream(source.Bytes);
        var layout = FlacSliceLayout.Build(stream, plan);
        using var slice = new FlacSliceStream(Header(source, plan), stream, plan, layout);

        var offset = whole.Length / 3;
        slice.Seek(offset, SeekOrigin.Begin);
        var buffer = new byte[512];
        var read = slice.Read(buffer, 0, buffer.Length);

        Assert.Equal(512, read);
        Assert.Equal(whole[offset..(offset + 512)], buffer);
    }

    [Fact]
    public void TheLastTrackRunsToTheEndOfTheFile()
    {
        var source = new Source(FirstFrame, Frames);
        var plan = Plan(source);
        using var stream = new MemoryStream(source.Bytes);
        var layout = FlacSliceLayout.Build(stream, plan);

        Assert.NotNull(layout);
        Assert.Equal(Frames - FirstFrame, layout.FrameCount);
        Assert.Equal(source.Bytes.Length, plan.EndOffset);
    }

    [Fact]
    public void ASliceThatStartsAtTheFirstFrameChangesNothing()
    {
        var source = new Source(0, 4);
        var plan = Plan(source);
        using var stream = new MemoryStream(source.Bytes);

        var layout = FlacSliceLayout.Build(stream, plan);

        Assert.NotNull(layout);
        Assert.Equal(plan.ByteCount, layout.Length);
    }

    private static byte[] Serve(out Source source, int chunk = 0)
    {
        source = new Source(FirstFrame, LastFrame);
        var plan = Plan(source);
        using var stream = new MemoryStream(source.Bytes);
        var layout = FlacSliceLayout.Build(stream, plan);
        Assert.NotNull(layout);

        using var slice = new FlacSliceStream(Header(source, plan), stream, plan, layout);
        using var copy = new MemoryStream();
        if (chunk == 0)
        {
            slice.CopyTo(copy);
        }
        else
        {
            var buffer = new byte[chunk];
            int read;
            while ((read = slice.Read(buffer, 0, buffer.Length)) > 0)
            {
                copy.Write(buffer, 0, read);
            }
        }

        Assert.Equal(slice.Length, copy.Length);
        return copy.ToArray();
    }

    private static FlacSlicePlan Plan(Source source)
    {
        using var stream = new MemoryStream(source.Bytes);
        var index = new FlacFrameIndex(source.Metadata, source.Bytes.Length);
        return FlacSlicer.Plan(
            stream,
            index,
            source.Metadata.StreamInfo.TotalSamples,
            (long)source.First * FlacBuilder.BlockSize,
            (long)source.Last * FlacBuilder.BlockSize,
            FlacSliceMode.Inclusive);
    }

    private static byte[] Header(Source source, FlacSlicePlan plan) =>
        FlacSlicer.BuildHeader(source.Metadata.StreamInfo, plan.SampleCount);

    private static List<(long Number, byte[] Body)> ReadFrames(byte[] served)
    {
        using var stream = new MemoryStream(served);
        var metadata = FlacReader.Read(stream)!;
        return ReadFrames(served, metadata.AudioOffset, served.Length);
    }

    private static List<(long Number, byte[] Body)> ReadFrames(byte[] data, long from, long to)
    {
        var frames = new List<(long Number, byte[] Body)>();
        var position = (int)from;
        while (position < to)
        {
            Assert.True(FlacFrameHeader.TryParse(data.AsSpan(position), out var header));
            var length = header.Length + FlacBuilder.PayloadLength + 2;
            var stored = (ushort)((data[position + length - 2] << 8) | data[position + length - 1]);
            Assert.Equal(FlacCrc16.Compute(data.AsSpan(position, length - 2)), stored);
            frames.Add((header.CodedNumber, data[(position + header.Length)..(position + length - 2)]));
            position += length;
        }

        Assert.Equal(to, position);
        return frames;
    }

    private static List<(long Number, byte[] Body)> ReadFrames(Source source, long from, long to) =>
        ReadFrames(source.Bytes, from, to);

    private sealed class Source
    {
        public Source(int first, int last)
        {
            First = first;
            Last = last;
            var builder = new FlacBuilder { Frames = Frames, WithSeekTable = true };
            Bytes = builder.Build();
            using var stream = new MemoryStream(Bytes);
            Metadata = FlacReader.Read(stream)!;
        }

        public byte[] Bytes { get; }

        public FlacMetadata Metadata { get; }

        public int First { get; }

        public int Last { get; }

        public long AudioStart(int frame)
        {
            var position = Metadata.AudioOffset;
            for (var i = 0; i < frame; i++)
            {
                Assert.True(FlacFrameHeader.TryParse(Bytes.AsSpan((int)position), out var header));
                position += header.Length + FlacBuilder.PayloadLength + 2;
            }

            return position;
        }
    }
}
