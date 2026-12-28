using BepInEx.Configuration;

namespace Hawks.HighTableBattlePass;

internal static class BowSettings
{
    static ConfigEntry<int> speed,
        gravity,
        damage;
    internal static float Speed => speed?.Value ?? 110;
    internal static float Damage => (damage?.Value ?? 100) / 100f;
    internal static float Gravity => (gravity?.Value ?? 40) / 100f;

    internal static void Bind(ConfigFile config)
    {
        const string section = "Compound Bow";
        speed = config.Bind(
            section,
            "Arrow velocity (m per s)",
            110,
            new ConfigDescription(
                "满蓄力基础初速（m/s）。配件和蓄力倍率另计。",
                new AcceptableValueRange<int>(1, 500)
            )
        );
        damage = config.Bind(
            section,
            "Arrow damage (%)",
            100,
            new ConfigDescription(
                "箭矢生命伤害倍率。100% 为原始伤害，保留蓄力和箭种差异。",
                new AcceptableValueRange<int>(1, 500)
            )
        );
        gravity = config.Bind(
            section,
            "Arrow gravity (%)",
            40,
            new ConfigDescription(
                "箭矢重力占游戏标准重力的百分比。100% 为标准重力。",
                new AcceptableValueRange<int>(1, 500)
            )
        );
    }
}
