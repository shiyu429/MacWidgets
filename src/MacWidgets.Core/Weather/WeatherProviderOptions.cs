namespace MacWidgets.Core.Weather;

public enum WeatherSourceKind { OpenMeteo, QWeather }

/// <summary>天气数据源选项。和风天气需要控制台中的 API Key 与专属 API Host。</summary>
public sealed record WeatherProviderOptions(WeatherSourceKind Source, string? ApiKey, string? ApiHost)
{
    public static bool CanUseQWeather(WeatherProviderOptions? o) =>
        o is { Source: WeatherSourceKind.QWeather }
        && !string.IsNullOrWhiteSpace(o.ApiKey)
        && NormalizeHost(o.ApiHost) != null;

    /// <summary>去掉协议和路径，只保留主机名；无效则返回 null。</summary>
    public static string? NormalizeHost(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) s = s[8..];
        else if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) s = s[7..];
        int slash = s.IndexOf('/');
        if (slash >= 0) s = s[..slash];
        s = s.Trim().TrimEnd('.').TrimStart('.');
        if (s.Length < 3 || s.Contains(' ', StringComparison.Ordinal) || s.Contains('@', StringComparison.Ordinal))
            return null;
        if (!s.Contains('.')) return null;
        return s;
    }
}
