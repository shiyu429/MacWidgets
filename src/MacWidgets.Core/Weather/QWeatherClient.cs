using System.Globalization;
using System.Text.Json;

namespace MacWidgets.Core.Weather;

/// <summary>
/// 和风天气开发者 API（dev.qweather.com）：
/// GET /weather/v1/current/{lat}/{lon}、/weather/v1/daily/{lat}/{lon}、/geo/v2/city/lookup，
/// 请求头 X-QW-Api-Key，主机为控制台中的专属 API Host。
/// </summary>
public static class QWeatherClient
{
    private static string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    public static IReadOnlyDictionary<string, string> AuthHeaders(string apiKey) =>
        new Dictionary<string, string> { ["X-QW-Api-Key"] = apiKey };

    public static string CurrentUrl(string host, double lat, double lon) =>
        $"https://{host}/weather/v1/current/{F(lat)}/{F(lon)}?localTime=true&lang=zh";

    public static string DailyUrl(string host, double lat, double lon, int days = 4) =>
        $"https://{host}/weather/v1/daily/{F(lat)}/{F(lon)}?days={days}&localTime=true&lang=zh";

    public static string CityLookupUrl(string host, string location) =>
        $"https://{host}/geo/v2/city/lookup?location={Uri.EscapeDataString(location)}&lang=zh&number=10";

    public static async Task<WeatherData> ForecastAsync(double lat, double lon, WeatherProviderOptions options, CancellationToken ct = default)
    {
        var host = WeatherProviderOptions.NormalizeHost(options.ApiHost)
                   ?? throw new InvalidOperationException("请填写和风天气 API Host");
        var key = options.ApiKey?.Trim();
        if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("请填写和风天气 API Key");
        var headers = AuthHeaders(key);

        string currentJson, dailyJson;
        try
        {
            var currentTask = Http.GetStringAsync(CurrentUrl(host, lat, lon), headers: headers, ct: ct);
            var dailyTask = Http.GetStringAsync(DailyUrl(host, lat, lon), headers: headers, ct: ct);
            currentJson = await currentTask.ConfigureAwait(false);
            dailyJson = await dailyTask.ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(DescribeHttpError(ex), ex);
        }

        return ParseForecast(currentJson, dailyJson);
    }

    public static async Task<List<GeoPlace>> LookupCityAsync(string query, WeatherProviderOptions options, CancellationToken ct = default)
    {
        var host = WeatherProviderOptions.NormalizeHost(options.ApiHost)
                   ?? throw new InvalidOperationException("请填写和风天气 API Host");
        var key = options.ApiKey?.Trim();
        if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("请填写和风天气 API Key");
        try
        {
            var json = await Http.GetStringAsync(CityLookupUrl(host, query), headers: AuthHeaders(key), ct: ct)
                .ConfigureAwait(false);
            return ParseCityLookup(json);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(DescribeHttpError(ex), ex);
        }
    }

    public static string DescribeHttpError(HttpRequestException ex)
    {
        var code = ex.StatusCode is { } sc ? (int)sc : 0;
        return code switch
        {
            401 or 403 => "和风天气认证失败，请检查 API Key 和 API Host",
            404 => "无法访问和风天气 API Host，请检查主机地址",
            429 => "和风天气请求过于频繁，请稍后再试",
            _ => "和风天气请求失败",
        };
    }

    public static WeatherData ParseForecast(string currentJson, string dailyJson, DateTime? now = null)
    {
        using var curDoc = JsonDocument.Parse(currentJson);
        using var dayDoc = JsonDocument.Parse(dailyJson);
        ThrowIfApiError(curDoc.RootElement);
        ThrowIfApiError(dayDoc.RootElement);

        var cur = curDoc.RootElement;
        double temp = Num(cur, "temperature") ?? 0;
        int wmo = ToWmo(ConditionCode(cur));
        DateTime clock;
        if (now is { } n) clock = n;
        else if (TryTime(cur, "validTime", out var valid)) clock = valid;
        else clock = DateTime.Now;

        var daily = new List<DailyForecast>();
        DateTime? sunrise = null, sunset = null;
        if (dayDoc.RootElement.TryGetProperty("days", out var days) && days.ValueKind == JsonValueKind.Array)
        {
            foreach (var day in days.EnumerateArray())
            {
                var date = DayDate(day);
                if (date == null) continue;
                double mx = Num(day, "temperatureMax") ?? 0;
                double mn = Num(day, "temperatureMin") ?? mx;
                int code = 0;
                double? rain = null;
                if (day.TryGetProperty("daytime", out var dt) && dt.ValueKind == JsonValueKind.Object)
                {
                    code = ToWmo(ConditionCode(dt));
                    rain = ProbabilityPercent(dt);
                }
                else
                    code = ToWmo(ConditionCode(day));
                daily.Add(new DailyForecast(date.Value.Date, mx, mn, code, rain));
                if (sunrise == null && date.Value.Date == clock.Date)
                {
                    sunrise = TryAstro(day, "sunrise");
                    sunset = TryAstro(day, "sunset");
                }
            }
        }

        bool isDay = IsDaytime(clock, sunrise, sunset);
        return new WeatherData(temp, wmo, isDay, daily, DateTime.Now);
    }

