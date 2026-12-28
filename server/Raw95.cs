using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterRaw95()
    {
        const string rifle = "69f9ebbcaae020b0db02f65d",
            upper = "69f9ecc5df2c2358a904185c";
        const string hand = "69f9f111df2c2358a904186f",
            tube = "69fb18608a19a890b70a6ba4";
        const string mag = "69f9ec5a7596e93e340c0a1e",
            handle = "5caf1691ae92152ac412efb9";
        const string mount = "5c61a40d2e2216001403158d",
            light = "69fa0168e72acd254602c64a";
        var shop = deltaTraders.GetTrader("58330581ace78e27b8b10cee")!.Assort;
        MongoId Key(string key) => Id("delta_" + key);
        MongoId Sale(string key) => Key("offer/" + key);
        Slot Port(
            string owner,
            string name,
            MongoId source,
            string original,
            bool required = false,
            params string[] accepted
        )
        {
            var slot = templates.Items[source].Properties!.Slots!.Single(x => x.Name == original);
            return slot with
            {
                Name = name,
                Id = Key(owner + "/" + name),
                Parent = Key(owner),
                Required = required,
                Properties = slot.Properties! with
                {
                    Filters = slot
                        .Properties.Filters!.Select(f =>
                            f with
                            {
                                Filter =
                                    accepted.Length == 0
                                        ? [.. f.Filter!]
                                        : [.. accepted.Select(Key)],
                            }
                        )
                        .ToList(),
                },
            };
        }
        TemplateItemProperties Create(
            string key,
            MongoId donor,
            string title,
            string label,
            string description,
            int price,
            double weight,
            params Slot[] ports
        )
        {
            var id = Key(key);
            var result = customItems.CreateItemFromClone(
                new NewItemFromCloneDetails
                {
                    ItemTplToClone = donor,
                    NewId = id,
                    NewItemName = "ht95_" + key,
                    ParentId = templates.Items[donor].Parent,
                    HandbookParentId = templates
                        .Handbook.Items.Single(x => x.Id == donor)
                        .ParentId!,
                    HandbookPriceRoubles = price,
                    FleaPriceRoubles = price,
                    Locales = new()
                    {
                        ["en"] = new()
                        {
                            Name = title,
                            ShortName = label,
                            Description = description,
                        },
                    },
                }
            );
            if (!result.Success)
                throw new InvalidOperationException(string.Join(", ", result.Errors));
            var p = templates.Items[id].Properties!;
            p.Prefab = p.Prefab! with
            {
                Path = "ht95_" + key + (key == "qbz" ? "_container" : "") + ".bundle",
            };
            p.Weight = weight;
            p.Slots = ports;
            p.ConflictingItems = [];
            p.ExtraSizeUp = p.ExtraSizeDown = p.ExtraSizeLeft = p.ExtraSizeRight = 0;
            p.Recoil = 0;
            p.Accuracy = 0;
            p.Ergonomics = 0;
            if (key == "qbz")
                return p;
            var sale = Sale(key);
            shop.Items.Add(
                new Item
                {
                    Id = sale,
                    Template = id,
                    ParentId = "hideout",
                    SlotId = "hideout",
                    Upd = new() { UnlimitedCount = true, StackObjectsCount = 999999 },
                }
            );
            shop.BarterScheme[sale] =
            [
                [new() { Template = "5449016a4bdc2d6f028b456f", Count = price }],
            ];
            shop.LoyalLevelItems[sale] = 1;
            return p;
        }
        Slot Tactical(string owner, int i) =>
            Port(owner, $"mod_tactical_{i:000}", light, "mod_tactical");
        var bottom = Port("mlok", "mod_mount_002", "676177df1f08ed5e8800b7ae", "mod_mount_000");
        foreach (var f in bottom.Properties!.Filters!)
            f.Filter = ["5b7be47f5acfc400170e2dd2"];
        var mlok = Create(
            "mlok",
            hand,
            "QBZ-95 M-LOK handguard",
            "95 M-LOK",
            "A ventilated M-LOK fore-end for the QBZ-95.",
            12400,
            .29,
            Port("mlok", "mod_mount_000", hand, "mod_mount_000"),
            Port("mlok", "mod_mount_001", hand, "mod_mount_001"),
            bottom
        );
        mlok.Ergonomics = 2;
        mlok.ConflictingItems = [Key("short")];
        foreach (
            var (key, title, cost, mass, erg, acc, vel) in new[]
            {
                ("short", "short", 11900, .58, 3, -5, -6),
                ("barrel", "standard", 13500, .74, 0, 0, 0),
                ("long", "long", 16800, .87, -3, 5, 3),
            }
        )
        {
            var b = Create(
                key,
                tube,
                $"QBZ-95 {title} barrel",
                $"95 {title} barrel",
                $"A {title} profile 5.8x42 barrel.",
                cost,
                mass,
                Port(key, "mod_muzzle", tube, "mod_muzzle")
            );
            b.Accuracy = acc;
            b.Velocity = vel;
            b.Ergonomics = erg;
            if (key == "long")
                b.ExtraSizeLeft = 1;
            if (key == "short")
                b.ConflictingItems = [Key("mlok")];
        }
        var pad = Create(
            "cheek",
            "618167441cb55961fa0fdc71",
            "QBZ-95 cheek riser",
            "95 cheek",
            "A removable polymer cheek riser for a higher cheek weld on the QBZ-95.",
            4200,
            .06
        );
        pad.Ergonomics = 2;
        Create(
            "grip",
            "69f9ecb8df2c2358a9041858",
            "QBZ-95 pistol grip",
            "95 grip",
            "A textured polymer pistol grip.",
            3200,
            .12
        ).ExtraSizeDown = 1;
        Create(
            "rail",
            "5b7be4895acfc400170e2dd5",
            "QBZ-95 lower accessory rail",
            "95 lower rail",
            "A detachable lower rail for mounting a foregrip.",
            4800,
            .08,
            Port("rail", "mod_foregrip", "5b7be4895acfc400170e2dd5", "mod_foregrip")
        ).Ergonomics = -1;
        Create(
            "front",
            "5c471ba12e221602b3137d76",
            "QBZ-95 front sight",
            "95 front",
            "A detachable hooded front sight for the QBZ-95.",
            2300,
            .07
        );
        Create(
            "rear",
            handle,
            "QBZ-95 carry handle",
            "95 handle",
            "A carry handle with an integral rear aperture.",
            5200,
            .22
        );
        Create(
            "carry",
            handle,
            "QBZ-95 Longbow carry handle",
            "95 Longbow",
            "A low-profile, railed carry handle.",
            7500,
            .24,
            Port("carry", "mod_handguard", upper, "mod_handguard", false, "mlok"),
            Port("carry", "mod_scope", mount, "mod_scope"),
            Tactical("carry", 0),
            Tactical("carry", 1),
            Tactical("carry", 2)
        ).Ergonomics = 1;
        foreach (
            var (key, rounds, cost, mass, erg) in new[]
            {
                ("mag", 30, 3400, .24, -2),
                ("mag45", 45, 11500, .35, -5),
                ("mag60", 60, 24500, .56, -9),
            }
        )
        {
            var m = Create(
                key,
                mag,
                $"QBZ-95 5.8x42 {rounds}-round magazine",
                $"QBZ-95 {rounds}",
                $"A {rounds}-round magazine for 5.8x42 cartridges.",
                cost,
                mass
            );
            m.ExtraSizeDown = templates.Items[mag].Properties!.ExtraSizeDown;
            m.ExtraSizeForceAdd = templates.Items[mag].Properties!.ExtraSizeForceAdd;
            m.Width = rounds == 60 ? 2 : 1;
            m.Height = rounds == 45 ? 3 : 2;
            m.Ergonomics = erg;
            m.Cartridges = m.Cartridges!.Select(x =>
                    x with
                    {
                        Parent = Key(key),
                        Id = Key(key + "/stack"),
                        MaxCount = rounds,
                    }
                )
                .ToList();
        }
        // Extend the native magazine group before copying it to the QBZ-95.
        var mag191 = templates
            .Items[rifle]
            .Properties!.Slots!.Single(x => x.Name == "mod_magazine");
        var filters191 = mag191.Properties!.Filters!;
        var group191 = filters191.FirstOrDefault(f => f.Filter!.Contains(mag))
            ?? filters191.First();
        MongoId[] sharedMags = [mag, Key("mag"), Key("mag45"), Key("mag60")];
        foreach (var id in sharedMags)
            if (!filters191.Any(f => f.Filter!.Contains(id)))
                group191.Filter!.Add(id);
        var magPort = Port("qbz", "mod_magazine", rifle, "mod_magazine");
        var gun = Create(
            "qbz",
            "5cadfbf7ae92152ac412eeef",
            "Norinco QBZ-95 5.8x42 assault rifle",
            "QBZ-95",
            "A bullpup assault rifle chambered in 5.8x42. Its action sits behind the trigger to keep the overall length short.",
            28500,
            1.56,
            Port(
                "qbz",
                "mod_stock_002",
                "61816734d8e3106d9806c1f3",
                "mod_stock_002",
                false,
                "cheek"
            ),
            Port("qbz", "mod_mount", "676177df1f08ed5e8800b7ae", "mod_mount_000", false, "rail"),
            magPort,
            Port("qbz", "mod_barrel", upper, "mod_barrel", true, "barrel", "long", "short"),
            Port("qbz", "mod_pistol_grip", rifle, "mod_pistol_grip", true, "grip"),
            Port(
                "qbz",
                "mod_sight_front",
                "5cadfbf7ae92152ac412eeef",
                "mod_sight_front",
                false,
                "front"
            ),
            Port("qbz", "mod_sight_rear", upper, "mod_sight_rear", false, "rear", "carry")
        );
        var reference = templates.Items[rifle].Properties!;
        gun.Height = 1;
        gun.AmmoCaliber = reference.AmmoCaliber;
        gun.DefAmmo = reference.DefAmmo;
        gun.DefMagType = Key("mag");
        gun.Chambers = reference
            .Chambers!.Select(c => c with { Parent = Key("qbz"), Id = Key("qbz/chamber") })
            .ToList();
        gun.CanSellOnRagfair = false;
        gun.BFirerate = 650;
        gun.RecoilForceUp = 75;
        gun.RecoilForceBack = 215;
        gun.RecoilCamera = reference.RecoilCamera;
        gun.RecoilReturnSpeedHandRotation = reference.RecoilReturnSpeedHandRotation;
        gun.RecoilDampingHandRotation = reference.RecoilDampingHandRotation;
        gun.Ergonomics = 80;
        gun.CenterOfImpact = .014;
        var group = globals.Configuration.Mastering.Single(x => x.Templates.Contains(rifle));
        if (!group.Templates.Contains(Key("qbz")))
            group.Templates = [.. group.Templates, Key("qbz")];
        foreach (
            var primary in templates
                .Items["55d7217a4bdc2d86028b456d"]
                .Properties!.Slots!.Where(x =>
                    x.Name is "FirstPrimaryWeapon" or "SecondPrimaryWeapon"
                )
        )
        foreach (var f in primary.Properties!.Filters!)
            if (!f.Filter!.Contains(Key("qbz")))
                f.Filter.Add(Key("qbz"));
        List<Item> kit = [];
        Add(kit, "delta_qbz", null, null, Key("qbz"));
        foreach (
            var (child, parent, slot) in new[]
            {
                ("barrel", "qbz", "mod_barrel"),
                ("mag", "qbz", "mod_magazine"),
                ("grip", "qbz", "mod_pistol_grip"),
                ("rear", "qbz", "mod_sight_rear"),
                ("front", "qbz", "mod_sight_front"),
            }
        )
        {
            Add(kit, "delta_" + child, "delta_" + parent, slot, Key(child));
        }
        PresetFor("delta_qbz", "QBZ-95", kit);
        foreach (var bot in deltaBots.Types.Values)
        {
            var inv = bot?.BotInventory;
            if (inv?.Equipment == null || inv.Mods == null)
                continue;
            foreach (var pool in inv.Equipment.Values)
                if (pool.TryGetValue(rifle, out var w))
                    pool[Key("qbz")] = w;
            inv.Mods[Key("qbz")] = new()
            {
                ["mod_magazine"] = [Key("mag")],
                ["mod_barrel"] = [Key("barrel")],
                ["mod_sight_front"] = [Key("front")],
                ["mod_sight_rear"] = [Key("rear")],
                ["mod_pistol_grip"] = [Key("grip")],
            };
        }
    }
}
