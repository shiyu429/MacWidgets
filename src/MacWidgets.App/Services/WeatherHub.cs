using System.Globalization;
using System.Windows.Threading;
using MacWidgets.Core.Weather;
using MacWidgets.Data;

namespace MacWidgets.Services;

public sealed record WeatherSnapshot(string Name, WeatherData? Data, bool Auto, string? Error, bool Loading);

/// <summary>天气服务：按地点聚合订阅，默认 Open-Meteo（每 30 分钟刷新）；可改用和风天气。自动定位 = ipwho.is，地名反查视数据源而定。</summary>
public static class WeatherHub
{
    public static event Action? Updated;

    private sealed class Entry
    {
        public string Name = "";
        public double Lat, Lon;
        public bool Auto;
        public WeatherData? Data;
        public string? Error;
        public DateTime NextFetch = DateTime.MinValue;
        public bool Busy;
        /// <summary>数据源切换后，需要按新数据源重新获取位置名称。</summary>
        public bool NameStale;
    }

    private static readonly Dictionary<string, Entry> _entries = [];
    private static readonly Dictionary<object, string> _subs = [];
    private static DispatcherTimer? _timer;
    private static IpLocation? _ipLoc;
    private static string? _ipName;
    private static Task? _locating;
    private static WeatherSourceKind? _nameSource;

