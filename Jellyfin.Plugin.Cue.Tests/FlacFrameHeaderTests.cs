using System;
using Jellyfin.Plugin.Cue.Flac;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class FlacFrameHeaderTests
{
    [Fact]
    public void ReadsAFixedBlockSizeHeader()
    {
        byte[] header = [0xFF, 0xF8, 0xC9, 0x18, 0x07, 0x00];
        header[5] = FlacFrameHeader.Crc8(header[..5]);

        Assert.True(FlacFrameHeader.TryParse(header, out var parsed));
        Assert.Equal(6, parsed.Length);
        Assert.Equal(4096, parsed.BlockSize);
        Assert.Equal(44100, parsed.SampleRate);
        Assert.False(parsed.VariableBlockSize);
        Assert.Equal(7, parsed.CodedNumber);
        Assert.Equal(7L * 4096, parsed.StartSample);
    }

    [Fact]
    public void ReadsAVariableBlockSizeHeader()
    {
        byte[] header = [0xFF, 0xF9, 0xC9, 0x18, 0xC2, 0x80, 0x00];
        header[6] = FlacFrameHeader.Crc8(header[..6]);

        Assert.True(FlacFrameHeader.TryParse(header, out var parsed));
        Assert.True(parsed.VariableBlockSize);
        Assert.Equal(128, parsed.CodedNumber);
        Assert.Equal(128, parsed.StartSample);
    }

    [Fact]
    public void RenumberingShortensTheCodedNumberAndFixesTheCrc()
    {
        byte[] header = [0xFF, 0xF8, 0xC9, 0x18, 0xE0, 0xB5, 0xA7, 0x00];
        header[7] = FlacFrameHeader.Crc8(header[..7]);
        Assert.True(FlacFrameHeader.TryParse(header, out var parsed));
        Assert.Equal(3431, parsed.CodedNumber);
        Assert.Equal(3, parsed.NumberLength);

        var rewritten = new byte[FlacFrameHeader.MaxLength];
        var length = parsed.Renumber(header, 0, rewritten);

        Assert.Equal(6, length);
        Assert.True(FlacFrameHeader.TryParse(rewritten.AsSpan(0, length), out var again));
        Assert.Equal(0, again.CodedNumber);
        Assert.Equal(parsed.BlockSize, again.BlockSize);
        Assert.Equal(parsed.SampleRate, again.SampleRate);
        Assert.Equal(parsed.VariableBlockSize, again.VariableBlockSize);
    }

    [Fact]
    public void RenumberingKeepsAnExplicitBlockSizeAndSampleRate()
    {
        byte[] header = [0xFF, 0xF9, 0x7D, 0x18, 0xC2, 0x80, 0x0F, 0xFF, 0xAC, 0x44, 0x00];
        header[10] = FlacFrameHeader.Crc8(header[..10]);
        Assert.True(FlacFrameHeader.TryParse(header, out var parsed));
        Assert.Equal(4096, parsed.BlockSize);
        Assert.Equal(44100, parsed.SampleRate);

        var rewritten = new byte[FlacFrameHeader.MaxLength];
        var length = parsed.Renumber(header, 1, rewritten);

        Assert.Equal(header.Length - 1, length);
        Assert.True(FlacFrameHeader.TryParse(rewritten.AsSpan(0, length), out var again));
        Assert.Equal(1, again.CodedNumber);
        Assert.Equal(4096, again.BlockSize);
        Assert.Equal(44100, again.SampleRate);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(127, 1)]
    [InlineData(128, 2)]
    [InlineData(2047, 2)]
    [InlineData(2048, 3)]
    [InlineData(65535, 3)]
    [InlineData(65536, 4)]
    [InlineData(2097152, 5)]
    [InlineData(67108864, 6)]
    [InlineData(2147483648, 7)]
    public void ACodedNumberTakesAsManyBytesAsItNeeds(long value, int length) =>
        Assert.Equal(length, FlacFrameHeader.CodedNumberLength(value));

    [Fact]
    public void ABadCrcIsRejected()
    {
        byte[] header = [0xFF, 0xF8, 0xC9, 0x18, 0x07, 0x00];
        header[5] = (byte)(FlacFrameHeader.Crc8(header[..5]) ^ 0xFF);

        Assert.False(FlacFrameHeader.TryParse(header, out _));
    }

    [Fact]
    public void AMissingSyncIsRejected()
    {
        Assert.False(FlacFrameHeader.TryParse([0xFF, 0xF0, 0xC9, 0x18, 0x00, 0x00], out _));
        Assert.False(FlacFrameHeader.TryParse([0x00, 0x00, 0x00, 0x00, 0x00], out _));
        Assert.False(FlacFrameHeader.TryParse([0xFF], out _));
    }

    [Fact]
    public void ReservedFieldsAreRejected()
    {
        byte[] reservedBlockSize = [0xFF, 0xF8, 0x09, 0x18, 0x00, 0x00];
        reservedBlockSize[5] = FlacFrameHeader.Crc8(reservedBlockSize[..5]);
        Assert.False(FlacFrameHeader.TryParse(reservedBlockSize, out _));

        byte[] reservedSampleRate = [0xFF, 0xF8, 0xCF, 0x18, 0x00, 0x00];
        reservedSampleRate[5] = FlacFrameHeader.Crc8(reservedSampleRate[..5]);
        Assert.False(FlacFrameHeader.TryParse(reservedSampleRate, out _));
    }
}
