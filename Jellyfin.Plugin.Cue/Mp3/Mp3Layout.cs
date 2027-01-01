using System;
using System.IO;
using Jellyfin.Plugin.Cue.Flac;

namespace Jellyfin.Plugin.Cue.Mp3;

/// <summary>Maps seeks and sequential reads across gaps occupied by source metadata.</summary>
internal sealed class Mp3Layout : ISliceLayout
{
    private readonly Mp3Segment[] _runs;

    internal Mp3Layout(Mp3Segment[] runs, long length)
    {
        _runs = runs;
        Length = length;
    }

    /// <inheritdoc />
    public long Length { get; }

    /// <inheritdoc />
    public int Read(Stream stream, long position, Span<byte> buffer)
    {
        var low = 0;
        var high = _runs.Length;
        while (high - low > 1)
        {
            var middle = low + ((high - low) / 2);
            if (_runs[middle].Position <= position)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        // A short read at a join lets the next read resume past the metadata.
        var end = high == _runs.Length ? Length : _runs[high].Position;
        stream.Position = _runs[low].Offset + (position - _runs[low].Position);
        return stream.Read(buffer[..(int)Math.Min(end - position, buffer.Length)]);
    }
}
