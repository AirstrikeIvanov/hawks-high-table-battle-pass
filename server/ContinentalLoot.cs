using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Hawks.HighTableBattlePass;

[Injectable(TypePriority = OnLoadOrder.TraderRegistration + 2)]
public sealed class ContinentalLoot(LocationTable locations, TemplateTable templates) : IOnLoad
{
    static readonly MongoId Bitcoin = "59faff1d86f7746c51718c9c";

    public Task OnLoadAsync(CancellationToken token)
    {
        if (!templates.Items.ContainsKey(SidePass.Coin))
            return Task.CompletedTask;
        // Money uses random stack bounds when generated, independently of inventory stack capacity.
        var props = templates.Items[SidePass.Coin].Properties!;
        props.StackMinRandom = 1;
        props.StackMaxRandom = 1;
        foreach (
            var location in locations
                .GetDictionary()
                .Values.Distinct<Location>(ReferenceEqualityComparer.Instance)
        )
        {
            location.LooseLoot?.AddTransformer(AddLoose);
            location.StaticLoot?.AddTransformer(AddStatic);
        }
        return Task.CompletedTask;
    }

    // Add a peer to each bitcoin pool. SPT still chooses the point, item and free grid cells.
    internal static LooseLoot? AddLoose(LooseLoot? loot)
    {
        if (loot == null)
            return null;
        foreach (var point in (loot.Spawnpoints ?? []).Concat(loot.SpawnpointsForced ?? []))
        {
            var pool = point.Template?.Items;
            if (pool == null || point.ItemDistribution == null)
                continue;
            var bitcoin = pool.FirstOrDefault(x => x.Template == Bitcoin);
            if (bitcoin?.ComposedKey == null || pool.Any(x => x.Template == SidePass.Coin))
                continue;
            var source = point.ItemDistribution.FirstOrDefault(x =>
                x.ComposedKey?.Key == bitcoin.ComposedKey
            );
            if (source?.ComposedKey == null)
                continue;
            var id = new MongoId();
            string key = id.ToString();
            var coin = bitcoin with
            {
                Id = id,
                Template = SidePass.Coin,
                ComposedKey = key,
                Upd = new() { StackObjectsCount = 1 },
            };
            var row = source with { ComposedKey = source.ComposedKey with { Key = key } };
            point.Template!.Items = pool.Append(coin).ToList();
            point.ItemDistribution = point.ItemDistribution.Append(row).ToList();
        }
        return loot;
    }

    internal static Dictionary<MongoId, StaticLootDetails>? AddStatic(
        Dictionary<MongoId, StaticLootDetails>? loot
    )
    {
        if (loot == null)
            return null;
        foreach (var pool in loot.Values)
        {
            var rows = pool.ItemDistribution;
            var source = rows?.FirstOrDefault(x => x.Tpl == Bitcoin);
            if (source == null || rows!.Any(x => x.Tpl == SidePass.Coin))
                continue;
            pool.ItemDistribution = rows!.Append(source with { Tpl = SidePass.Coin }).ToList();
        }
        return loot;
    }

