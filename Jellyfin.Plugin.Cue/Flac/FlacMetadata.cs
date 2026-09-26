using System.Collections.Generic;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// Everything the plugin needs from the metadata blocks of a FLAC file.
/// </summary>
public sealed class FlacMetadata
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FlacMetadata"/> class.
    /// </summary>
    /// <param name="streamInfo">The STREAMINFO block.</param>
    /// <param name="audioOffset">The byte offset of the first frame header.</param>
    /// <param name="seekPoints">The SEEKTABLE entries.</param>
    /// <param name="tags">The Vorbis comments, keyed by their uppercased name.</param>
    /// <param name="cueSheetTracks">The tracks of the binary CUESHEET block.</param>
    public FlacMetadata(
        FlacStreamInfo streamInfo,
        long audioOffset,
        IReadOnlyList<FlacSeekPoint> seekPoints,
        IReadOnlyDictionary<string, string> tags,
        IReadOnlyList<FlacCueSheetTrack> cueSheetTracks)
    {
        StreamInfo = streamInfo;
        AudioOffset = audioOffset;
        SeekPoints = seekPoints;
        Tags = tags;
        CueSheetTracks = cueSheetTracks;
    }

    /// <summary>
    /// Gets the STREAMINFO block.
    /// </summary>
    public FlacStreamInfo StreamInfo { get; }

    /// <summary>
    /// Gets the byte offset of the first frame header.
    /// </summary>
    public long AudioOffset { get; }

    /// <summary>
    /// Gets the SEEKTABLE entries, in ascending sample order.
    /// </summary>
    public IReadOnlyList<FlacSeekPoint> SeekPoints { get; }

    /// <summary>
    /// Gets the Vorbis comments, keyed by their uppercased name.
    /// </summary>
    public IReadOnlyDictionary<string, string> Tags { get; }

    /// <summary>
    /// Gets the tracks of the binary CUESHEET block.
    /// </summary>
    public IReadOnlyList<FlacCueSheetTrack> CueSheetTracks { get; }

    /// <summary>
    /// Gets the text of the <c>CUESHEET</c> Vorbis comment, if the file carries one.
    /// </summary>
    public string? EmbeddedCueSheetText => Tags.TryGetValue("CUESHEET", out var value) ? value : null;
}
