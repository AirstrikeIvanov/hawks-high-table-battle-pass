using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterPencil()
    {
        const string donor = "57e26fc7245977162a14b800";
        var id = Id("pencil");
        var entry = templates.Handbook.Items.Single(x => x.Id == donor);
        var result = customItems.CreateItemFromClone(
            new NewItemFromCloneDetails
            {
                ItemTplToClone = donor,
                NewId = id,
                NewItemName = "weapon_ht_pencil",
                ParentId = templates.Items[donor].Parent,
                HandbookParentId = entry.ParentId!,
                HandbookPriceRoubles = entry.Price,
                FleaPriceRoubles = entry.Price,
                Locales = new()
                {
                    ["en"] = new()
                    {
                        Name = "Wooden pencil",
                        ShortName = "Pencil",
                        Description =
                            "An ordinary hexagonal pencil with an orange lacquer finish, a graphite point and a small eraser. Someone has sharpened it very carefully.",
                    },
                    ["ch"] = new()
                    {
                        Name = "木制铅笔",
                        ShortName = "铅笔",
                        Description =
                            "一支普通的六棱木制铅笔，笔杆刷着橙黄色的漆，尾端带有一小块橡皮。有人把笔尖削得很仔细。",
                    },
                    ["jp"] = new()
                    {
                        Name = "木製の鉛筆",
                        ShortName = "鉛筆",
                        Description =
                            "橙色に塗られた、ごく普通の六角形の鉛筆。軸の端に小さな消しゴムが付いている。誰かが丁寧に芯を削っておいたようだ。",
                    },
                },
            }
        );
        if (!result.Success)
            throw new InvalidOperationException(string.Join(", ", result.Errors));
        var props = templates.Items[id].Properties!;
        props.CanSellOnRagfair = false;
        props.Weight = 0.008;
        props.Prefab = props.Prefab! with { Path = "ht_pencil_container.bundle" };
    }
}
