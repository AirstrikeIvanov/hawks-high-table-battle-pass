using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Modding.Custom;

namespace Hawks.HighTableBattlePass;

internal static class GoldDogTag
{
    internal static readonly MongoId ItemId = JohnWick.Id("gold_usec");
    internal static readonly MongoId WornId = JohnWick.Id("gold_usec_worn");
    internal static readonly MongoId StyleId = JohnWick.Id("gold_usec_style");
    private static readonly MongoId Donor = "6a354a6240e6797a930312e5";
    private const string Model = "hawks_high_table_usec_gold";

    internal static void Register(CustomItemService service, TemplateTable db, LocaleTable locales)
    {
        if (
            db.Items.ContainsKey(ItemId)
            && db.Items.ContainsKey(WornId)
            && db.Customization.ContainsKey(StyleId)
        )
            return;
        // Keep the original reward ID for existing copies in stashes and unclaimed mail.
        // A presentation tag has no raid victim. Only the equipped version uses owner data.
        RegisterTemplate(ItemId, Model, false);
        RegisterTemplate(WornId, Model + "_worn", true);

        void RegisterTemplate(MongoId id, string name, bool ownerData)
        {
            var source = db.Items[Donor];
            var row = db.Handbook.Items.Single(x => x.Id == Donor);
            // Highest vanilla handbook and market bases in SPT 5.0.0, independent of economy mods.
            var result = service.CreateItemFromClone(
                new NewItemFromCloneDetails
                {
                    ItemTplToClone = Donor,
                    NewId = id,
                    NewItemName = name,
                    ParentId = source.Parent,
                    HandbookParentId = row.ParentId!,
                    HandbookPriceRoubles = 1284,
                    FleaPriceRoubles = 1926,
                    Locales = new()
                    {
                        ["en"] = new()
                        {
                            Name = "Solid gold USEC dogtag",
                            ShortName = "Gold USEC",
                            Description =
                                "A solid gold USEC identification tag bearing the seal of the High Table.",
                        },
                        ["ch"] = new()
                        {
                            Name = "纯金 USEC 狗牌",
                            ShortName = "纯金 USEC",
                            Description = "一枚刻有高桌徽记的纯金 USEC 身份识别牌。",
                        },
                        ["jp"] = new()
                        {
                            Name = "純金製USECドッグタグ",
                            ShortName = "純金USEC",
                            Description = "ハイテーブルの紋章が刻まれた純金製のUSEC認識票。",
                        },
                    },
                }
            );
            if (!result.Success)
                throw new InvalidOperationException(string.Join(", ", result.Errors));
            var props = db.Items[id].Properties!;
            props.Prefab = props.Prefab! with { Path = Model + ".bundle" };
            props.DogTagQualities = ownerData;
            if (!ownerData)
                props.CanSellOnRagfair = true;
        }

        var standard = db.Customization["674731d1170146228c0d222a"];
        db.Customization.Add(
            StyleId,
            standard with
            {
                Id = StyleId,
                Name = Model,
                Properties = new()
                {
                    Name = Model,
                    ShortName = Model,
                    Description = Model,
                    ProfileVersions = [],
                    ProfileVersionsIgnoresSide = [],
                    ShopCustomizationUrl = "",
                    AvailableAsDefault = false,
                    UsecTemplateId = WornId,
                    Side = ["Usec"],
                },
            }
        );
        foreach (var locale in locales.Global.Values)
            locale.AddTransformer(data =>
            {
                foreach (var suffix in new[] { " Name", " ShortName", " Description" })
                    if (data!.TryGetValue(ItemId + suffix, out var label))
                        data[StyleId + suffix] = label;
                return data;
            });
        foreach (var item in db.Items.Values)
        {
            foreach (var slot in item.Properties?.Slots ?? [])
            foreach (var filter in slot.Properties?.Filters ?? [])
                if (filter.Filter?.Contains(Donor) == true && !filter.Filter.Contains(WornId))
                    filter.Filter.Add(WornId);
            foreach (var grid in item.Properties?.Grids ?? [])
            foreach (var filter in grid.Properties?.Filters ?? [])
            {
                foreach (var tag in new[] { ItemId, WornId })
                {
                    if (filter.Filter?.Contains(Donor) == true && !filter.Filter.Contains(tag))
                        filter.Filter.Add(tag);
                    if (
                        filter.ExcludedFilter?.Contains(Donor) == true
                        && !filter.ExcludedFilter.Contains(tag)
                    )
                        filter.ExcludedFilter.Add(tag);
                }
            }
        }
    }
}
