namespace Jellyfin.Plugin.Cue.Mp3;

/// <summary>A run of contiguous MPEG frames, with its offset in the tag-free track body.</summary>
internal readonly record struct Mp3Segment(long Position, long Offset);
