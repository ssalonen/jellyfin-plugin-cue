namespace Jellyfin.Plugin.Cue.Tests;

internal static class Samples
{
    public const string Simple = """
        REM GENRE Progressive Rock
        REM DATE 1973
        REM DISCNUMBER 1
        PERFORMER "Pink Floyd"
        TITLE "The Dark Side of the Moon"
        FILE "The Dark Side of the Moon.wav" WAVE
          TRACK 01 AUDIO
            TITLE "Speak to Me"
            PERFORMER "Pink Floyd"
            INDEX 01 00:00:00
          TRACK 02 AUDIO
            TITLE "Breathe"
            INDEX 01 01:05:25
          TRACK 03 AUDIO
            TITLE "On the Run"
            INDEX 01 03:54:11
        """;

    public const string Pregap = """
        PERFORMER "Some Artist"
        TITLE "Gapless"
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            TITLE "Hidden"
            INDEX 00 00:00:00
            INDEX 01 00:00:33
          TRACK 02 AUDIO
            TITLE "Second"
            INDEX 00 01:00:00
            INDEX 01 01:00:37
          TRACK 03 AUDIO
            TITLE "Third"
            INDEX 01 02:00:00
        """;

    public const string SingleDigitIndex = """
        TITLE "Odd"
        FILE "image.flac" WAVE
          TRACK 1 AUDIO
            TITLE "First"
            INDEX 1 00:00:00
          TRACK 2 AUDIO
            TITLE "Second"
            INDEX 1 00:30:00
        """;

    public const string TitleAfterFirstTrack = """
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            TITLE "Track title, not the disc title"
            PERFORMER "Track performer"
            INDEX 01 00:00:00
          TRACK 02 AUDIO
            TITLE "Second"
            INDEX 01 00:30:00
        """;

    public const string MixedMode = """
        TITLE "Enhanced CD"
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            TITLE "Song"
            INDEX 01 00:00:00
          TRACK 02 MODE1/2352
            INDEX 01 00:30:00
        """;

    public const string Noisy = """
        CATALOG 0123456789012
        CDTEXTFILE "disc.cdt"
        REM COMMENT "ExactAudioCopy v1.6"
        REM REPLAYGAIN_ALBUM_GAIN -7.89 dB
        PERFORMER "Artist"
        TITLE "Album"
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            ISRC GBAAA0000001
            FLAGS DCP PRE
            SONGWRITER "Someone"
            REM REPLAYGAIN_TRACK_GAIN -8.01 dB
            PREGAP 00:00:32
            INDEX 01 00:00:00
          TRACK 02 AUDIO
            INDEX 01 00:30:00
            POSTGAP 00:00:02
        """;

    public const string MultiFile = """
        TITLE "Two discs in one sheet"
        FILE "disc1.flac" WAVE
          TRACK 01 AUDIO
            INDEX 01 00:00:00
        FILE "disc2.flac" WAVE
          TRACK 02 AUDIO
            INDEX 01 00:00:00
        """;

    public const string NoIndex = """
        TITLE "Broken"
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            TITLE "No index anywhere"
        """;

    public const string BadTimecode = """
        TITLE "Broken"
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            INDEX 01 00:99:00
        """;

    public const string NoFile = """
        TITLE "Broken"
          TRACK 01 AUDIO
            INDEX 01 00:00:00
        """;

    public const string BinaryOnly = """
        FILE "data.bin" BINARY
          TRACK 01 MODE1/2352
            INDEX 01 00:00:00
        """;

    public const string BackwardsTracks = """
        FILE "image.flac" WAVE
          TRACK 02 AUDIO
            INDEX 01 00:00:00
          TRACK 01 AUDIO
            INDEX 01 00:30:00
        """;

    public const string Polish = """
        REM DATE 1994
        PERFORMER "Kazik Staszewski"
        TITLE "Spalam się"
        FILE "image.flac" WAVE
          TRACK 01 AUDIO
            TITLE "Śmieciarze"
            INDEX 01 00:00:00
          TRACK 02 AUDIO
            TITLE "Zażółć gęślą jaźń"
            INDEX 01 00:30:00
        """;
}
