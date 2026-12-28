using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Generators.Loot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Bot;

namespace Hawks.HighTableBattlePass;

[Injectable(TypePriority = OnLoadOrder.TraderRegistration + 2)]
public sealed class ContinentalLoot(
    BotConfig bots,
    BotInventoryContainerService containers,
    LocationTable locations,
    TemplateTable templates
) : IOnLoad
{
    static readonly MongoId Bitcoin = "59faff1d86f7746c51718c9c";
    static ContinentalLoot active = null!;
    readonly BotInventoryContainerService inventoryService = containers;
    static readonly EquipmentSlots[] Slots =
    [
        EquipmentSlots.Pockets,
        EquipmentSlots.TacticalVest,
        EquipmentSlots.Backpack,
    ];

    public Task OnLoadAsync(CancellationToken token)
    {
        if (!templates.Items.ContainsKey(SidePass.Coin))
            return Task.CompletedTask;
        // Money uses random stack bounds when generated, independently of inventory stack capacity.
        var props = templates.Items[SidePass.Coin].Properties!;
        props.StackMinRandom = 1;
        props.StackMaxRandom = 1;
        active = this;
        foreach (
            var location in locations
                .GetDictionary()
                .Values.Distinct<Location>(ReferenceEqualityComparer.Instance)
        )
        {
            location.LooseLoot?.AddTransformer(AddLoose);
            location.StaticLoot?.AddTransformer(AddStatic);
        }
        var h = new Harmony("team.aminus.high-table-battle-pass.continental-loot");
        var target = AccessTools.DeclaredMethod(typeof(BotLootGenerator), "GenerateLoot");
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(h.Id) != true)
            h.Patch(target, postfix: new HarmonyMethod(typeof(ContinentalLoot), nameof(Bot)));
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

    static Item Coin() =>
        new()
        {
            Id = new MongoId(),
            Template = SidePass.Coin,
            Upd = new() { StackObjectsCount = 1, SpawnedInSession = true },
        };

    // Local server and F12 share the same config. Only read it for eligible bots.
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

    internal int Chance(string role) =>
        bots.Bosses.Contains(role, StringComparer.OrdinalIgnoreCase) ? Rates(SettingsPath).Boss
        : role.StartsWith("follower", StringComparison.OrdinalIgnoreCase)
            ? Rates(SettingsPath).Guard
        : 0;

    static void Bot(
        MongoId botId,
        BotGenerationDetails botGenerationDetails,
        BotBaseInventory botInventory
    )
    {
        var role = botGenerationDetails.RoleLowercase;
        if (string.IsNullOrEmpty(role) || botGenerationDetails.IsPmc)
            return;
        int chance = active.Chance(role);
        if (
            botInventory.Items == null
            || chance == 0
            || Random.Shared.Next(100) >= chance
            || botInventory.Items.Any(i => i.Template == SidePass.Coin)
        )
            return;
        var coin = Coin();
        foreach (var slot in Slots)
            if (
                active.inventoryService.TryAddItemToBotContainer(
                    botId,
                    slot,
                    [coin],
                    botInventory,
                    1,
                    1
                ) == ItemAddedResult.SUCCESS
            )
                return;
    }
}
