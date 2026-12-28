using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Inventory;

namespace Hawks.DP12;

internal static class Placement
{
    internal static void Install()
    {
        var h = new Harmony("team.aminus.high-table-battle-pass.dp12.placement");
        foreach (var name in new[] { "CanPlaceItemInContainer", "PlaceItemInInventory" })
        {
            var target = AccessTools.Method(typeof(InventoryHelper), name);
            if (Harmony.GetPatchInfo(target)?.Owners.Contains(h.Id) == true)
                continue;
            h.Patch(target, transpiler: new HarmonyMethod(typeof(Placement), nameof(Route)));
        }
    }

    static IEnumerable<CodeInstruction> Route(
        IEnumerable<CodeInstruction> instructions,
        MethodBase original
    )
    {
        var find = AccessTools.Method(typeof(ContainerExtensions), "FindSlotForItem");
        var index = Array.FindIndex(original.GetParameters(), p => p.Name == "itemWithChildren");
        if (index < 0)
            throw new InvalidOperationException(original.Name);
        foreach (var op in instructions)
        {
            if (!op.Calls(find))
            {
                yield return op;
                continue;
            }
            yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)(index + 1)).MoveLabelsFrom(op);
            yield return CodeInstruction.Call(typeof(Placement), nameof(Choose));
        }
    }

    internal static FindSlotResult Choose(
        int[,] cells,
        int? width,
        int? height,
        IEnumerable<Item> items
    )
    {
        var normal = cells.FindSlotForItem(width, height);
        if (normal.Rotation != true || width is not int w || height is not int h || w <= h)
            return normal;
        if (
            items.First().Template.ToString()
            is not ("6d1212000000000000000001" or "6d1212000000000000000003")
        )
            return normal;
        for (int y = 0; y <= cells.GetLength(0) - h; y++)
        for (int x = 0; x <= cells.GetLength(1) - w; x++)
            if (cells.CanItemBePlacedInContainerAtPosition(y, x, w, h))
                return new FindSlotResult(true, x, y, false);
        return normal;
    }
}
