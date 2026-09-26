using System;
using System.IO;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// A seekable, read-only stream over a synthesized FLAC header followed by a byte range of a file.
/// </summary>
public sealed class FlacSliceStream : Stream
{
    private readonly byte[] _header;
    private readonly Stream _source;
    private readonly FlacSliceLayout? _layout;
    private readonly long _sourceStart;
    private readonly long _sourceLength;
    private long _position;

    /// <summary>
    /// Initializes a new instance of the <see cref="FlacSliceStream"/> class.
    /// </summary>
    /// <param name="header">The header to serve first.</param>
    /// <param name="source">A readable, seekable stream over the file.</param>
    /// <param name="plan">The byte range of the file to serve.</param>
    /// <param name="layout">The renumbered frames, or null to copy the bytes as they are.</param>
    public FlacSliceStream(byte[] header, Stream source, FlacSlicePlan plan, FlacSliceLayout? layout = null)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(source);

        _header = header;
        _source = source;
        _layout = layout;
        _sourceStart = plan.StartOffset;
        _sourceLength = layout?.Length ?? plan.ByteCount;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => true;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _header.Length + _sourceLength;

    /// <inheritdoc />
    public override long Position
    {
        get => _position;
        set => _position = Math.Clamp(value, 0, Length);
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (_position >= Length || buffer.Length == 0)
        {
            return 0;
        }

        if (_position < _header.Length)
        {
            var take = (int)Math.Min(buffer.Length, _header.Length - _position);
            _header.AsSpan((int)_position, take).CopyTo(buffer);
            _position += take;
            return take;
        }

        var bodyPosition = _position - _header.Length;
        var available = (int)Math.Min(buffer.Length, _sourceLength - bodyPosition);
        if (available <= 0)
        {
            return 0;
        }

        int read;
        if (_layout is null)
        {
            _source.Seek(_sourceStart + bodyPosition, SeekOrigin.Begin);
            read = _source.Read(buffer[..available]);
        }
        else
        {
            read = _layout.Read(_source, bodyPosition, buffer[..available]);
        }

        _position += read;
        return read;
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        _position = Math.Clamp(target, 0, Length);
        return _position;
    }

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _source.Dispose();
        }

        base.Dispose(disposing);
    }
}
