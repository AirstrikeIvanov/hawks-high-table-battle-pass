using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterContender()
    {
        const string mp = "61f7c9e189e6fb1a5e3ea78d",
            tube = "61f4012adfc9f01a816adda1";
        const string pistol = "5e81c3cbac2bb513793cdc75";
        var gun = Id("contender");
        var barrel = Id("contender_barrel");
        TemplateItemProperties Clone(
            string key,
            string donor,
            string category,
            string title,
            string label,
            string description
        )
        {
            var source = templates.Handbook.Items.Single(x => x.Id == donor);
            var result = customItems.CreateItemFromClone(
                new NewItemFromCloneDetails
                {
                    ItemTplToClone = donor,
                    NewId = Id(key),
                    NewItemName = "ht_" + key,
                    ParentId = templates.Items[category].Parent,
                    HandbookParentId = templates
                        .Handbook.Items.Single(x => x.Id == category)
                        .ParentId!,
                    HandbookPriceRoubles = source.Price,
                    FleaPriceRoubles = source.Price,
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
            var p = templates.Items[Id(key)].Properties!;
            p.Prefab = p.Prefab! with
            {
                Path = "ht_" + key + (key == "contender" ? "_container" : "") + ".bundle",
            };
            p.ConflictingItems = [];
            return p;
        }
        var b = Clone(
            "contender_barrel",
            tube,
            tube,
            "Thompson/Center 7.62x51 barrel",
            "T/C 7.62",
            "A rifled 7.62x51 barrel for a break-action handgun."
        );
        b.Slots = [];
        b.Width = 3;
        b.ExtraSizeLeft = 1;
        var g = Clone(
            "contender",
            mp,
            pistol,
            "Thompson/Center Contender 7.62x51 single-shot pistol",
            "Contender",
            "A single-shot hunting pistol with a break-open action and an exposed hammer."
        );
        g.WeapClass = templates.Items[pistol].Properties!.WeapClass;
        g.AmmoCaliber = "Caliber762x51";
        g.DefAmmo = "58dd3ad986f77403051cba8f";
        g.CanSellOnRagfair = false;
        var ammo = templates
            .Items.Values.Where(t =>
                t.Properties?.Caliber == g.AmmoCaliber
                && t.Parent == templates.Items["58dd3ad986f77403051cba8f"].Parent
            )
            .Select(t => t.Id)
            .ToList();
        g.Chambers = g.Chambers!.Select(s =>
                s with
                {
                    Parent = gun,
                    Id = Id("contender/" + s.Name),
                    Properties = s.Properties! with
                    {
                        Filters = s
                            .Properties.Filters!.Select(f => f with { Filter = [.. ammo] })
                            .ToList(),
                    },
                }
            )
            .ToList();
        g.Slots = g.Slots!.Where(s => s.Name == "mod_barrel")
            .Select(s =>
                s with
                {
                    Parent = gun,
                    Id = Id("contender/" + s.Name),
                    Properties = s.Properties! with
                    {
                        Filters = s
                            .Properties.Filters!.Select(f => f with { Filter = [barrel] })
                            .ToList(),
                    },
                }
            )
            .ToList();
        var group = globals.Configuration.Mastering.Single(x => x.Templates.Contains((MongoId)mp));
        if (!group.Templates.Contains(gun))
            group.Templates = [.. group.Templates, gun];
        List<Item> kit = [];
        Add(kit, "contender", null, null, gun);
        Add(kit, "contender_barrel", "contender", "mod_barrel", barrel);
        PresetFor("contender", "Thompson/Center Contender", kit);
    }
}
