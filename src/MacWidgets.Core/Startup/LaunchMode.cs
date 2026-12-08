namespace MacWidgets.Core.Startup;

/// <summary>
/// 启动方式：只有显式 --show（桌面快捷方式、开始菜单快捷方式）才打开主界面。
/// 直接双击程序目录里的 MacWidgets.exe（无参数）与 --autostart（开机自启）都静默驻留托盘。
/// </summary>
public static class LaunchMode
{
    public const string ShowArgument = "--show";
    public const string AutostartArgument = "--autostart";

    public static bool ShouldShowMainWindow(IEnumerable<string>? args)
    {
        if (args == null) return false;
        return args.Any(a => string.Equals(a?.Trim(), ShowArgument, StringComparison.OrdinalIgnoreCase));
    }
}
