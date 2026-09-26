using System;

namespace Jellyfin.Plugin.Cue.Playback;

/// <summary>
/// What the plugin signs into the URL of one track's audio.
/// </summary>
/// <param name="ItemId">The library item the slice belongs to.</param>
/// <param name="AudioPath">The audio file to cut.</param>
/// <param name="StartSample">The first sample of the track.</param>
/// <param name="EndSample">The sample after the last sample of the track.</param>
/// <param name="ExpiresUnix">When the token stops being accepted, in Unix seconds.</param>
public readonly record struct SliceToken(Guid ItemId, string AudioPath, long StartSample, long EndSample, long ExpiresUnix);
