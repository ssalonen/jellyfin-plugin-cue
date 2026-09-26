using Jellyfin.Plugin.Cue.Cue;
using Jellyfin.Plugin.Cue.Flac;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Cue.Configuration;

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether the plugin builds and serves cue tracks.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the audio file of a single-file album is hidden from the library.
    /// </summary>
    public bool HideImageFile { get; set; } = true;

    /// <summary>
    /// Gets or sets where the audio between <c>INDEX 00</c> and <c>INDEX 01</c> goes.
    /// </summary>
    public CuePregapPolicy PregapPolicy { get; set; } = CuePregapPolicy.AppendToPrevious;

    /// <summary>
    /// Gets or sets how a cue boundary that falls inside a FLAC frame is rounded.
    /// </summary>
    public FlacSliceMode SliceMode { get; set; } = FlacSliceMode.Inclusive;

    /// <summary>
    /// Gets or sets the encoding to prefer when detection is ambiguous.
    /// </summary>
    public string FallbackEncoding { get; set; } = CueTextReader.DefaultFallbackEncoding;

    /// <summary>
    /// Gets or sets an encoding name that overrides detection, or an empty string to detect.
    /// </summary>
    public string ForceEncoding { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the <c>CUESHEET</c> tag is read when the sidecar sheet is unusable.
    /// </summary>
    public bool UseEmbeddedCueSheet { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a synthetic audio stream is stored for every track.
    /// </summary>
    public bool WriteMediaStreams { get; set; } = true;

    /// <summary>
    /// Gets or sets how long a slice URL stays valid, in minutes.
    /// </summary>
    public int TokenLifetimeMinutes { get; set; } = 720;

    /// <summary>
    /// Gets or sets the base64 HMAC key the slice URLs are signed with.
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;
}
