using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterLuger()
    {
        const string pm = "5448bd6b4bdc2dfc2f8b4569";
        const string pmMag = "5448c12b4bdc2d02308b456f";
        const string pistol9 = "5a7ae0c351dfba0017554310";
        const string gunKey = "p08",
            magKey = "p08_magazine";
        var gun = Id(gunKey);
        var mag = Id(magKey);
        TemplateItemProperties Create(
            string key,
            string donor,
            string title,
            string label,
            string description,
            string zh,
            string zhShort,
            string zhDescription
        )
        {
            var row = templates.Handbook.Items.Single(t => t.Id == donor);
            var result = customItems.CreateItemFromClone(
                new NewItemFromCloneDetails
                {
                    ItemTplToClone = donor,
                    NewId = Id(key),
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
                            ShortName = label,
                            Description = description,
                        },
                        ["ch"] = new()
                        {
                            Name = zh,
                            ShortName = zhShort,
                            Description = zhDescription,
                        },
                    },
                }
            );
            if (!result.Success)
                throw new InvalidOperationException(string.Join(", ", result.Errors));
            var p = templates.Items[Id(key)].Properties!;
            p.Prefab = p.Prefab! with
            {
                Path = "ht_" + key + (key == gunKey ? "_container" : "") + ".bundle",
            };
            p.ConflictingItems = [];
            p.CanSellOnRagfair = key != gunKey;
            return p;
        }

        var m = Create(
            magKey,
            pmMag,
            "Luger P08 9x19 8-round magazine",
            "P08 8",
            "A single-stack eight-round magazine for the Luger P08 pistol.",
            "鲁格 P08 9×19 八发弹匣",
            "P08 8",
            "鲁格 P08 手枪使用的单排八发弹匣。"
        );
        var p = Create(
            gunKey,
            pm,
            "Luger P08 9x19 pistol",
            "P08",
            "A German semi-automatic pistol designed by Georg Luger. Its distinctive toggle joint folds upward as the action cycles.",
            "鲁格 P08 9×19 手枪",
            "P08",
            "格奥尔格·鲁格设计的德国半自动手枪。射击时，标志性的肘节机构向上折起。"
        );
        var nine = templates.Items[pistol9].Properties!;
        p.AmmoCaliber = nine.AmmoCaliber;
        p.DefAmmo = nine.DefAmmo;
        p.DefMagType = mag;
        p.Weight = 0.8;
        m.Weight = 0.07;
        p.Width = 2;
        p.Height = 1;
        m.VisibleAmmoRangesString = "1-8";
        var rounds = nine.Chambers!.First()
            .Properties!.Filters!.SelectMany(f => f.Filter!)
            .Distinct()
            .ToList();
        p.Chambers = p.Chambers!.Select(c =>
                c with
                {
                    Id = Id(gunKey + "/" + c.Name),
                    Parent = gun,
                    Properties = c.Properties! with
                    {
                        Filters = c
                            .Properties.Filters!.Select(f => f with { Filter = [.. rounds] })
                            .ToList(),
                    },
                }
            )
            .ToList();
        p.Slots = p.Slots!.Where(s => s.Name == "mod_magazine")
            .Select(s =>
                s with
                {
                    Id = Id(gunKey + "/" + s.Name),
                    Parent = gun,
                    Properties = s.Properties! with
                    {
                        Filters = s
                            .Properties.Filters!.Select(f => f with { Filter = [mag] })
                            .ToList(),
                    },
                }
            )
            .ToList();
        m.Cartridges = m.Cartridges!.Select(c =>
                c with
                {
                    Id = Id(magKey + "/" + c.Name),
                    Parent = mag,
                    MaxCount = 8,
                    Properties = c.Properties! with
                    {
                        Filters = c
                            .Properties.Filters!.Select(f => f with { Filter = [.. rounds] })
                            .ToList(),
                    },
                }
            )
            .ToList();
        var family = globals.Configuration.Mastering.Single(group =>
            group.Templates.Contains((MongoId)pm)
        );
        if (!family.Templates.Contains(gun))
            family.Templates = [.. family.Templates, gun];
        List<Item> kit = [];
        Add(kit, gunKey, null, null, gun);
        Add(kit, magKey, gunKey, "mod_magazine", mag);
        PresetFor(gunKey, "Luger P08", kit);
    }
}
