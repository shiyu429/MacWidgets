using MacWidgets.Core.Startup;

namespace MacWidgets.Core.Tests;

public class LaunchModeTests
{
    [Fact]
    public void BareExeStartsSilent()
    {
        Assert.False(LaunchMode.ShouldShowMainWindow([]));
        Assert.False(LaunchMode.ShouldShowMainWindow(null));
    }

    [Fact]
    public void ShortcutShowArgumentOpensMainWindow()
    {
        Assert.True(LaunchMode.ShouldShowMainWindow(["--show"]));
        Assert.True(LaunchMode.ShouldShowMainWindow(["--SHOW"]));
    }

    [Fact]
    public void AutostartStaysSilent()
    {
        Assert.False(LaunchMode.ShouldShowMainWindow(["--autostart"]));
    }

    [Fact]
    public void UnrelatedArgumentsDoNotOpenMainWindow()
    {
        Assert.False(LaunchMode.ShouldShowMainWindow(["--tray"]));
    }
}
