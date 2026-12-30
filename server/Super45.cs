using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterSuper45()
    {
        MongoId donor = "5efb0cabfb3e451d70735af5";
        var id = Id("super45");
        const int price = 1650;
        var row = templates.Handbook.Items.Single(h => h.Id == donor);
        var result = customItems.CreateItemFromClone(
            new NewItemFromCloneDetails
            {
                ItemTplToClone = donor,
                NewId = id,
                NewItemName = "hawks_patron_45_super",
                ParentId = templates.Items[donor].Parent,
                HandbookParentId = row.ParentId!,
                HandbookPriceRoubles = price,
                FleaPriceRoubles = price,
                Locales = new()
                {
                    ["en"] = new()
                    {
                        Name = ".45 ACP Super Xtreme Penetrator",
                        ShortName = ".45 ACP Super",
                        Description =
                            "A .45 ACP Super cartridge with a nickel-plated case and a copper projectile with a distinctive cross-shaped tip.",
                    },
                    ["ch"] = new()
                    {
                        Name = ".45 ACP Super Xtreme Penetrator 穿透弹",
                        ShortName = ".45 ACP Super",
                        Description =
                            "一枚采用镀镍弹壳的 .45 ACP Super 弹药，铜制弹头前端呈独特的十字形。",
                    },
                    ["jp"] = new()
                    {
                        Name = ".45 ACP Super Xtreme Penetrator",
                        ShortName = ".45 ACP Super",
                        Description =
                            "ニッケルメッキの薬莢を使用した.45 ACP Super弾。銅製の弾頭は先端が十字形になっている。",
                    },
                },
            }
        );
        if (!result.Success)
            throw new InvalidOperationException(string.Join(", ", result.Errors));
        var ammo = templates.Items[id].Properties!;
        ammo.Prefab = ammo.Prefab! with { Path = "hawks_patron_45_super.bundle" };
        ammo.PenetrationPower = 30;
        ammo.Damage = 82;
        ammo.ArmorDamage = 39;
        ammo.InitialSpeed = 375;
        ammo.BulletMassGram = 12.96;

        ammo.CanSellOnRagfair = true;

        foreach (var item in templates.Items.Values)
        {
            foreach (var chamber in item.Properties?.Chambers ?? [])
            foreach (var rule in chamber.Properties?.Filters ?? [])
                if (rule.Filter?.Contains(donor) == true && !rule.Filter.Contains(id))
                    rule.Filter.Add(id);
            if (item.Parent != "5448bc234bdc2d3c308b4569")
                continue;
            foreach (var magazine in item.Properties?.Cartridges ?? [])
            foreach (var rule in magazine.Properties?.Filters ?? [])
                if (rule.Filter?.Contains(donor) == true && !rule.Filter.Contains(id))
                    rule.Filter.Add(id);
        }
    }
}
