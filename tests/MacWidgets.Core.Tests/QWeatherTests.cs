using System.Net;
using MacWidgets.Core;
using MacWidgets.Core.Weather;

namespace MacWidgets.Core.Tests;

public class QWeatherTests
{
    private static string Sample(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", name));

    [Theory]
    [InlineData(WeatherSourceKind.OpenMeteo, "key", "abc.xy.qweatherapi.com", false)]
    [InlineData(WeatherSourceKind.QWeather, null, "abc.xy.qweatherapi.com", false)]
    [InlineData(WeatherSourceKind.QWeather, "", "abc.xy.qweatherapi.com", false)]
    [InlineData(WeatherSourceKind.QWeather, "key", null, false)]
    [InlineData(WeatherSourceKind.QWeather, "key", "   ", false)]
    [InlineData(WeatherSourceKind.QWeather, "key", "abc.xy.qweatherapi.com", true)]
    [InlineData(WeatherSourceKind.QWeather, "key", "https://abc.xy.qweatherapi.com/", true)]
    public void SourceSelectionAndMissingKeyFallback(WeatherSourceKind source, string? key, string? host, bool useQWeather)
    {
        var o = new WeatherProviderOptions(source, key, host);
        Assert.Equal(useQWeather, WeatherProviderOptions.CanUseQWeather(o));
    }

    [Fact]
    public void NormalizeHostStripsSchemeAndPath()
    {
        Assert.Equal("h2a9cf3mhs.xy.qweatherapi.com", WeatherProviderOptions.NormalizeHost("https://h2a9cf3mhs.xy.qweatherapi.com/"));
        Assert.Null(WeatherProviderOptions.NormalizeHost("not a host"));
        Assert.Null(WeatherProviderOptions.NormalizeHost(""));
    }

    [Theory]
    [InlineData(100, 0, "晴")]
    [InlineData(102, 1, "大部晴朗")]
    [InlineData(101, 2, "局部多云")]
    [InlineData(104, 3, "阴")]
    [InlineData(305, 61, "小雨")]
    [InlineData(306, 63, "中雨")]
    [InlineData(307, 65, "大雨")]
    [InlineData(400, 71, "小雪")]
    [InlineData(300, 80, "阵雨")]
    [InlineData(302, 95, "雷暴")]
    [InlineData(501, 45, "雾")]
    public void ConditionCodesMapToWmo(int qw, int wmo, string text)
    {
        Assert.Equal(wmo, QWeatherClient.ToWmo(qw));
        Assert.Equal(text, WeatherText.Describe(wmo));
    }

    [Fact]
    public void ParseForecastMapsCurrentAndDaily()
    {
        var now = new DateTime(2026, 12, 4, 19, 15, 0);
        var w = QWeatherClient.ParseForecast(Sample("qweather_current.json"), Sample("qweather_daily.json"), now);
        Assert.Equal(5.2, w.CurrentTemp, 1);
        Assert.Equal(0, w.CurrentCode);
        Assert.False(w.IsDay); // 19:15 after 16:55 sunset
        Assert.True(w.Daily.Count >= 2);
        var today = Assert.Single(w.Daily, d => d.Date == new DateTime(2026, 12, 4));
        Assert.Equal(7.8, today.Max, 1);
        Assert.Equal(-2.1, today.Min, 1);
        Assert.Equal(2, today.Code); // 101 多云 → 局部多云
        Assert.Equal(10, today.RainProb);
        var tomorrow = Assert.Single(w.Daily, d => d.Date == new DateTime(2026, 12, 5));
        Assert.Equal(61, tomorrow.Code); // 小雨
        Assert.Equal(64, tomorrow.RainProb);
        Assert.Equal("现在有小雨，注意带伞", WeatherText.Current(tomorrow.Code).Text);
    }

    [Fact]
    public void DaytimeBeforeSunsetIsDay()
    {
        var now = new DateTime(2026, 12, 4, 12, 0, 0);
        var w = QWeatherClient.ParseForecast(Sample("qweather_current.json"), Sample("qweather_daily.json"), now);
        Assert.True(w.IsDay);
    }

    [Fact]
    public void ParseCityLookup()
    {
        var list = QWeatherClient.ParseCityLookup(Sample("qweather_geo.json"));
        var beijing = Assert.Single(list);
        Assert.Equal("北京", beijing.Name);
        Assert.Equal("北京市", beijing.Admin1);
        Assert.InRange(beijing.Lat, 39.9, 39.92);
        Assert.InRange(beijing.Lon, 116.4, 116.41);
        Assert.Equal("PPLA", beijing.FeatureCode);
    }

    [Fact]
    public void ParseCityLookupEmptyOnErrorCode()
    {
        Assert.Empty(QWeatherClient.ParseCityLookup("""{"code":"404","location":[]}"""));
    }

    [Fact]
    public void AuthErrorMessagesDoNotIncludeKey()
    {
        var ex = new HttpRequestException("401", null, HttpStatusCode.Unauthorized);
        var msg = QWeatherClient.DescribeHttpError(ex);
        Assert.Contains("认证失败", msg);
        Assert.DoesNotContain("ABCD", msg);
        Assert.DoesNotContain("secret", msg, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RequestUrlsUseHostAndNoKey()
    {
        var cur = QWeatherClient.CurrentUrl("abc.xy.qweatherapi.com", 39.9042, 116.4074);
        var daily = QWeatherClient.DailyUrl("abc.xy.qweatherapi.com", 39.9042, 116.4074);
        var geo = QWeatherClient.CityLookupUrl("abc.xy.qweatherapi.com", "北京");
        Assert.StartsWith("https://abc.xy.qweatherapi.com/weather/v1/current/39.9042/116.4074", cur);
        Assert.StartsWith("https://abc.xy.qweatherapi.com/weather/v1/daily/39.9042/116.4074", daily);
        Assert.Contains("location=", geo);
        Assert.DoesNotContain("key=", cur, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("key=", daily, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("X-QW-Api-Key", QWeatherClient.AuthHeaders("secret-key").Keys);
        Assert.Equal("secret-key", QWeatherClient.AuthHeaders("secret-key")["X-QW-Api-Key"]);
    }
}
