using System.Linq;
using Jellyfin.Plugin.Cue.Cue;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueSheetParserTests
{
    [Fact]
    public void ReadsDiscAndTrackFields()
    {
        var result = CueSheetParser.Parse(Samples.Simple);

        Assert.True(result.Success);
        Assert.Equal("The Dark Side of the Moon", result.Sheet.Title);
        Assert.Equal("Pink Floyd", result.Sheet.Performer);
        Assert.Equal("Progressive Rock", result.Sheet.Genre);
        Assert.Equal(1973, result.Sheet.Year);
        Assert.Equal(1, result.Sheet.DiscNumber);
        Assert.Equal("The Dark Side of the Moon.wav", result.Sheet.FileName);
        Assert.Equal("WAVE", result.Sheet.FileType);
        Assert.Equal(3, result.Sheet.Tracks.Count);
        Assert.Equal(["Speak to Me", "Breathe", "On the Run"], result.Sheet.Tracks.Select(t => t.Title));
    }

    [Fact]
    public void CrLfAndTabsAreAccepted()
    {
        var result = CueSheetParser.Parse(Samples.Simple.Replace("\n", "\r\n", System.StringComparison.Ordinal).Replace("  TRACK", "\tTRACK", System.StringComparison.Ordinal));

        Assert.True(result.Success);
        Assert.Equal(3, result.Sheet.Tracks.Count);
    }

    [Fact]
    public void TimecodesBecomeCdFrames()
    {
        var result = CueSheetParser.Parse(Samples.Simple);

        Assert.True(result.Success);
        Assert.Equal(0, result.Sheet.Tracks[0].StartFrames);
        Assert.Equal(((1 * 60) + 5) * 75 + 25, result.Sheet.Tracks[1].StartFrames);
        Assert.Equal(((3 * 60) + 54) * 75 + 11, result.Sheet.Tracks[2].StartFrames);
    }

    [Fact]
    public void TitleAfterTheFirstTrackIsTrackLevel()
    {
        var result = CueSheetParser.Parse(Samples.TitleAfterFirstTrack);

        Assert.True(result.Success);
        Assert.Null(result.Sheet.Title);
        Assert.Null(result.Sheet.Performer);
        Assert.Equal("Track title, not the disc title", result.Sheet.Tracks[0].Title);
        Assert.Equal("Track performer", result.Sheet.Tracks[0].Performer);
    }

    [Fact]
    public void SingleDigitIndexIsParsed()
    {
        var result = CueSheetParser.Parse(Samples.SingleDigitIndex);

        Assert.True(result.Success);
        Assert.Equal(0, result.Sheet.Tracks[0].StartFrames);
        Assert.Equal(30 * 75, result.Sheet.Tracks[1].StartFrames);
    }

    [Fact]
    public void PregapIsKeptSeparateFromTheStart()
    {
        var result = CueSheetParser.Parse(Samples.Pregap);

        Assert.True(result.Success);
        Assert.Equal(0, result.Sheet.Tracks[0].PregapFrames);
        Assert.Equal(33, result.Sheet.Tracks[0].StartFrames);
        Assert.Equal(60 * 75, result.Sheet.Tracks[1].PregapFrames);
        Assert.Equal((60 * 75) + 37, result.Sheet.Tracks[1].StartFrames);
        Assert.Null(result.Sheet.Tracks[2].PregapFrames);
    }

    [Fact]
    public void DataTracksAreKeptButMarked()
    {
        var result = CueSheetParser.Parse(Samples.MixedMode);

        Assert.True(result.Success);
        Assert.True(result.Sheet.Tracks[0].IsAudio);
        Assert.False(result.Sheet.Tracks[1].IsAudio);
        Assert.Contains(result.Warnings, w => w.Contains("MODE1/2352", System.StringComparison.Ordinal));
    }

    [Fact]
    public void IgnorableDirectivesDoNotStopTheParse()
    {
        var result = CueSheetParser.Parse(Samples.Noisy);

        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        Assert.Equal("0123456789012", result.Sheet.Catalog);
        Assert.Equal("GBAAA0000001", result.Sheet.Tracks[0].Isrc);
        Assert.Equal("Someone", result.Sheet.Tracks[0].SongWriter);
        Assert.Equal("-7.89 dB", result.Sheet.Remarks["REPLAYGAIN_ALBUM_GAIN"]);
        Assert.Equal("-8.01 dB", result.Sheet.Tracks[0].Remarks["REPLAYGAIN_TRACK_GAIN"]);
    }

    [Theory]
    [InlineData(nameof(Samples.MultiFile))]
    [InlineData(nameof(Samples.NoIndex))]
    [InlineData(nameof(Samples.BadTimecode))]
    [InlineData(nameof(Samples.NoFile))]
    [InlineData(nameof(Samples.BinaryOnly))]
    [InlineData(nameof(Samples.BackwardsTracks))]
    public void MalformedSheetsAreRejectedWithoutThrowing(string sample)
    {
        var text = typeof(Samples).GetField(sample)!.GetValue(null) as string;
        var result = CueSheetParser.Parse(text!);

        Assert.False(result.Success);
        Assert.Null(result.Sheet);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void GarbageIsRejectedWithoutThrowing()
    {
        var result = CueSheetParser.Parse("\u0000\u0001 not a cue sheet at all \n\n ???");

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void EmptyInputIsRejected()
    {
        Assert.False(CueSheetParser.Parse(string.Empty).Success);
    }

    [Theory]
    [InlineData("00:00:00", 0)]
    [InlineData("00:00:74", 74)]
    [InlineData("01:00:00", 4500)]
    [InlineData("100:00:00", 450000)]
    public void TimecodesParse(string value, int expected)
    {
        Assert.True(CueSheetParser.TryParseTimecode(value, out var frames));
        Assert.Equal(expected, frames);
    }

    [Theory]
    [InlineData("00:60:00")]
    [InlineData("00:00:75")]
    [InlineData("0:0:0")]
    [InlineData("00-00-00")]
    [InlineData("")]
    public void BadTimecodesAreRejected(string value)
    {
        Assert.False(CueSheetParser.TryParseTimecode(value, out _));
    }
}
