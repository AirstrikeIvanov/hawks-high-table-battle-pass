using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Hawks.HighTableBattlePass;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 110)]
public sealed class RareLoot(LocationTable locations) : IOnLoad
{
    internal static readonly MongoId Gold = "690e360c0cbe4be08d240001";
    internal static readonly MongoId Diamond = "690e360c0cbe4be08d240002";

    private static readonly HashSet<MongoId> SafeTypes =
    [
        "578f8782245977354405a1e3",
        "5a0f006986f7741ffd2fe484",
        "64d11702dd0cd96ab82c3280",
        "66acff0a1d8e1083b303f5af",
    ];

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        foreach (
            var map in locations
                .GetDictionary()
                .Values.Distinct(ReferenceEqualityComparer.Instance)
                .OfType<Location>()
        )
        {
            map.StaticContainers?.AddTransformer(AddSafeRule);
        }

        AddRooms(
            locations.Bigmap,
            ["Loot_new_extra_rare (4) [82047626-486b-4320-be24-5f939efadeb0]"]
        );
        AddRooms(
            locations.RezervBase,
            [
                "loot_jeverly (8) [a625e01b-5f30-403f-9c40-d42c9e3c1811]",
                "Loot_new_extra_rare [6ddc5100-057c-4986-811a-d63aaa7ee0a4]",
                "loot_cult_jeverly (21) [955166a7-3dad-47bb-8683-8886feaea700]",
            ]
        );
        AddRooms(
            locations.TarkovStreets,
            [
                "Loot 135_Leo_Rare (18) [d0097047-f6ce-4e98-831b-043d576a7c64]",
                "Loot 135_Leo_Rare (39) [e07758f1-e24a-409b-8f9c-944312b5b4cb]",
            ]
        );
        return Task.CompletedTask;
    }

    private static StaticContainerDetails? AddSafeRule(StaticContainerDetails? details)
    {
        if (details is null)
            return null;
        var safeIds = (details.StaticContainers ?? [])
            .Where(c =>
                c.Template?.Items?.FirstOrDefault() is { } root && SafeTypes.Contains(root.Template)
            )
            .Select(c => c.Template!.Id!)
            .Distinct()
            .ToArray();
        if (safeIds.Length > 0)
            details.StaticForced = (details.StaticForced ?? []).Concat(RollSafeGold(safeIds));
        return details;
    }

    // SPT enumerates forced items separately for each populated container and filters by scene ID.
    private static IEnumerable<StaticForced> RollSafeGold(string[] safeIds)
    {
        if (Random.Shared.Next(1000) != 0)
            yield break;
        foreach (var id in safeIds)
            yield return new StaticForced { ContainerId = id, ItemTpl = Gold };
    }

    private static void AddRooms(Location map, string[] roomPoints)
    {
        map.LooseLoot?.AddTransformer(loot =>
        {
            if (loot is null)
                return null;
            var points = loot.Spawnpoints ?? [];
            var positions = roomPoints
                .Select(id => points.FirstOrDefault(p => p.Template?.Id == id))
                .OfType<Spawnpoint>()
                .ToArray();
            loot.SpawnpointsForced = (loot.SpawnpointsForced ?? []).Concat(
                RollRoomDiamonds(positions)
            );
            return loot;
        });
    }

    private static IEnumerable<Spawnpoint> RollRoomDiamonds(Spawnpoint[] positions)
    {
        foreach (var point in positions)
        {
            if (Random.Shared.Next(200) != 0)
                continue;
            var id = new MongoId();
            yield return new Spawnpoint
            {
                LocationId = point.LocationId,
                Probability = 1,
                Template = new SpawnpointTemplate
                {
                    Id = "Hawks diamond " + point.Template!.Id,
                    Position = point.Template.Position,
                    Rotation = point.Template.Rotation,
                    UseGravity = false,
                    IsContainer = false,
                    RandomRotation = false,
                    IsAlwaysSpawn = false,
                    GroupPositions = [],
                    IsGroupPosition = false,
                    Root = id.ToString(),
                    Items = [new SptLootItem { Id = id, Template = Diamond }],
                },
            };
        }
    }
}
