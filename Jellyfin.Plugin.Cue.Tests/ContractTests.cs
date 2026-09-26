using Jellyfin.Plugin.Cue.Api;
using Jellyfin.Plugin.Cue.Library;
using Jellyfin.Plugin.Cue.Playback;
using Jellyfin.Plugin.Cue.Resolvers;
using Jellyfin.Plugin.Cue.Tasks;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Controller.Resolvers;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class ContractTests
{
    [Fact]
    public void TheIgnoreRuleIsAResolverIgnoreRule()
    {
        Assert.IsAssignableFrom<IResolverIgnoreRule>(new CueImageFileIgnoreRule());
    }

    [Fact]
    public void TheServiceRegistratorIsAPluginServiceRegistrator()
    {
        Assert.IsAssignableFrom<IPluginServiceRegistrator>(new PluginServiceRegistrator());
    }

    [Fact]
    public void ThePostScanTaskIsALibraryPostScanTask()
    {
        Assert.True(typeof(ILibraryPostScanTask).IsAssignableFrom(typeof(CueLibraryPostScanTask)));
    }

    [Fact]
    public void TheRebuildTaskIsAScheduledTask()
    {
        Assert.True(typeof(IScheduledTask).IsAssignableFrom(typeof(CueRebuildTask)));
    }

    [Fact]
    public void TheMediaSourceProviderIsAMediaSourceProvider()
    {
        Assert.True(typeof(IMediaSourceProvider).IsAssignableFrom(typeof(CueTrackMediaSourceProvider)));
    }

    [Fact]
    public void TheControllersAreControllers()
    {
        Assert.True(typeof(ControllerBase).IsAssignableFrom(typeof(CueSliceController)));
        Assert.True(typeof(ControllerBase).IsAssignableFrom(typeof(CueController)));
    }

    [Fact]
    public void ThePluginIsABasePluginWithWebPages()
    {
        Assert.True(typeof(BasePlugin).IsAssignableFrom(typeof(Plugin)));
        Assert.True(typeof(IHasWebPages).IsAssignableFrom(typeof(Plugin)));
    }

    [Fact]
    public void TheReconcilerIsReachableFromTheTasks()
    {
        Assert.NotNull(typeof(CueReconciler).GetMethod("RunAsync"));
        Assert.NotNull(typeof(CueReconciler).GetMethod("RemoveAll"));
    }
}
