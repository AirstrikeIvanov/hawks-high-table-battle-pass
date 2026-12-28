using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Hawks.HighTableBattlePass;

public sealed partial class JohnWick
{
    private void RegisterValuables()
    {
        void Register(
            string id,
            string key,
            int height,
            double weight,
            int price,
            LocaleDetails en,
            LocaleDetails ch,
            LocaleDetails jp
        )
        {
            const string donor = "5d235a5986f77443f6329bc6";
            var result = customItems.CreateItemFromClone(
                new NewItemFromCloneDetails
                {
                    ItemTplToClone = donor,
                    NewId = id,
                    NewItemName = "item_valuable_hawks_" + key,
                    ParentId = templates.Items[donor].Parent,
                    HandbookParentId = templates
                        .Handbook.Items.Single(x => x.Id == donor)
                        .ParentId!,
                    HandbookPriceRoubles = price,
                    FleaPriceRoubles = price,
                    Locales = new()
                    {
                        ["en"] = en,
                        ["ch"] = ch,
                        ["jp"] = jp,
                    },
                }
            );
            if (!result.Success)
                throw new InvalidOperationException(string.Join(", ", result.Errors));
            var p = templates.Items[id].Properties!;
            p.Prefab = p.Prefab! with { Path = $"hawks_ht_{key}.bundle" };
            p.Width = 1;
            p.Height = height;
            p.Weight = weight;
            p.CanSellOnRagfair = true;
            p.CanRequireOnRagfair = false;
        }
        static LocaleDetails Text(string name, string label, string description) =>
            new()
            {
                Name = name,
                ShortName = label,
                Description = description,
            };
        Register(
            "690e360c0cbe4be08d240001",
            "gold",
            2,
            1,
            10000000,
            Text("Gold bar (1 kg)", "Gold bar", "A one-kilogram gold bar with a stamped face."),
            Text("金条（1 千克）", "金条", "一块重一千克的金条，正面压有印记。"),
            Text(
                "金の延べ棒（1 kg）",
                "金の延べ棒",
                "表面に刻印のある、重さ1キログラムの金の延べ棒。"
            )
        );
        Register(
            "690e360c0cbe4be08d240002",
            "diamond",
            1,
            .0008,
            7300000,
            Text(
                "Brilliant-cut diamond",
                "Diamond",
                "A loose diamond cut into bright, sharply defined facets."
            ),
            Text("明亮式切割钻石", "裸钻", "一颗未经镶嵌的钻石，明亮式切割使棱面闪闪发光。"),
            Text(
                "ブリリアントカットのダイヤモンド",
                "ダイヤ",
                "くっきりとしたファセットが輝く、台座のないダイヤモンド。"
            )
        );
    }
}
