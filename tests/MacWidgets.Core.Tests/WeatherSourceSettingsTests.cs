using MacWidgets.Core.Weather;

namespace MacWidgets.Core.Tests;

public class WeatherSourceSettingsTests
{
    [Fact]
    public void CredentialsApplyOnlyWhenSaved()
    {
        var draft = new QWeatherCredentialDraft("saved.xy.qweatherapi.com", "saved-key");
        draft.DraftHost = "new.xy.qweatherapi.com";
        draft.DraftKey = "new-key";
        Assert.True(draft.IsDirty);
        Assert.Equal("saved.xy.qweatherapi.com", draft.SavedHost);
        Assert.Equal("saved-key", draft.SavedKey);

        Assert.True(draft.Save());
        Assert.False(draft.IsDirty);
        Assert.Equal("new.xy.qweatherapi.com", draft.SavedHost);
        Assert.Equal("new-key", draft.SavedKey);
    }

    [Fact]
    public void PreviouslySavedCredentialsStayLoaded()
    {
        var draft = new QWeatherCredentialDraft("abc.xy.qweatherapi.com", "abc-key");
        Assert.Equal("abc.xy.qweatherapi.com", draft.DraftHost);
        Assert.Equal("abc-key", draft.DraftKey);
        Assert.False(draft.IsDirty);
        Assert.False(draft.Save());
        Assert.Equal("abc.xy.qweatherapi.com", draft.SavedHost);
    }

    [Fact]
    public void BlankSaveClearsCredentials()
    {
        var draft = new QWeatherCredentialDraft("abc.xy.qweatherapi.com", "abc-key");
        draft.DraftHost = "  ";
        draft.DraftKey = "";
        Assert.True(draft.Save());
        Assert.Null(draft.SavedHost);
        Assert.Null(draft.SavedKey);
    }

    [Theory]
    [InlineData(WeatherSourceKind.OpenMeteo, "key", "abc.xy.qweatherapi.com", WeatherSourceKind.OpenMeteo)]
    [InlineData(WeatherSourceKind.QWeather, null, "abc.xy.qweatherapi.com", WeatherSourceKind.OpenMeteo)]
    [InlineData(WeatherSourceKind.QWeather, "key", null, WeatherSourceKind.OpenMeteo)]
    [InlineData(WeatherSourceKind.QWeather, "key", "abc.xy.qweatherapi.com", WeatherSourceKind.QWeather)]
    public void EffectiveSourceFallsBackWithoutCredentials(WeatherSourceKind selected, string? key, string? host, WeatherSourceKind effective)
    {
        var o = new WeatherProviderOptions(selected, key, host);
        Assert.Equal(effective, WeatherSourceSettings.Effective(o));
    }

    [Fact]
    public void SwitchingEffectiveSourceRefreshesLocation()
    {
        Assert.True(WeatherSourceSettings.ShouldRefreshLocation(WeatherSourceKind.OpenMeteo, WeatherSourceKind.QWeather));
        Assert.True(WeatherSourceSettings.ShouldRefreshLocation(WeatherSourceKind.QWeather, WeatherSourceKind.OpenMeteo));
        Assert.False(WeatherSourceSettings.ShouldRefreshLocation(WeatherSourceKind.OpenMeteo, WeatherSourceKind.OpenMeteo));
        Assert.False(WeatherSourceSettings.ShouldRefreshLocation(WeatherSourceKind.QWeather, WeatherSourceKind.QWeather));
    }

    [Fact]
    public void SelectingQWeatherWithoutSavedKeyDoesNotCountAsSwitch()
    {
        var before = WeatherSourceSettings.Effective(new WeatherProviderOptions(WeatherSourceKind.OpenMeteo, null, null));
        var afterUnsaved = WeatherSourceSettings.Effective(new WeatherProviderOptions(WeatherSourceKind.QWeather, null, null));
        Assert.False(WeatherSourceSettings.ShouldRefreshLocation(before, afterUnsaved));

        var afterSaved = WeatherSourceSettings.Effective(new WeatherProviderOptions(WeatherSourceKind.QWeather, "key", "abc.xy.qweatherapi.com"));
        Assert.True(WeatherSourceSettings.ShouldRefreshLocation(afterUnsaved, afterSaved));
    }
}
