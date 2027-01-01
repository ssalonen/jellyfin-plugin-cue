using Jellyfin.Plugin.Cue.Flac;

namespace Jellyfin.Plugin.Cue.Mp3;

internal sealed record Mp3Slice(byte[] Prefix, FlacSlicePlan Range, Mp3Layout? Layout);
