namespace Jellyfin.Plugin.Cue.Mp3;

/// <summary>An independently encoded stream on the album's decoded sample timeline.</summary>
internal readonly record struct Mp3Segment(int FirstFrame, long Start, long End, int Leading);
