using Jellyfin.Plugin.Cue.Cue;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueTimelineTests
{
    private const int Rate = 44100;

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    [InlineData(88200)]
    [InlineData(96000)]
    [InlineData(176400)]
    [InlineData(192000)]
    public void FrameConversionIsExactForStandardRates(int rate)
    {
        Assert.Equal(rate / 75 * 3000L, CueTimeline.FramesToSamples(3000, rate));
        Assert.Equal(0, CueTimeline.FramesToSamples(0, rate));
    }

    [Fact]
    public void TracksRunBackToBackAndTheLastOneReachesTheEnd()
    {
        var sheet = CueSheetParser.Parse(Samples.Simple).Sheet!;
        var total = 45L * 60 * Rate;

        var boundaries = CueTimeline.Resolve(sheet, Rate, total, CuePregapPolicy.AppendToPrevious);

        Assert.Equal(3, boundaries.Count);
        Assert.Equal(0, boundaries[0].StartSample);
        Assert.Equal(boundaries[0].EndSample, boundaries[1].StartSample);
        Assert.Equal(boundaries[1].EndSample, boundaries[2].StartSample);
        Assert.Equal(total, boundaries[2].EndSample);
    }

    [Fact]
    public void TrackOneAlwaysStartsAtSampleZeroSoHiddenAudioSurvives()
    {
        var sheet = CueSheetParser.Parse(Samples.Pregap).Sheet!;

        var boundaries = CueTimeline.Resolve(sheet, Rate, 200L * Rate, CuePregapPolicy.AppendToPrevious);

        Assert.Equal(0, boundaries[0].StartSample);
    }

    [Fact]
    public void AppendToPreviousKeepsThePregapOnTheEarlierTrack()
    {
        var sheet = CueSheetParser.Parse(Samples.Pregap).Sheet!;

        var boundaries = CueTimeline.Resolve(sheet, Rate, 200L * Rate, CuePregapPolicy.AppendToPrevious);

        Assert.Equal(CueTimeline.FramesToSamples((60 * 75) + 37, Rate), boundaries[0].EndSample);
        Assert.Equal(boundaries[0].EndSample, boundaries[1].StartSample);
    }

    [Fact]
    public void PrependToNextMovesThePregapForward()
    {
        var sheet = CueSheetParser.Parse(Samples.Pregap).Sheet!;

        var boundaries = CueTimeline.Resolve(sheet, Rate, 200L * Rate, CuePregapPolicy.PrependToNext);

        Assert.Equal(CueTimeline.FramesToSamples(60 * 75, Rate), boundaries[0].EndSample);
        Assert.Equal(boundaries[0].EndSample, boundaries[1].StartSample);
    }

    [Fact]
    public void DiscardLeavesAGapBetweenTheTracks()
    {
        var sheet = CueSheetParser.Parse(Samples.Pregap).Sheet!;

        var boundaries = CueTimeline.Resolve(sheet, Rate, 200L * Rate, CuePregapPolicy.Discard);

        Assert.Equal(CueTimeline.FramesToSamples(60 * 75, Rate), boundaries[0].EndSample);
        Assert.Equal(CueTimeline.FramesToSamples((60 * 75) + 37, Rate), boundaries[1].StartSample);
        Assert.True(boundaries[1].StartSample > boundaries[0].EndSample);
    }

    [Fact]
    public void ADataTrackEndsTheAudioTrackInFrontOfItAndIsNotEmitted()
    {
        var sheet = CueSheetParser.Parse(Samples.MixedMode).Sheet!;

        var boundaries = CueTimeline.Resolve(sheet, Rate, 60L * Rate, CuePregapPolicy.AppendToPrevious);

        Assert.Single(boundaries);
        Assert.Equal(1, boundaries[0].Number);
        Assert.Equal(30L * Rate, boundaries[0].EndSample);
    }

    [Fact]
    public void TracksPastTheEndOfTheFileAreDropped()
    {
        var sheet = CueSheetParser.Parse(Samples.Simple).Sheet!;

        var boundaries = CueTimeline.Resolve(sheet, Rate, 90L * Rate, CuePregapPolicy.AppendToPrevious);

        Assert.Equal(2, boundaries.Count);
        Assert.Equal(90L * Rate, boundaries[^1].EndSample);
    }
}
