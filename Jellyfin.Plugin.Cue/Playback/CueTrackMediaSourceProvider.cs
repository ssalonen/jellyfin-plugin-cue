using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Cue.Library;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;

namespace Jellyfin.Plugin.Cue.Playback;

/// <summary>
/// Serves a cue track as a bounded byte range of the album's audio file.
/// </summary>
public class CueTrackMediaSourceProvider : IMediaSourceProvider
{
    private readonly IServerApplicationHost _applicationHost;
    private readonly CueSheetStore _store;
    private readonly SliceTokenSigner _signer;

    /// <summary>
    /// Initializes a new instance of the <see cref="CueTrackMediaSourceProvider"/> class.
    /// </summary>
    /// <param name="applicationHost">The application host, used for the loopback URL.</param>
    /// <param name="store">The cue sheet store.</param>
    /// <param name="signer">The token signer.</param>
    public CueTrackMediaSourceProvider(IServerApplicationHost applicationHost, CueSheetStore store, SliceTokenSigner signer)
    {
        _applicationHost = applicationHost;
        _store = store;
        _signer = signer;
    }

    /// <inheritdoc />
    public Task<IEnumerable<MediaSourceInfo>> GetMediaSources(BaseItem item, CancellationToken cancellationToken)
    {
        if (item is not Audio audio
            || !audio.ProviderIds.TryGetValue(CueTrackIds.SourceKey, out var audioPath)
            || string.IsNullOrEmpty(audioPath)
            || !Plugin.CurrentConfiguration.Enabled)
        {
            return Task.FromResult(Enumerable.Empty<MediaSourceInfo>());
        }

        var source = Build(audio, audioPath);
        return Task.FromResult(source is null ? Enumerable.Empty<MediaSourceInfo>() : new[] { source }.AsEnumerable());
    }

    /// <inheritdoc />
    public Task<ILiveStream> OpenMediaSource(string openToken, List<ILiveStream> currentLiveStreams, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Cue track media sources do not need opening.");

    internal MediaSourceInfo? Build(Audio audio, string audioPath)
    {
        if (!audio.ProviderIds.TryGetValue(CueTrackIds.StartKey, out var startText)
            || !audio.ProviderIds.TryGetValue(CueTrackIds.EndKey, out var endText)
            || !long.TryParse(startText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var start)
            || !long.TryParse(endText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var end)
            || end <= start)
        {
            return null;
        }

        var config = Plugin.CurrentConfiguration;
        var expires = DateTimeOffset.UtcNow.AddMinutes(Math.Max(config.TokenLifetimeMinutes, 1)).ToUnixTimeSeconds();
        var token = _signer.Sign(new SliceToken(audio.Id, audioPath, start, end, expires));
        var url = string.Create(
            CultureInfo.InvariantCulture,
            $"{_applicationHost.GetApiUrlForLocalAccess(null, false).TrimEnd('/')}/{CueSliceRoutes.Base}/{CueSliceRoutes.Stream}/{token}");

        var image = _store.Get(Path.GetDirectoryName(audioPath) ?? string.Empty);
        var container = image?.Container ?? (audioPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ? "mp3" : "flac");
        var stream = image is null
            ? new MediaStream { Type = MediaStreamType.Audio, Index = 0, IsDefault = true, Codec = container }
            : CueItemFactory.BuildStream(image);

        return new MediaSourceInfo
        {
            Id = audio.Id.ToString("N", CultureInfo.InvariantCulture),
            Name = audio.Name,
            Path = url,
            Protocol = MediaProtocol.Http,
            EncoderPath = url,
            EncoderProtocol = MediaProtocol.Http,
            Type = MediaSourceType.Default,
            Container = container,
            RunTimeTicks = audio.RunTimeTicks,
            IsRemote = false,
            SupportsDirectPlay = true,
            SupportsDirectStream = true,
            SupportsTranscoding = true,
            SupportsProbing = false,
            RequiresOpening = false,
            RequiresClosing = false,
            MediaStreams = [stream],
            DefaultAudioStreamIndex = 0
        };
    }
}