    public static void Start()
    {
        _nameSource = WeatherSourceSettings.Effective(ProviderOptions());
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (_, e) =>
        {
            if (!e.IsAvailable) return;
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                foreach (var en in _entries.Values) if (en.Error != null) en.NextFetch = DateTime.MinValue;
            });
        };
    }

    private static string KeyFor(WidgetOptions o) =>
        o.WeatherAuto || o.Lat is null || o.Lon is null
            ? "auto"
            : string.Create(CultureInfo.InvariantCulture, $"{o.Lat:F3},{o.Lon:F3}");

    public static void Subscribe(object owner, WidgetOptions o)
    {
        var key = KeyFor(o);
        _subs[owner] = key;
        if (!_entries.TryGetValue(key, out var e))
        {
            e = new Entry { Auto = key == "auto" };
            if (!e.Auto)
            {
                e.Lat = o.Lat!.Value;
                e.Lon = o.Lon!.Value;
                e.Name = o.City ?? "";
                e.NameStale = Store.Settings.WeatherPlaceNameStale || string.IsNullOrEmpty(e.Name);
            }
            if (Store.Cache.Weather.TryGetValue(key, out var c))
            {
                e.Data = c.Data;
                if (string.IsNullOrEmpty(e.Name) && !e.NameStale) e.Name = c.Name ?? "";
            }
            _entries[key] = e;
        }
        else if (!e.Auto && !e.NameStale && !string.IsNullOrEmpty(o.City))
        {
            e.Name = o.City!;
        }
        _ = TickAsync();
    }

    public static void Unsubscribe(object owner) => _subs.Remove(owner);

    public static WeatherProviderOptions ProviderOptions() =>
        new(
            Store.Settings.WeatherSource == WeatherSource.QWeather ? WeatherSourceKind.QWeather : WeatherSourceKind.OpenMeteo,
            Store.Settings.QWeatherApiKey,
            Store.Settings.QWeatherApiHost);

    public static void RefreshNow()
    {
        foreach (var e in _entries.Values) e.NextFetch = DateTime.MinValue;
        _ = TickAsync();
    }

    /// <summary>
    /// 设置页保存了数据源或和风凭据后调用。实际生效的数据源变化时，丢弃旧数据源的位置名称，
    /// 自动定位重新反查地名，指定城市按坐标用新数据源反查地名。
    /// </summary>
    public static void OnProviderSettingsSaved()
    {
        var now = WeatherSourceSettings.Effective(ProviderOptions());
        var before = _nameSource ?? now;
        _nameSource = now;
        if (WeatherSourceSettings.ShouldRefreshLocation(before, now))
        {
            _ipName = null;
            foreach (var e in _entries.Values)
            {
                e.NameStale = true;
                e.Name = "";
            }
            foreach (var c in Store.Cache.Weather.Values) c.Name = null;
            foreach (var w in Store.Layout.Widgets)
            {
                if (w.Kind != WidgetKind.Weather || w.Options.WeatherAuto) continue;
                w.Options.City = null;
            }
            Store.Settings.WeatherPlaceNameStale = true;
            Store.SaveLayoutSoon();
            Store.SaveCacheSoon();
            Updated?.Invoke();
        }
        RefreshNow();
    }

    public static WeatherSnapshot Get(object owner)
    {
        if (!_subs.TryGetValue(owner, out var key) || !_entries.TryGetValue(key, out var e))
            return new WeatherSnapshot("—", null, true, null, true);
        return new WeatherSnapshot(string.IsNullOrEmpty(e.Name) ? (e.Auto ? "定位中…" : "—") : e.Name, e.Data, e.Auto, e.Error, e.Busy);
    }

    private static async Task TickAsync()
    {
        foreach (var (key, e) in _entries.ToList())
        {
            if (!_subs.ContainsValue(key)) continue;
            if (e.Busy || DateTime.Now < e.NextFetch) continue;
            e.Busy = true;
            try
            {
                if (e.Auto)
                {
                    await EnsureIpLocationAsync();
                    if (_ipLoc == null) throw new InvalidOperationException("自动定位失败，请在编辑小组件中手动选择城市");
                    e.Lat = _ipLoc.Lat; e.Lon = _ipLoc.Lon;
                    if (e.NameStale)
                    {
                        await RefreshIpNameAsync();
                        e.NameStale = false;
                    }
                    e.Name = _ipName ?? _ipLoc.City ?? "当前位置";
                }
                else if (e.NameStale)
                {
                    var resolved = await ResolvePlaceNameAsync(e.Lat, e.Lon);
                    if (!string.IsNullOrWhiteSpace(resolved))
                    {
                        e.Name = resolved!;
                        ApplyManualName(key, resolved!);
                        e.NameStale = false;
                        if (_entries.Values.All(x => x.Auto || !x.NameStale))
                        {
                            Store.Settings.WeatherPlaceNameStale = false;
                            Store.SaveLayoutSoon();
                        }
                    }
                }
                e.Data = await WeatherClient.ForecastAsync(e.Lat, e.Lon, ProviderOptions());
                e.Error = null;
                e.NextFetch = DateTime.Now.AddMinutes(30);
                Store.Cache.Weather[key] = new WeatherCacheEntry { Name = e.Name, Data = e.Data };
                Store.SaveCacheSoon();
            }
            catch (Exception ex)
            {
                e.Error = ex.Message;
                e.NextFetch = DateTime.Now.AddMinutes(e.Data == null ? 1 : 5);
                Store.Log("Weather: " + Sanitize(ex.Message));
            }
            finally
            {
                e.Busy = false;
            }
            Updated?.Invoke();
        }
    }

    private static Task EnsureIpLocationAsync()
    {
        if (_ipLoc != null) return Task.CompletedTask;
        return _locating ??= LocateAsync();
    }

    private static async Task RefreshIpNameAsync()
    {
        if (_ipLoc == null) return;
        try { _ipName = await WeatherClient.ReverseAsync(_ipLoc.Lat, _ipLoc.Lon, ProviderOptions()); }
        catch (Exception ex) { Store.Log("Reverse geocode: " + Sanitize(ex.Message)); }
    }

    private static async Task<string?> ResolvePlaceNameAsync(double lat, double lon)
    {
        try { return await WeatherClient.ReverseAsync(lat, lon, ProviderOptions()); }
        catch (Exception ex)
        {
            Store.Log("Reverse geocode: " + Sanitize(ex.Message));
            return null;
        }
    }

    /// <summary>把新数据源的地名写回使用同一坐标的天气组件，避免之后又显示旧数据源的名称。</summary>
    private static void ApplyManualName(string key, string name)
    {
        bool changed = false;
        foreach (var w in Store.Layout.Widgets)
        {
            if (w.Kind != WidgetKind.Weather || w.Options.WeatherAuto || w.Options.Lat is null || w.Options.Lon is null) continue;
            var k = string.Create(CultureInfo.InvariantCulture, $"{w.Options.Lat:F3},{w.Options.Lon:F3}");
            if (k != key) continue;
            w.Options.City = name;
            changed = true;
        }
        if (changed) Store.SaveLayoutSoon();
    }

    private static async Task LocateAsync()
    {
        try
        {
            _ipLoc = await WeatherClient.IpLocateAsync();
            await RefreshIpNameAsync();
        }
        catch (Exception ex)
        {
            Store.Log("IP locate: " + ex.Message);
        }
        finally
        {
            _locating = null;
        }
    }

    /// <summary>日志去敏：去掉可能被拼进异常信息的密钥。</summary>
    private static string Sanitize(string msg)
    {
        var key = Store.Settings.QWeatherApiKey;
        if (!string.IsNullOrEmpty(key) && key.Length >= 4)
            msg = msg.Replace(key, "***", StringComparison.Ordinal);
        return msg;
    }
}
