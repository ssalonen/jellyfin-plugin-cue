using System.Text;
using Jellyfin.Plugin.Cue.Cue;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class CueTextReaderTests
{
    private const string Japanese = """
        PERFORMER "山下達郎"
        TITLE "フォー・ユー"
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            TITLE "スパークル"
            INDEX 01 00:00:00
        """;

    public CueTextReaderTests() => CueTextReader.RegisterCodePages();

    [Fact]
    public void AsciiIsReadAsAscii()
    {
        var (text, encoding) = CueTextReader.Read(Encoding.ASCII.GetBytes(Samples.Simple), null, null);

        Assert.Equal("us-ascii", encoding);
        Assert.Equal(Samples.Simple, text);
    }

    [Fact]
    public void Utf8WithABomIsReadAndTheBomIsDropped()
    {
        var bytes = new UTF8Encoding(true).GetPreamble();
        var body = Encoding.UTF8.GetBytes(Samples.Polish);
        var all = new byte[bytes.Length + body.Length];
        bytes.CopyTo(all, 0);
        body.CopyTo(all, bytes.Length);

        var (text, encoding) = CueTextReader.Read(all, null, null);

        Assert.Equal("utf-8", encoding);
        Assert.Equal(Samples.Polish, text);
        Assert.StartsWith("REM DATE", text, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Utf8WithoutABomIsDetected()
    {
        var (text, encoding) = CueTextReader.Read(new UTF8Encoding(false).GetBytes(Samples.Polish), null, null);

        Assert.Equal("utf-8", encoding);
        Assert.Equal(Samples.Polish, text);
    }

    [Fact]
    public void Cp1250IsDetectedForPolishText()
    {
        var bytes = Encoding.GetEncoding("windows-1250").GetBytes(Samples.Polish);

        var (text, encoding) = CueTextReader.Read(bytes, null, null);

        Assert.Equal("windows-1250", encoding);
        Assert.Equal(Samples.Polish, text);
    }

    [Fact]
    public void ShiftJisRoundTripsWhenItIsTheConfiguredFallback()
    {
        var bytes = Encoding.GetEncoding("shift_jis").GetBytes(Japanese);

        var (text, encoding) = CueTextReader.Read(bytes, null, "shift_jis");

        Assert.Equal("shift_jis", encoding);
        Assert.Equal(Japanese, text);
    }

    [Fact]
    public void ShiftJisIsReachedByDetectionWhenNothingElseFits()
    {
        var bytes = Encoding.GetEncoding("shift_jis").GetBytes(Japanese);

        var (text, _) = CueTextReader.Read(bytes, null, null);

        Assert.Equal(Japanese, text);
    }

    [Fact]
    public void ForcedEncodingSkipsDetection()
    {
        var bytes = Encoding.GetEncoding("windows-1250").GetBytes(Samples.Polish);

        var (text, encoding) = CueTextReader.Read(bytes, "windows-1252", null);

        Assert.Equal("windows-1252", encoding);
        Assert.NotEqual(Samples.Polish, text);
    }

    [Fact]
    public void ACodePageNumberIsAcceptedAsAnEncodingName()
    {
        var bytes = Encoding.GetEncoding("windows-1250").GetBytes(Samples.Polish);

        var (text, encoding) = CueTextReader.Read(bytes, "1250", null);

        Assert.Equal("windows-1250", encoding);
        Assert.Equal(Samples.Polish, text);
    }

    [Fact]
    public void ANonUtf8SheetStillParses()
    {
        var bytes = Encoding.GetEncoding("windows-1250").GetBytes(Samples.Polish);
        var (text, _) = CueTextReader.Read(bytes, null, null);

        var result = CueSheetParser.Parse(text);

        Assert.True(result.Success);
        Assert.Equal("Spalam się", result.Sheet.Title);
        Assert.Equal("Śmieciarze", result.Sheet.Tracks[0].Title);
        Assert.Equal("Zażółć gęślą jaźń", result.Sheet.Tracks[1].Title);
    }
}
