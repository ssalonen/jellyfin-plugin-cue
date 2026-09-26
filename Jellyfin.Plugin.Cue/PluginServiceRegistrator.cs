using System;
using Jellyfin.Plugin.Cue.Cue;
using Jellyfin.Plugin.Cue.Flac;
using Jellyfin.Plugin.Cue.Library;
using Jellyfin.Plugin.Cue.Playback;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Cue;

/// <summary>
/// Registers the plugin services.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        ArgumentNullException.ThrowIfNull(serviceCollection);

        CueTextReader.RegisterCodePages();

        serviceCollection.AddSingleton<CueSheetStore>();
        serviceCollection.AddSingleton<FlacSliceLayoutCache>();
        serviceCollection.AddSingleton<SliceTokenSigner>();
        serviceCollection.AddSingleton<CueReconciler>();
    }
}
