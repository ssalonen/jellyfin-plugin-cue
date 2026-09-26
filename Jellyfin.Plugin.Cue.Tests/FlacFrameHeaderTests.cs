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
