using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterDelta()
    {
        using var input = new StreamReader(
            typeof(JohnWick).Assembly.GetManifestResourceStream("ht_bow_items")!
        );
        var bowItems = jsonUtil.Deserialize<Dictionary<string, TemplateItem>>(input.ReadToEnd())!;
        TemplateItemProperties Create(
            string key,
            string category,
            string name,
            string label,
            string description,
            int price
        )
        {
            var item = bowItems[key];
            if (item.Id != Id("delta_" + key))
                throw new InvalidOperationException("Bow definition ID mismatch");
            var result = customItems.CreateItem(
                new NewItemDetails
                {
                    NewItem = item,
                    HandbookParentId = category,
                    HandbookPriceRoubles = price,
                    FleaPriceRoubles = price,
                    Locales = new()
                    {
                        ["en"] = new()
                        {
                            Name = name,
                            ShortName = label,
                            Description = description,
                        },
                    },
                }
            );
            if (!result.Success)
                throw new InvalidOperationException(string.Join(", ", result.Errors));
            return templates.Items[item.Id].Properties!;
        }
        TraderAssort Shop(string key) =>
            deltaTraders
                .GetTrader(
                    bowItems.ContainsKey(key) || key.StartsWith("arrow")
                        ? "54cb50c76803fa8b248b4571"
                        : "58330581ace78e27b8b10cee"
                )!
                .Assort;
        MongoId Key(string name) => Id("delta_" + name);
        void Offer(string key, int price, string? slot = null, string? part = null)
        {
            var shop = Shop(key);
            var sale = Key("offer/" + key);
            shop.Items.Add(
                new Item
                {
                    Id = sale,
                    Template = Key(key),
                    ParentId = "hideout",
                    SlotId = "hideout",
                    Upd = new() { UnlimitedCount = true, StackObjectsCount = 999999 },
                }
            );
            if (part != null)
                shop.Items.Add(
                    new Item
                    {
                        Id = Key("child/" + key),
                        Template = Key(part),
                        ParentId = sale,
                        SlotId = slot,
                    }
                );
            shop.BarterScheme[sale] =
            [
                [new() { Template = "5449016a4bdc2d6f028b456f", Count = price }],
            ];
            shop.LoyalLevelItems[sale] = 1;
        }
        TemplateItemProperties Clone(
            string key,
            MongoId donor,
            string name,
            string label,
            string description,
            int price,
            double weight
        )
        {
            var row = templates.Handbook.Items.Single(h => h.Id == donor);
            var result = customItems.CreateItemFromClone(
                new NewItemFromCloneDetails
                {
                    ItemTplToClone = donor,
                    NewId = Key(key),
                    NewItemName = "hawks_delta_" + key,
                    ParentId = templates.Items[donor].Parent,
                    HandbookParentId = key.StartsWith("arrow")
                        ? Key("category/arrow")
                        : row.ParentId!,
                    HandbookPriceRoubles = price,
                    FleaPriceRoubles = price,
                    Locales = new()
                    {
                        ["en"] = new()
                        {
                            Name = name,
                            ShortName = label,
                            Description = description,
                        },
                    },
                }
            );
            if (!result.Success)
                throw new InvalidOperationException(string.Join(", ", result.Errors));
            var p = templates.Items[Key(key)].Properties!;
            p.Prefab = p.Prefab! with
            {
                Path = "hawks_delta_" + key + (key == "bow" ? "_container" : "") + ".bundle",
            };
            p.Weight = weight;
            return p;
        }
        void Weapon(
            string key,
            TemplateItemProperties p,
            string mastery,
            string title,
            string slot,
            string part,
            int price,
            params (Slot Socket, string Default)[] additions
        )
        {
            var id = Key(key);
            p.CanSellOnRagfair = false;
            foreach (
                var primary in templates
                    .Items["55d7217a4bdc2d86028b456d"]
                    .Properties!.Slots!.Where(s =>
                        s.Name is "FirstPrimaryWeapon" or "SecondPrimaryWeapon"
                    )
            )
            foreach (var rule in primary.Properties!.Filters!)
                if (!rule.Filter!.Contains(id))
                    rule.Filter.Add(id);
            var socket = p.Slots!.Single(x => x.Name == slot);
            socket.Id = Key(key + "/" + slot);
            socket.Parent = id;

            var group = globals.Configuration.Mastering.Single(g => g.Name == mastery);
            if (!group.Templates.Contains(id))
                group.Templates = [.. group.Templates, id];
            List<Item> build = [];
            Add(build, "delta_" + key, null, null, id);
            Add(build, "delta_" + part, "delta_" + key, slot, Key(part));
            // Page 3 grants the assembled bow offer. Parts and arrows remain available.
            foreach (var (mount, child) in additions)
                Add(build, "delta_" + child, "delta_" + key, mount.Name, Key(child));
            PresetFor("delta_" + key, title, build);
        }

        RegisterRaw95();

        const string caliber = "CaliberArrow";
        var arrowCategory = Key("category/arrow");
        var categories = templates.Handbook.Categories;
        var rounds = categories.Single(c => c.Id == "5b47574386f77428ca22b33b");
        if (!categories.Any(c => c.Id == arrowCategory))
        {
            var source = categories.Single(c => c.Id == "6b07fbc1623f88d90700677e");
            categories.Add(
                source with
                {
                    Id = arrowCategory,
                    ParentId = rounds.Id,
                    Order = "160030310",
                }
            );
        }
        foreach (var locale in locales.Global.Values)
            locale.AddTransformer(data =>
            {
                data![arrowCategory.ToString()] = "Arrow";
                data[caliber] = "Arrow";
                data["Arrow"] = "Arrow";
                return data;
            });

        // SOL base health damage scaled from 100 to 440 HP. AmmoTemplate.Damage is integral.
        const int singleArrowDamage = 90 * 440 / 100;
        const int fieldPenetration = 13;
        const int multiArrowDamage = (27 * 440 + 50) / 100;
        void Arrow(
            string key,
            string title,
            string description,
            int price,
            int mass,
            int damage,
            int penetration,
            int armor
        )
        {
            var arrow = Clone(
                key,
                "64b8f7968532cf95ee0a0dbf",
                title,
                title,
                description,
                price,
                mass / 1000d
            );
            arrow.Caliber = caliber;
            arrow.ShowBullet = true;
            arrow.Width = 1;
            arrow.Height = 3;
            arrow.InitialSpeed = 110;
            arrow.PenetrationPower = penetration;
            // Deduct two damage per penetration point above Field before halving. Round half up.
            int penalty = key == "arrowmulti" ? 0 : 2 * Math.Max(0, penetration - fieldPenetration);
            arrow.Damage = (damage - penalty + 1) / 2;
            arrow.BulletMassGram = mass;
            arrow.ArmorDamage = armor;
            arrow.StackMaxSize = 5;
            arrow.RicochetChance = 0;
            arrow.FragmentationChance = 0;
            arrow.Tracer = false;
            arrow.BallisticCoeficient = .16;
            if (key == "arrowmulti")
            {
                arrow.ProjectileCount = 3;
                arrow.BuckshotBullets = 3;
                arrow.AmmoType = "buckshot";
            }
            Offer(key, price);
        }
        Arrow(
            "arrow",
            "Field arrow",
            "A lightweight fletched arrow with a pointed metal tip.",
            460,
            29,
            singleArrowDamage,
            fieldPenetration,
            12
        );
        Arrow(
            "arrow3",
            "AP-3 arrow",
            "A fletched arrow with a hardened point.",
            780,
            30,
            singleArrowDamage,
            23,
            19
        );
        Arrow(
            "arrow4",
            "AP-4 arrow",
            "A penetrating arrow with a narrow reinforced point.",
            1210,
            31,
            singleArrowDamage,
            30,
            24
        );
        Arrow(
            "arrow5",
            "AP-5 arrow",
            "A heavy arrow with a dense piercing tip.",
            1880,
            32,
            singleArrowDamage,
            37,
            30
        );
        Arrow(
            "arrowmulti",
            "Multiple Arrow",
            "A compact cluster of fletched shafts.",
            940,
            33,
            multiArrowDamage,
            9,
            8
        );
        Create(
            "limbs",
            "5b5f75c686f774094242f19f",
            "Standard bow limbs",
            "Standard bow limbs",
            "Standard bow limbs for compound archery.",
            14500
        );
        Offer("limbs", 14500);
        Create(
            "power",
            "5b5f75c686f774094242f19f",
            "Reinforced bow limbs",
            "Reinforced bow limbs",
            "Reinforced bow limbs for compound archery.",
            22000
        );
        Offer("power", 22000);
        Create(
            "dex",
            "5b5f75c686f774094242f19f",
            "Agility bow limbs",
            "Agility bow limbs",
            "Agility bow limbs for compound archery.",
            18500
        );
        Offer("dex", 18500);
        Create(
            "bowgrip",
            "5b5f755f86f77447ec5d770e",
            "Standard bow grip",
            "Standard bow grip",
            "Standard bow grip for compound archery.",
            1700
        );
        Offer("bowgrip", 1700);
        Create(
            "stable",
            "5b5f755f86f77447ec5d770e",
            "Stability bow grip",
            "Stability bow grip",
            "Stability bow grip for compound archery.",
            3800
        );
        Offer("stable", 3800);
        Create(
            "speed",
            "5b5f755f86f77447ec5d770e",
            "Speed bow grip",
            "Speed bow grip",
            "Speed bow grip for compound archery.",
            4100
        );
        Offer("speed", 4100);
        Create(
            "string",
            "5b5f755f86f77447ec5d770e",
            "Standard cam and string set",
            "Standard cam and string set",
            "Standard cam and string set for compound archery.",
            3600
        );
        Offer("string", 3600);
        Create(
            "enhanced",
            "5b5f755f86f77447ec5d770e",
            "Reinforced cam and string set",
            "Reinforced cam and string set",
            "Reinforced cam and string set for compound archery.",
            6800
        );
        Offer("enhanced", 6800);
        Create(
            "rest",
            "5b5f755f86f77447ec5d770e",
            "Standard arrow rest",
            "Standard arrow rest",
            "Standard arrow rest for compound archery.",
            1900
        );
        Offer("rest", 1900);
        Create(
            "lock",
            "5b5f755f86f77447ec5d770e",
            "Locking arrow rest",
            "Locking arrow rest",
            "Locking arrow rest for compound archery.",
            3300
        );
        Offer("lock", 3300);
        Create(
            "rx8",
            "5b5f755f86f77447ec5d770e",
            "RX8 riser",
            "RX8 riser",
            "RX8 riser for compound archery.",
            6200
        );
        Offer("rx8", 6200);
        Create(
            "mag6",
            "5b5f754a86f774094242f19b",
            "RX8 six-arrow magazine",
            "RX8 six-arrow magazine",
            "RX8 six-arrow magazine for compound archery.",
            9700
        );
        Offer("mag6", 9700);
        Create(
            "release",
            "5b5f755f86f77447ec5d770e",
            "Standard bow release",
            "Standard bow release",
            "Standard bow release for compound archery.",
            2600
        );
        Offer("release", 2600);
        Create(
            "bowmatch",
            "5b5f755f86f77447ec5d770e",
            "Competition bow release",
            "Competition bow release",
            "Competition bow release for compound archery.",
            4400
        );
        Offer("bowmatch", 4400);
        Create(
            "rod",
            "5b5f755f86f77447ec5d770e",
            "Bow stabilizer",
            "Bow stabilizer",
            "Bow stabilizer for compound archery.",
            3300
        );
        Offer("rod", 3300);
        Create(
            "heavy",
            "5b5f755f86f77447ec5d770e",
            "Heavy bow stabilizer",
            "Heavy bow stabilizer",
            "Heavy bow stabilizer for compound archery.",
            5100
        );
        Offer("heavy", 5100);
        Create(
            "side",
            "5b5f755f86f77447ec5d770e",
            "Side stabilizer",
            "Side stabilizer",
            "Side stabilizer for compound archery.",
            4600
        );
        Offer("side", 4600);
        Create(
            "pin",
            "5b5f755f86f77447ec5d770e",
            "Bow pin sight",
            "Bow pin sight",
            "Bow pin sight for compound archery.",
            1100
        );
        Offer("pin", 1100);
        Create(
            "smart",
            "5b5f755f86f77447ec5d770e",
            "Smart bow red dot 1x",
            "Smart bow red dot 1x",
            "Smart bow red dot 1x for compound archery.",
            14600
        );
        Offer("smart", 14600);
        Create(
            "zoom",
            "5b5f755f86f77447ec5d770e",
            "Smart bow sight 2-4x",
            "Smart bow sight 2-4x",
            "Smart bow sight 2-4x for compound archery.",
            26400
        );
        Offer("zoom", 26400);
        Create(
            "opticrx",
            "5b5f755f86f77447ec5d770e",
            "RX8 frameless bow sight",
            "RX8 frameless bow sight",
            "RX8 frameless bow sight for compound archery.",
            24800
        );
        Offer("opticrx", 24800);
        var bow = Create(
            "bow",
            "5b5f79eb86f77447ed5636b7",
            "Compound bow",
            "Compound bow",
            "A modern compound bow. Eccentric cams reduce the force required to hold the string at full draw.",
            24500
        );
        Weapon(
            "bow",
            bow,
            "MP-18",
            "Compound bow",
            "mod_barrel",
            "limbs",
            39000,
            (bow.Slots!.Single(s => s.Name == "mod_pistol_grip"), "bowgrip"),
            (bow.Slots!.Single(s => s.Name == "mod_mount_000"), "string"),
            (bow.Slots!.Single(s => s.Name == "mod_mount_001"), "rest"),
            (bow.Slots!.Single(s => s.Name == "mod_mount_002"), "release"),
            (bow.Slots!.Single(s => s.Name == "mod_mount_005"), "pin")
        );
    }
}
