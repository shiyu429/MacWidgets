using MacWidgets.Core.Stocks;

namespace MacWidgets.Core.Tests;

public class SymbolDisplayTests
{
    public static readonly (string Symbol, string Intro)[] IndexIntros =
    [
        ("sh000001", "上海证券交易所综合指数"),
        ("sz399006", "深圳证券交易所创业板指数"),
        ("sz399001", "深圳证券交易所成份股价指数"),
        ("sh000300", "沪深300指数"),
        ("sh000016", "上证50指数"),
        ("sh000688", "上证科创板50成份指数"),
        ("sh000905", "中证500指数"),
        ("hkHSI", "Hang Seng Index"),
        ("hkHSTECH", "Hang Seng TECH Index"),
        ("hkHSCEI", "Hang Seng China Enterprises Index"),
        ("us.DJI", "Dow Jones Industrial Average"),
        ("us.IXIC", "NASDAQ Composite"),
        ("us.INX", "Standard and Poor's 500"),
    ];

    [Fact]
    public void ImportantIndicesHaveIntroductions()
    {
        Assert.Equal(13, IndexIntros.Length);
        foreach (var (sym, intro) in IndexIntros)
        {
            Assert.True(Symbols.HasIntroduction(sym), sym);
            Assert.Equal(intro, Symbols.FullName(sym, null));
        }
    }

    [Theory]
    [InlineData("sh000001", "上海证券交易所综合指数")]
    [InlineData("sz399006", "深圳证券交易所创业板指数")]
    [InlineData("hkHSI", "Hang Seng Index")]
    [InlineData("us.DJI", "Dow Jones Industrial Average")]
    public void ExistingDescribedNamesKeepIntro(string sym, string intro)
    {
        Assert.Equal(intro, Symbols.FullName(sym, "ignored"));
        Assert.NotEqual(Symbols.DisplayCode(sym), Symbols.FullName(sym, null));
    }

    [Theory]
    [InlineData("sz002624", "002624.SZ")]
    [InlineData("sh600519", "600519.SH")]
    [InlineData("sz000001", "000001.SZ")]
    [InlineData("hk00700", "00700.HK")]
    [InlineData("usAAPL", "AAPL.US")]
    [InlineData("usTSLA", "TSLA.US")]
    public void MissingIntroFallsBackToDisplayCode(string sym, string code)
    {
        Assert.False(Symbols.HasIntroduction(sym));
        Assert.Equal(code, Symbols.DisplayCode(sym));
        Assert.Equal(code, Symbols.FullName(sym, "腾讯控股"));
    }

    [Theory]
    [InlineData("sh000001", "000001.SH")]
    [InlineData("sz399006", "399006.SZ")]
    [InlineData("hkHSI", "HSI.HK")]
    [InlineData("us.DJI", "DJI.US")]
    [InlineData("us.IXIC", "IXIC.US")]
    [InlineData("us.INX", "INX.US")]
    public void DisplayCodeUsesMarketSuffix(string sym, string code) =>
        Assert.Equal(code, Symbols.DisplayCode(sym));
}
