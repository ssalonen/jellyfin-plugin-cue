using System;
using System.Collections.Generic;
using System.IO;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// The frames of a slice, renumbered so the slice is a stream in its own right.
/// </summary>
/// <remarks>
/// A FLAC frame header carries the frame's position in the file it was encoded into, and players read
/// that as the playback position. Frames copied out of the middle of an album therefore claim to start
/// minutes in, so every frame is renumbered from zero. Renumbering moves the coded number between
/// length classes, so the served bytes no longer line up with the file and this map is what translates
/// between them.
/// </remarks>
public sealed class FlacSliceLayout : ISliceLayout
{
    private const int WindowLength = 1024 * 1024;
    private const int MaxFrameLength = 256 * 1024;

    private readonly long[] _inputOffsets;
    private readonly long[] _outputOffsets;
    private readonly byte[] _headers;
    private readonly int[] _headerOffsets;
    private readonly byte[] _inputHeaderLengths;
    private readonly ushort[] _checksums;

    private FlacSliceLayout(
        long[] inputOffsets,
        long[] outputOffsets,
        byte[] headers,
        int[] headerOffsets,
        byte[] inputHeaderLengths,
        ushort[] checksums)
    {
        _inputOffsets = inputOffsets;
        _outputOffsets = outputOffsets;
        _headers = headers;
        _headerOffsets = headerOffsets;
        _inputHeaderLengths = inputHeaderLengths;
        _checksums = checksums;
    }

    /// <summary>
    /// Gets the number of audio bytes the renumbered slice serves.
    /// </summary>
    public long Length => _outputOffsets[^1];

    /// <summary>
    /// Gets the number of frames the slice carries.
    /// </summary>
    public int FrameCount => _inputHeaderLengths.Length;

    /// <summary>
    /// Walks the frames of a slice and renumbers them from zero.
    /// </summary>
    /// <param name="stream">A readable, seekable stream over the file.</param>
    /// <param name="plan">The byte range of the file the slice serves.</param>
    /// <returns>The map, or null when the frames could not be followed.</returns>
    public static FlacSliceLayout? Build(Stream stream, FlacSlicePlan plan)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var reader = new Window(stream);
        var inputOffsets = new List<long>();
        var outputOffsets = new List<long>();
        var headers = new List<byte>();
        var headerOffsets = new List<int>();
        var inputHeaderLengths = new List<byte>();
        var checksums = new List<ushort>();

        var rewritten = new byte[FlacFrameHeader.MaxLength];
        var position = plan.StartOffset;
        var output = 0L;
        var origin = -1L;

        while (position < plan.EndOffset)
        {
            var frame = reader.Slice(position, (int)Math.Min(MaxFrameLength, plan.EndOffset - position));
            if (!FlacFrameHeader.TryParse(frame, out var header))
            {
                return null;
            }

            origin = origin < 0 ? header.CodedNumber : origin;
            var number = header.CodedNumber - origin;
            if (number < 0)
            {
                return null;
            }

            var end = FrameEnd(reader, frame, header, position, plan.EndOffset);
            if (end <= position)
            {
                return null;
            }

            var length = header.Renumber(frame, number, rewritten);
            var body = frame.Slice(header.Length, (int)(end - position) - header.Length - 2);

            inputOffsets.Add(position);
            outputOffsets.Add(output);
            headerOffsets.Add(headers.Count);
            headers.AddRange(rewritten.AsSpan(0, length));
            inputHeaderLengths.Add((byte)header.Length);
            checksums.Add(FlacCrc16.Update(FlacCrc16.Compute(rewritten.AsSpan(0, length)), body));

            output += length + body.Length + 2;
            position = end;
        }

        if (inputOffsets.Count == 0)
        {
            return null;
        }

        inputOffsets.Add(plan.EndOffset);
        outputOffsets.Add(output);
        headerOffsets.Add(headers.Count);

