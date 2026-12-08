namespace MacWidgets.Core.Weather;

/// <summary>设置页里的和风天气凭据：编辑中的内容只在点击“保存”后才生效。</summary>
public sealed class QWeatherCredentialDraft
{
    public string? SavedHost { get; private set; }
    public string? SavedKey { get; private set; }
    public string DraftHost { get; set; }
    public string DraftKey { get; set; }

    public QWeatherCredentialDraft(string? savedHost, string? savedKey)
    {
        SavedHost = Clean(savedHost);
        SavedKey = Clean(savedKey);
        DraftHost = SavedHost ?? "";
        DraftKey = SavedKey ?? "";
    }

    public bool IsDirty => Clean(DraftHost) != SavedHost || Clean(DraftKey) != SavedKey;

    /// <summary>点击“保存”：把编辑框内容写入已保存值。返回是否有变化。</summary>
    public bool Save()
    {
        bool changed = IsDirty;
        SavedHost = Clean(DraftHost);
        SavedKey = Clean(DraftKey);
        return changed;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public static class WeatherSourceSettings
{
    /// <summary>实际生效的数据源：选了和风天气但 Key/Host 不完整时仍是 Open-Meteo。</summary>
    public static WeatherSourceKind Effective(WeatherProviderOptions? o) =>
        WeatherProviderOptions.CanUseQWeather(o) ? WeatherSourceKind.QWeather : WeatherSourceKind.OpenMeteo;

    /// <summary>生效数据源变化时，旧数据源的位置名称不能继续显示，需要按新数据源重新获取。</summary>
    public static bool ShouldRefreshLocation(WeatherSourceKind before, WeatherSourceKind after) => before != after;
}