    internal static readonly string SettingsPath = System.IO.Path.GetFullPath(
        System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(typeof(ContinentalLoot).Assembly.Location)!,
            "../../../../BepInEx/config/team.aminus.high-table-battle-pass.cfg"
        )
    );

    internal static (int Boss, int Guard) Rates(string path)
    {
        int boss = 75,
            guard = 15;
        try
        {
            if (!File.Exists(path))
                return (boss, guard);
            bool section = false;
            foreach (var raw in File.ReadLines(path))
            {
                var line = raw.Trim();
                if (line.StartsWith('['))
                    section = line == "[Continental Coin]";
                if (!section || line.StartsWith('#'))
                    continue;
                var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
                if (pair.Length != 2 || !int.TryParse(pair[1], out var value))
                    continue;
                if (pair[0] == "Boss chance (%)")
                    boss = Math.Clamp(value, 0, 100);
                if (pair[0] == "Guard chance (%)")
                    guard = Math.Clamp(value, 0, 100);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return (boss, guard);
    }
}

// Use the native guaranteed roll before ordinary loot consumes the available cells.
[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public sealed class ContinentalBotLoot(BotTable table, BotConfig bots, TemplateTable templates)
    : IOnLoad,
        IOnUpdate
{
    // SPT may resolve load and update interfaces as distinct instances.
    private static ContinentalBotLoot? loaded;
    private readonly Dictionary<string, bool> roles = new(StringComparer.OrdinalIgnoreCase);
    private DateTime lastWrite;
    private (int Boss, int Guard)? applied;

    public Task OnLoadAsync(CancellationToken token)
    {
        if (!templates.Items.ContainsKey(SidePass.Coin))
            return Task.CompletedTask;
        var stacks = new Dictionary<string, Dictionary<string, Dictionary<string, double>>>(
            bots.CurrencyStackSize,
            bots.CurrencyStackSize.Comparer
        );
        var defaults = stacks.TryGetValue("default", out var previous)
            ? new Dictionary<string, Dictionary<string, double>>(previous, previous.Comparer)
            : new Dictionary<string, Dictionary<string, double>>();
        defaults[SidePass.Coin] = new() { ["1"] = 1 };
        stacks["default"] = defaults;
        bots.CurrencyStackSize = stacks;

        foreach (var (name, bot) in table.Types)
        {
            if (bot == null)
                continue;
            var role = name.ToLowerInvariant();
            bool boss =
                bots.Bosses.Contains(role, StringComparer.OrdinalIgnoreCase)
                || role.StartsWith("boss", StringComparison.Ordinal);
            if (!boss && !role.StartsWith("follower", StringComparison.Ordinal))
                continue;
            Register(role, boss, bot.BotInventory.Items, bot.BotGeneration);
            if (bot.DifficultyVariants == null)
                continue;
            foreach (var (level, variant) in bot.DifficultyVariants)
                Register(
                    $"{role}/{level}",
                    boss,
                    variant.BotInventory.Items,
                    variant.BotGeneration
                );
        }
        Refresh();
        loaded = this;
        return Task.CompletedTask;
    }

    private void Register(string key, bool boss, ItemPools pools, Generation generation)
    {
        // Roll before consumables fill the pockets. Keep the regular pool as a fallback
        // for generators that replace the special pool with a tier whitelist.
        pools.SpecialLoot.TryAdd(SidePass.Coin, 1);
        var whitelist = generation.Items?.Currency?.Whitelist;
        if (whitelist is { Count: > 0 })
            whitelist.TryAdd(SidePass.Coin, 1);
        else
            pools.Pockets.TryAdd(SidePass.Coin, 1);
        roles[key] = boss;
    }

    private void Refresh()
    {
        var stamp = File.GetLastWriteTimeUtc(ContinentalLoot.SettingsPath);
        var rates = ContinentalLoot.Rates(ContinentalLoot.SettingsPath);
        if (rates != applied)
        {
            var next = new Dictionary<string, Dictionary<MongoId, double>>(
                bots.GuaranteedLoot,
                bots.GuaranteedLoot.Comparer
            );
            foreach (var (key, boss) in roles)
            {
                var row = next.TryGetValue(key, out var prior)
                    ? new Dictionary<MongoId, double>(prior, prior.Comparer)
                    : new Dictionary<MongoId, double>();
                // Keep zero entries so the generator removes the coin from random rolls too.
                row[SidePass.Coin] = boss ? rates.Boss : rates.Guard;
                next[key] = row;
            }
            bots.GuaranteedLoot = next;
            applied = rates;
        }
        lastWrite = stamp;
    }

    public Task<bool> OnUpdateAsync(long secondsSinceLastRun, CancellationToken cancellationToken)
    {
        var owner = loaded;
        if (owner == null || owner.roles.Count == 0)
            return Task.FromResult(false);
        if (File.GetLastWriteTimeUtc(ContinentalLoot.SettingsPath) != owner.lastWrite)
            owner.Refresh();
        return Task.FromResult(true);
    }
}
