using BepInEx.Configuration;

namespace Hawks.HighTableBattlePass;

internal static class CoinRates
{
    internal static void Bind(ConfigFile config)
    {
        var percent = new AcceptableValueRange<int>(0, 100);
        config.Bind(
            "Continental Coin",
            "Boss chance (%)",
            75,
            new ConfigDescription("每名 Boss 携带一枚大陆币的概率。", percent)
        );
        config.Bind(
            "Continental Coin",
            "Guard chance (%)",
            15,
            new ConfigDescription("每名随从独立携带一枚大陆币的概率。", percent)
        );
    }
}
