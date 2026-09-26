namespace Jellyfin.Plugin.Cue.Flac;

/// <summary>
/// One track of the binary CUESHEET metadata block.
/// </summary>
/// <param name="Number">The track number, 170 for the lead-out.</param>
/// <param name="Offset">The first sample of the track.</param>
/// <param name="IsAudio">Whether the track holds audio.</param>
public readonly record struct FlacCueSheetTrack(int Number, long Offset, bool IsAudio);
