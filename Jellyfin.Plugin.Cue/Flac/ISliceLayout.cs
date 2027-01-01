using System;
using System.IO;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>Maps a virtual track body to the underlying file.</summary>
public interface ISliceLayout
{
    /// <summary>Gets the length of the body without the synthesized prefix.</summary>
    long Length { get; }

    /// <summary>Reads from a logical byte position in the track body.</summary>
    /// <param name="stream">Source recording.</param>
    /// <param name="position">Byte position after the prefix.</param>
    /// <param name="buffer">Destination for the next bytes.</param>
    /// <returns>Bytes read.</returns>
    int Read(Stream stream, long position, Span<byte> buffer);
}
