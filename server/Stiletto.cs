using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterStiletto()
    {
        const string donor = "68f244ae22c8979ee308f4d8";
        var id = Id("stiletto");
        var entry = templates.Handbook.Items.Single(x => x.Id == donor);
        var result = customItems.CreateItemFromClone(
            new NewItemFromCloneDetails
            {
                ItemTplToClone = donor,
                NewId = id,
                NewItemName = "weapon_ht_stiletto",
                ParentId = templates.Items[donor].Parent,
                HandbookParentId = entry.ParentId!,
                HandbookPriceRoubles = entry.Price,
                FleaPriceRoubles = entry.Price,
                Locales = new()
                {
                    ["en"] = new()
                    {
                        Name = "Italian stiletto switchblade",
                        ShortName = "Stiletto",
                        Description =
                            "An Italian folding knife with a narrow, pointed blade that swings out to the side at the push of a button.",
                    },
                    ["ch"] = new()
                    {
                        Name = "意大利侧跳折刀",
                        ShortName = "短剑",
                        Description =
                            "一把意大利式自动折刀。按下按钮，细长的尖刃便从刀柄侧面弹出。",
                    },
                    ["jp"] = new()
                    {
                        Name = "イタリアン・スティレット",
                        ShortName = "スティレット",
                        Description =
                            "ボタンを押すと、細く鋭い刃が柄の側面から飛び出すイタリア式の折りたたみナイフ。",
                    },
                },
            }
        );
        if (!result.Success)
            throw new InvalidOperationException(string.Join(", ", result.Errors));
        var props = templates.Items[id].Properties!;
        props.CanSellOnRagfair = false;
        props.Prefab = props.Prefab! with { Path = "hawks_ht_stiletto_container.bundle" };
    }
}
