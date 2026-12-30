using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterDetonics()
    {
        const string colt = "5e81c3cbac2bb513793cdc75";
        const string gunKey = "detonics_main";
        var gun = Id(gunKey);
        var mag = Id("detonics_magazine");
        TemplateItemProperties Make(
            string part,
            string donor,
            string title,
            string label,
            string description,
            string zh,
            string zhShort,
            string zhDescription,
            double weight
        )
        {
            var key = "detonics_" + part;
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
                Path = "ht_" + key + (part == "main" ? "_container" : "") + ".bundle",
            };
            p.CanSellOnRagfair = part != "main";
            p.ConflictingItems = [];
            p.Weight = weight;
            return p;
        }

        Make(
            "barrel",
            "5e81c519cb2b95385c177551",
            "Detonics Combat Master .45 ACP barrel",
            "Detonics .45",
            "A short, tapered .45 ACP barrel for the Detonics Combat Master.",
            "Detonics Combat Master .45 ACP 枪管",
            "Detonics 枪管",
            "用于 Detonics Combat Master 的短锥形枪管。",
            0.114
        );
        Make(
            "pistol_grip",
            "5e81c6bf763d9f754677beff",
            "Detonics Combat Master grip panels",
            "Det. grip",
            "A pair of grip panels cut to fit the compact Detonics frame.",
            "Detonics Combat Master 握把护板",
            "Detonics 护板",
            "为 Detonics 紧凑型底把设计的一对握把护板。",
            0.051
        );
        Make(
            "comp",
            "5ef61964ec7f42238c31e0c1",
            "Detonics Combat Master frame-mounted compensator",
            "Det. comp",
            "A ported compensator that attaches to the frame of the Detonics Combat Master.",
            "Detonics Combat Master 底把式补偿器",
            "Detonics 补偿器",
            "固定在 Detonics Combat Master 底把前端的开孔补偿器。",
            0.105
        );
        var slide = Make(
            "reciever",
            "5e81edc13397a21db957f6a1",
            "Detonics Combat Master slide",
            "Det. slide",
            "A short slide with a distinctive sloping rear profile.",
            "Detonics Combat Master 滑套",
            "Detonics 滑套",
            "尾部带有标志性斜面的短滑套。",
            0.287
        );
        slide.Slots = slide
            .Slots!.Where(s => s.Name is "mod_sight_front" or "mod_sight_rear")
            .Select(s =>
                s with
                {
                    Parent = Id("detonics_reciever"),
                    Id = Id("detonics_reciever/" + s.Name),
                }
            )
            .ToList();
        var m = Make(
            "magazine",
            "5e81c4ca763d9f754677befa",
            "Detonics Combat Master .45 ACP 6-round magazine",
            "Detonics 6",
            "A compact single-stack magazine holding six rounds of .45 ACP.",
            "Detonics Combat Master .45 ACP 六发弹匣",
            "Detonics 6",
            "可容纳六发 .45 ACP 弹药的紧凑型单排弹匣。",
            0.076
        );
        m.VisibleAmmoRangesString = "1-6";
        m.Cartridges = m.Cartridges!.Select(c =>
                c with
                {
                    Id = Id("detonics_magazine/" + c.Name),
                    Parent = mag,
                    MaxCount = 6,
                }
            )
            .ToList();
        var p = Make(
            "main",
            colt,
            "Detonics Combat Master 1911 .45 ACP pistol",
            "Detonics",
            "A compact American single-action .45 ACP pistol based on the 1911 design. Detonics shortened both the frame and slide for concealed carry.",
            "Detonics Combat Master 1911 .45 ACP 手枪",
            "Detonics",
            "以 1911 为基础设计的美国紧凑型单动手枪，为便于隐蔽携带而缩短了底把和滑套。",
            0.221
        );
        p.DefMagType = mag;
        p.Chambers = p.Chambers!.Select(c =>
                c with
                {
                    Id = Id(gunKey + "/" + c.Name),
                    Parent = gun,
                }
            )
            .ToList();
        p.Slots = p.Slots!.Where(s =>
                s.Name
                    is "mod_magazine"
                        or "mod_trigger"
                        or "mod_catch"
                        or "mod_hammer"
                        or "mod_reciever"
                        or "mod_barrel"
                        or "mod_pistol_grip"
                        or "mod_mount_000"
            )
            .Select(s =>
                s with
                {
                    Id = Id(gunKey + "/" + s.Name),
                    Parent = gun,
                    Properties = s.Properties! with
                    {
                        Filters = s
                            .Properties.Filters!.Select(f =>
                                f with
                                {
                                    Filter = s.Name switch
                                    {
                                        "mod_magazine" => [mag, .. f.Filter!.Where(i => i != mag)],
                                        "mod_mount_000" => [Id("detonics_comp")],
                                        "mod_barrel" => [Id("detonics_barrel")],
                                        "mod_pistol_grip" => [Id("detonics_pistol_grip")],
                                        "mod_reciever" => [Id("detonics_reciever")],
                                        _ => [.. f.Filter!],
                                    },
                                }
                            )
                            .ToList(),
                    },
                }
            )
            .ToList();
        var group = globals.Configuration.Mastering.Single(g =>
            g.Templates.Contains((MongoId)colt)
        );
        if (!group.Templates.Contains(gun))
            group.Templates = [.. group.Templates, gun];
        List<Item> kit = [];
        Add(kit, gunKey, null, null, gun);
        foreach (string part in new[] { "barrel", "pistol_grip", "reciever", "magazine" })
            Add(kit, "detonics_" + part, gunKey, "mod_" + part, Id("detonics_" + part));
        Add(kit, "detonics_comp", gunKey, "mod_mount_000", Id("detonics_comp"));
        Add(
            kit,
            "detonics_front",
            "detonics_reciever",
            "mod_sight_front",
            "5e81ee213397a21db957f6a6"
        );
        Add(
            kit,
            "detonics_rear",
            "detonics_reciever",
            "mod_sight_rear",
            "5e81ee4dcb2b95385c177582"
        );
        Add(kit, "detonics_trigger", gunKey, "mod_trigger", "5e81c6a2ac2bb513793cdc7f");
        Add(kit, "detonics_hammer", gunKey, "mod_hammer", "5e81c550763d9f754677befd");
        Add(kit, "detonics_catch", gunKey, "mod_catch", "5e81c539cb2b95385c177553");
        PresetFor(gunKey, "Detonics Combat Master 1911", kit);
    }
}
