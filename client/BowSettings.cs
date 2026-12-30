using BepInEx.Configuration;

namespace Hawks.HighTableBattlePass;

internal static class BowSettings
{
    static ConfigEntry<bool> disableAutoReload;
    internal static bool DisableAutoReload => disableAutoReload?.Value ?? false;
    static ConfigEntry<int> speed,
        gravity,
        damage;
    internal static (int Speed, int Gravity, int Damage)? Remote;
    internal static System.Action Changed;
    internal static (int, int, int) Local => (speed.Value, gravity.Value, damage.Value);
    internal static float Speed => Remote?.Speed ?? speed?.Value ?? 110;
    internal static float Damage => (Remote?.Damage ?? damage?.Value ?? 100) / 100f;
    internal static float Gravity => (Remote?.Gravity ?? gravity?.Value ?? 40) / 100f;

    internal static void Bind(ConfigFile config)
    {
        const string section = "Compound Bow";
        disableAutoReload = config.Bind(
            section,
            "Disable automatic reload",
            false,
            new ConfigDescription(
                "取消自动装填。开启后，射击后按 R 手动搭箭。RX8 箭匣仍会正常供箭。"
            )
        );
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
        foreach (var entry in new[] { speed, gravity, damage })
            entry.SettingChanged += (_, _) => Changed?.Invoke();
    }
}