        return new FlacSliceLayout(
            [.. inputOffsets],
            [.. outputOffsets],
            [.. headers],
            [.. headerOffsets],
            [.. inputHeaderLengths],
            [.. checksums]);
    }

    /// <summary>
    /// Reads part of the renumbered audio.
    /// </summary>
    /// <param name="stream">A readable, seekable stream over the file.</param>
    /// <param name="position">The offset into the renumbered audio to read from.</param>
    /// <param name="buffer">Where the bytes go.</param>
    /// <returns>The number of bytes read, which is zero only at the end of the slice.</returns>
    public int Read(Stream stream, long position, Span<byte> buffer)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var copied = 0;
        while (copied < buffer.Length && position + copied < Length)
        {
            var step = ReadRegion(stream, position + copied, buffer[copied..]);
            if (step <= 0)
            {
                break;
            }

            copied += step;
        }

        return copied;
    }

    private int ReadRegion(Stream stream, long position, Span<byte> buffer)
    {
        var frame = FrameAt(position);
        var local = (int)(position - _outputOffsets[frame]);
        var headerLength = _headerOffsets[frame + 1] - _headerOffsets[frame];
        var bodyLength = (int)(_inputOffsets[frame + 1] - _inputOffsets[frame]) - _inputHeaderLengths[frame] - 2;

        if (local < headerLength)
        {
            var take = Math.Min(buffer.Length, headerLength - local);
            _headers.AsSpan(_headerOffsets[frame] + local, take).CopyTo(buffer);
            return take;
        }

        local -= headerLength;
        if (local < bodyLength)
        {
            var take = Math.Min(buffer.Length, bodyLength - local);
            stream.Seek(_inputOffsets[frame] + _inputHeaderLengths[frame] + local, SeekOrigin.Begin);
            return stream.Read(buffer[..take]);
        }

        local -= bodyLength;
        ReadOnlySpan<byte> checksum = [(byte)(_checksums[frame] >> 8), (byte)(_checksums[frame] & 0xFF)];
        var copied = Math.Min(buffer.Length, 2 - local);
        checksum.Slice(local, copied).CopyTo(buffer);
        return copied;
    }

    private int FrameAt(long position)
    {
        var low = 0;
        var high = _inputHeaderLengths.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_outputOffsets[middle] <= position)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    private static long FrameEnd(Window reader, ReadOnlySpan<byte> frame, in FlacFrameHeader header, long position, long limit)
    {
        var next = header.VariableBlockSize ? header.CodedNumber + header.BlockSize : header.CodedNumber + 1;
        var crc = FlacCrc16.Compute(frame[..header.Length]);
        var reachedLimit = position + frame.Length == limit;
        var fallback = 0L;

        for (var i = header.Length; i + 2 <= frame.Length; i++)
        {
            if (crc == ((frame[i] << 8) | frame[i + 1]))
            {
                var end = position + i + 2;
                if (end == limit || StartsFrame(reader, end, next))
                {
                    return end;
                }

                fallback = end;
            }

            crc = FlacCrc16.Update(crc, frame[i]);
        }

        return reachedLimit ? fallback : 0;
    }

    private static bool StartsFrame(Window reader, long offset, long number)
    {
        var candidate = reader.Peek(offset, FlacFrameHeader.MaxLength);
        return FlacFrameHeader.TryParse(candidate, out var header) && header.CodedNumber == number;
    }

    private sealed class Window(Stream stream)
    {
        private readonly byte[] _buffer = new byte[WindowLength];
        private long _start = -1;
        private int _length;
        private bool _partial;

        public ReadOnlySpan<byte> Slice(long offset, int length)
        {
            Fill(offset, length);
            var from = (int)(offset - _start);
            return _buffer.AsSpan(from, Math.Min(length, _length - from));
        }

        public ReadOnlySpan<byte> Peek(long offset, int length)
        {
            if (Holds(offset, length))
            {
                var from = (int)(offset - _start);
                return _buffer.AsSpan(from, Math.Min(length, _length - from));
            }

            var scratch = new byte[length];
            stream.Seek(offset, SeekOrigin.Begin);
            return scratch.AsSpan(0, stream.ReadAtLeast(scratch, length, throwOnEndOfStream: false));
        }

        private bool Holds(long offset, int length) =>
            _start >= 0
            && offset >= _start
            && offset < _start + _length
            && (offset + length <= _start + _length || _partial);

        private void Fill(long offset, int length)
        {
            if (Holds(offset, length))
            {
                return;
            }

            stream.Seek(offset, SeekOrigin.Begin);
            _length = stream.ReadAtLeast(_buffer, WindowLength, throwOnEndOfStream: false);
            _partial = _length < WindowLength;
            _start = offset;
        }
    }
}
