using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// Keeps the renumbered frame maps of recently played slices.
/// </summary>
/// <remarks>
/// Building a map reads every audio byte of the slice, and a player asks for one track in several
/// range requests, so the map has to outlive a single request.
/// </remarks>
public sealed class FlacSliceLayoutCache
{
    private const int Capacity = 24;

    private readonly Lock _gate = new();
    private readonly Dictionary<Key, FlacSliceLayout?> _entries = [];
    private readonly LinkedList<Key> _order = new();

    /// <summary>
    /// Gets the map of a slice, building it when it is not already known.
    /// </summary>
    /// <param name="path">The audio file the slice is cut from.</param>
    /// <param name="stream">A readable, seekable stream over that file.</param>
    /// <param name="plan">The byte range of the file the slice serves.</param>
    /// <returns>The map, or null when the frames could not be followed.</returns>
    public FlacSliceLayout? Get(string path, Stream stream, FlacSlicePlan plan)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var file = new FileInfo(path);
        var key = new Key(path, file.Length, file.LastWriteTimeUtc.Ticks, plan.StartOffset, plan.EndOffset);

        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var known))
            {
                Touch(key);
                return known;
            }
        }

        var layout = FlacSliceLayout.Build(stream, plan);

        lock (_gate)
        {
            _entries[key] = layout;
            Touch(key);
            while (_order.Count > Capacity)
            {
                var oldest = _order.Last!.Value;
                _order.RemoveLast();
                _entries.Remove(oldest);
            }
        }

        return layout;
    }

    private void Touch(Key key)
    {
        var node = _order.Find(key);
        if (node is not null)
        {
            _order.Remove(node);
        }

        _order.AddFirst(key);
    }

    private readonly record struct Key(string Path, long Length, long Modified, long StartOffset, long EndOffset);
}