    public static List<GeoPlace> ParseCityLookup(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("code", out var codeEl))
        {
            var code = codeEl.ValueKind == JsonValueKind.String ? codeEl.GetString() : codeEl.ToString();
            if (!string.IsNullOrEmpty(code) && code != "200")
                return [];
        }
        var list = new List<GeoPlace>();
        if (!root.TryGetProperty("location", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return list;
        foreach (var r in arr.EnumerateArray())
        {
            var name = Str(r, "name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!TryCoord(r, "lat", out var lat) || !TryCoord(r, "lon", out var lon)) continue;
            var type = Str(r, "type");
            string feature = string.Equals(type, "city", StringComparison.OrdinalIgnoreCase) ? "PPLA" : "PPL";
            list.Add(new GeoPlace(name, Str(r, "adm1"), Str(r, "adm2"), Str(r, "country"), lat, lon, feature, null));
        }
        return list;
    }

    /// <summary>和风天气 condition.code → 组件使用的 WMO 天气代码。</summary>
    public static int ToWmo(int code) => code switch
    {
        100 or 150 or 900 => 0,
        102 or 152 => 1,
        101 or 103 or 151 or 153 => 2,
        104 or 154 or 901 => 3,
        500 or 501 or 502 or 509 or 510 or 511 or 512 or 513 or 514 or 515 => 45,
        503 or 504 or 507 or 508 => 45,
        309 => 51,
        305 or 314 => 61,
        306 or 315 or 399 => 63,
        307 or 308 or 310 or 311 or 312 or 316 or 317 or 318 => 65,
        313 => 66,
        400 or 408 or 404 or 405 or 406 => 71,
        401 or 409 or 499 => 73,
        402 or 403 or 410 => 75,
        300 or 301 or 350 or 351 => 80,
        407 or 457 => 85,
        302 or 303 => 95,
        304 => 96,
        _ => 999,
    };

    public static bool IsDaytime(DateTime now, DateTime? sunrise, DateTime? sunset)
    {
        if (sunrise != null && sunset != null)
            return now >= sunrise && now < sunset;
        return now.Hour is >= 6 and < 18;
    }

    private static DateTime? DayDate(JsonElement day)
    {
        var sunrise = TryAstro(day, "sunrise");
        if (sunrise != null) return sunrise.Value.Date;
        if (day.TryGetProperty("daytime", out var dt) && TryTime(dt, "forecastStartTime", out var start))
            return start.Date;
        if (TryTime(day, "forecastStartTime", out var fs))
            return fs.Hour >= 12 ? fs.Date.AddDays(1) : fs.Date;
        return null;
    }

    private static DateTime? TryAstro(JsonElement day, string name) =>
        day.TryGetProperty("astro", out var astro) && TryTime(astro, name, out var t) ? t : null;

    private static void ThrowIfApiError(JsonElement root)
    {
        if (!root.TryGetProperty("code", out var codeEl)) return;
        var code = codeEl.ValueKind == JsonValueKind.String ? codeEl.GetString() : codeEl.ToString();
        if (string.IsNullOrEmpty(code) || code == "200") return;
        var msg = code switch
        {
            "401" or "402" or "403" => "和风天气认证失败，请检查 API Key 和 API Host",
            "404" => "和风天气未找到该位置",
            "429" => "和风天气请求过于频繁，请稍后再试",
            _ => "和风天气请求失败",
        };
        throw new InvalidOperationException(msg);
    }

    private static int ConditionCode(JsonElement parent)
    {
        if (!parent.TryGetProperty("condition", out var c) || c.ValueKind != JsonValueKind.Object)
            return 999;
        if (!c.TryGetProperty("code", out var code)) return 999;
        if (code.ValueKind == JsonValueKind.Number) return code.TryGetInt32(out var n) ? n : 999;
        return int.TryParse(code.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : 999;
    }

    private static double? Num(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number) return el.GetDouble();
        if (el.ValueKind == JsonValueKind.Object)
        {
            if (el.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number)
            {
                double n = v.GetDouble();
                var unit = el.TryGetProperty("unit", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
                if (unit is "°F" or "F") n = (n - 32) * 5 / 9;
                return n;
            }
        }
        return null;
    }

    private static double? ProbabilityPercent(JsonElement daytime)
    {
        if (!daytime.TryGetProperty("precipitation", out var p) || p.ValueKind != JsonValueKind.Object)
            return null;
        if (!p.TryGetProperty("probability", out var pr) || pr.ValueKind != JsonValueKind.Number)
            return null;
        double v = pr.GetDouble();
        return v <= 1 ? v * 100 : v;
    }

    private static bool TryTime(JsonElement parent, string name, out DateTime time)
    {
        time = default;
        if (!parent.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String) return false;
        return DateTime.TryParse(el.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time)
               || DateTime.TryParse(el.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    private static string? Str(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool TryCoord(JsonElement e, string n, out double v)
    {
        v = 0;
        if (!e.TryGetProperty(n, out var el)) return false;
        if (el.ValueKind == JsonValueKind.Number) { v = el.GetDouble(); return true; }
        return el.ValueKind == JsonValueKind.String
               && double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }
}
