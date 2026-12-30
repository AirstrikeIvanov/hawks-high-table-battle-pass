using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterLongPistol(bool hk)
    {
        string prefix = hk ? "p30l_" : "wildey_";
        string model = hk ? "HK P30L" : "Wildey";
        string caliber = hk ? "9x19" : ".50 AE";
        int capacity = hk ? 15 : 7;
        var donors = new Dictionary<string, string>
        {
            ["main"] = hk ? "6193a720f8ee7e52e42109ed" : "5e81c3cbac2bb513793cdc75",
            ["barrel"] = hk ? "6194ef39de3cdf1d2614a768" : "5e81c519cb2b95385c177551",
            ["reciever"] = hk ? "6193d382ed0429009f543e65" : "5e81edc13397a21db957f6a1",
            ["sight_rear"] = hk ? "6194f2912d2c397d6600348d" : "5e81ee4dcb2b95385c177582",
            ["sight_front"] = hk ? "6194f35c18a3974e5e7421e6" : "5e81ee213397a21db957f6a6",
            ["magazine"] = hk ? "6193d338de3cdf1d2614a6fc" : "5e81c4ca763d9f754677befa",
            ["trigger"] = hk ? "6193d3cded0429009f543e6a" : "5e81c6a2ac2bb513793cdc7f",
            ["hammer"] = hk ? "6193d3be7c6c7b169525f0da" : "5e81c550763d9f754677befd",
            ["catch"] = hk ? "6193d5d4f8ee7e52e4210a1b" : "5e81c539cb2b95385c177553",
        };
        if (!hk)
            donors.Add("pistol_grip", "5e81c6bf763d9f754677beff");
        if (hk)
            donors.Add("muzzle", "5a705e128dc32e000d46d258");
        string[] fixedControls = hk ? ["trigger", "hammer", "catch"] : [];
        var controls = fixedControls.Select(k => templates.Items[donors[k]].Properties!).ToArray();
        foreach (var k in fixedControls)
            donors.Remove(k);
        var ammoBase = templates
            .Items[hk ? "5a7ae0c351dfba0017554310" : "668fe5a998b5ad715703ddd6"]
            .Properties!;
        var rounds = ammoBase
            .Chambers!.First()
            .Properties!.Filters!.SelectMany(f => f.Filter!)
            .Distinct()
            .ToList();
        var root = prefix + "main";
        var gun = Id(root);
        List<Item> kit = [];
        foreach (var (part, donor) in donors)
        {
            string key = prefix + part;
            var id = Id(key);
            var row = templates.Handbook.Items.Single(h => h.Id == donor);
            var label = part switch
            {
                "main" => caliber + " pistol",
                "magazine" => $"{caliber} {capacity}-round magazine",
                "reciever" => "slide",
                "catch" => "slide stop",
                "sight_front" => "front sight",
                "sight_rear" => "rear sight",
                "muzzle" => "muzzle brake",
                "pistol_grip" => "grip",
                _ => part,
            };
            var shortName =
                part == "main"
                    ? model
                    : (hk ? "P30L " : "Wildey ")
                        + (
                            part switch
                            {
                                "magazine" => capacity.ToString(),
                                "barrel" => "Bbl",
                                "reciever" => "Sld",
                                "sight_front" => "FS",
                                "sight_rear" => "RS",
                                "catch" => "Stop",
                                "trigger" => "Trig",
                                "hammer" => "Hmr",
                                "muzzle" => "Brake",
                                "pistol_grip" => "PG",
                                _ => throw new ArgumentOutOfRangeException(nameof(part)),
                            }
                        );
            var title = model + " " + label;
            var result = customItems.CreateItemFromClone(
                new NewItemFromCloneDetails
                {
                    ItemTplToClone = donor,
                    NewId = id,
                    NewItemName = "ht_" + key,
                    ParentId = templates.Items[donor].Parent,
                    HandbookParentId = row.ParentId!,
                    HandbookPriceRoubles = row.Price,
                    FleaPriceRoubles = row.Price,
                    Locales = new()
                    {
                        ["en"] = new()
                        {
                            Name = title,
                            ShortName = shortName,
                            Description = part == "main" ? WeaponText(key, "en") : title + ".",
                        },
                    },
                }
            );
            if (!result.Success)
                throw new InvalidOperationException(string.Join(", ", result.Errors));
            var p = templates.Items[id].Properties!;
            p.Prefab = p.Prefab! with
            {
                Path = "ht_" + key + (part == "main" ? "_container" : "") + ".bundle",
            };
            p.CanSellOnRagfair = part != "main";
            p.ConflictingItems = [];
            if (part == "muzzle")
            {
                p.Recoil = -25;
                p.ExtraSizeLeft = 1;
                p.ExtraSizeForceAdd = false;
            }
            if (part == "barrel")
            {
                var source = templates
                    .Items[hk ? "5a6b5b8a8dc32e001207faf3" : donors["reciever"]]
                    .Properties!;
                p.Slots =
                [
                    source.Slots!.Single(s => s.Name == (hk ? "mod_muzzle" : "mod_sight_front")),
                ];
            }
            if (!hk && part == "reciever")
                p.Slots = p.Slots!.Where(s => s.Name != "mod_sight_front").ToList();
            p.Slots = p.Slots!.Where(s =>
                    s.Name!.StartsWith("mod_") && donors.ContainsKey(s.Name[4..])
                )
                .Select(s =>
                    s with
                    {
                        Id = Id(key + "/" + s.Name),
                        Parent = id,
                        Properties = s.Properties! with
                        {
                            Filters = s
                                .Properties.Filters!.Select(f =>
                                    f with
                                    {
                                        Filter =
                                            s.Name == "mod_muzzle" && hk && part == "barrel"
                                                ? [.. f.Filter!, Id(prefix + "muzzle")]
                                                : [Id(prefix + s.Name![4..])],
                                    }
                                )
                                .ToList(),
                        },
                    }
                )
                .ToList();
            if (part == "main")
            {
                // The P30L barrel carries -1.3%. Wildey uses Rhino 50DS base recoil.
                p.RecoilForceUp = hk ? 420 : 383;
                p.RecoilForceBack = hk ? 302 : 280;
                if (hk)
                {
                    p.Weight = p.Weight + controls.Sum(c => c.Weight);
                    p.Ergonomics = (p.Ergonomics ?? 0) + controls.Sum(c => c.Ergonomics ?? 0);
                }
                p.AmmoCaliber = ammoBase.AmmoCaliber;
                p.DefAmmo = ammoBase.DefAmmo;
                p.DefMagType = Id(prefix + "magazine");
                p.Width = hk ? 2 : 3;
                p.Chambers = p.Chambers!.Select(s =>
                        s with
                        {
                            Id = Id(key + "/" + s.Name),
                            Parent = id,
                            Properties = s.Properties! with
                            {
                                Filters = s
                                    .Properties.Filters!.Select(f =>
                                        f with
                                        {
                                            Filter = [.. rounds],
                                        }
                                    )
                                    .ToList(),
                            },
                        }
                    )
                    .ToList();
                Add(kit, key, null, null, id);
            }
            else
            {
                if (part == "magazine")
                {
                    p.Cartridges = p.Cartridges!.Select(s =>
                            s with
                            {
                                Id = Id(key + "/" + s.Name),
                                Parent = id,
                                MaxCount = capacity,
                                Properties = s.Properties! with
                                {
                                    Filters = s
                                        .Properties.Filters!.Select(f =>
                                            f with
                                            {
                                                Filter = [.. rounds],
                                            }
                                        )
                                        .ToList(),
                                },
                            }
                        )
                        .ToList();
                }
                var parent =
                    part == "muzzle" || (!hk && part == "sight_front") ? prefix + "barrel"
                    : part.StartsWith("sight_") ? prefix + "reciever"
                    : root;
                Add(kit, key, parent, "mod_" + part, id);
            }
        }
        var family = globals.Configuration.Mastering.Single(g =>
            g.Templates.Contains((MongoId)donors["main"])
        );
        if (!family.Templates.Contains(gun))
            family.Templates = [.. family.Templates, gun];
        PresetFor(root, model + " " + caliber, kit);
    }
}
