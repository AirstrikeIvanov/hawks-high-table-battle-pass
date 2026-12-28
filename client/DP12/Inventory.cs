using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Hawks.DP12
{
    public sealed partial class Cycle
    {
        // The 5.0 player inlines IsMultiBarrel. Only delegate a full-chamber
        // reload to the native magazine when it still has space.
        sealed class TubeAcceptance : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(
                    typeof(Weapon),
                    nameof(Weapon.Apply),
                    new[] { typeof(ItemController), typeof(Item), typeof(int), typeof(bool) }
                );

            [PatchPrefix]
            static bool Prefix(
                Weapon __instance,
                ItemController __0,
                Item __1,
                int __2,
                bool __3,
                ref OperationResult __result
            )
            {
                if (
                    !Match(__instance)
                    || __instance.ChamberAmmoCount != 2
                    || __1?.TryCast<Ammo>() == null
                )
                    return true;
                var magazine = __instance.GetCurrentMagazine();
                if (magazine == null || magazine.Count >= magazine.MaxCount)
                    return true;
                __result = magazine.Apply(__0, __1, __2, __3);
                return false;
            }
        }

        static Il2CppSystem.Threading.Tasks.Task<T> Bridge<T>(Task<T> pending)
        {
            var result = new Il2CppSystem.Threading.Tasks.TaskCompletionSource<T>();
            _ = Finish();
            return result.Task;
            async Task Finish()
            {
                try
                {
                    result.TrySetResult(await pending);
                }
                catch (OperationCanceledException)
                {
                    result.TrySetCanceled();
                }
                catch (Exception e)
                {
                    result.TrySetException(new Il2CppSystem.Exception(e.ToString()));
                }
            }
        }

        static int LooseAndLoaded(InventoryController owner, HashSet<string> kinds)
        {
            int Count(CompoundItem root) =>
                root == null
                    ? 0
                    : root.GetAllItems()
                        .Select(i => i.TryCast<Ammo>())
                        .OfType<Ammo>()
                        .Where(a => !a.IsUsed && kinds.Contains(a.TemplateId))
                        .Sum(a => a.StackObjectsCount);
            return Count(owner.Inventory.Equipment) + Count(owner.Inventory.Stash);
        }

        // Keep the original busy/permission checks. Only correct the empty-tube verdict.
        sealed class ChamberOnly : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(
                    typeof(ItemContextInteractionsSwitcher),
                    nameof(ItemContextInteractionsSwitcher.IsInteractive)
                );

            [PatchPostfix]
            static void Postfix(
                ItemContextInteractionsSwitcher __instance,
                EItemInfoButton button,
                ref IResult __result
            )
            {
                if (
                    button != EItemInfoButton.UnloadAmmo
                    || __result == null
                    || !__result.Failed
                    || __result.Error?.ToString()
                        != "InventoryError/You can't unload from this item"
                )
                    return;
                var gun = __instance.Weapon;
                if (Match(gun) && LiveCount(gun) > 0 && !__instance.PlayerBusy)
                    __result = SuccessfulResult.New;
            }
        }

        // Take over only the DP-12 command, before UIFixes schedules its single-slot follow-up.
        static int LiveCount(Weapon gun) =>
            (Live(gun, 0) == null ? 0 : 1) + (Live(gun, 1) == null ? 0 : 1);

        sealed class UnloadPair : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(
                    typeof(EFT.UI.BaseItemContextInteractions),
                    "ExecuteInteractionInternal",
                    new[] { typeof(EItemInfoButton) }
                );

            static readonly HashSet<IntPtr> Pending = new();

            [PatchPrefix]
            static bool Prefix(EFT.UI.BaseItemContextInteractions __instance, EItemInfoButton __0)
            {
                if (
                    __0 != EItemInfoButton.UnloadAmmo
                    || __instance.ItemContext?.Item?.TryCast<Weapon>() is not Weapon gun
                    || !Match(gun)
                )
                    return true;
                var inventory = __instance.ItemUiContext._inventoryController;
                if (inventory == null)
                    return true;
                var blocked =
                    __instance.ItemContext.ViewType == EItemViewType.InventoryDuringMatching;
                __instance._onCloseAction?.Invoke();
                if (!Pending.Add(gun.Pointer))
                    return false;

                _ = Run(__instance, inventory, gun, blocked);
                return false;
            }

            static async Task Run(
                EFT.UI.BaseItemContextInteractions menu,
                InventoryController inventory,
                Weapon gun,
                bool blocked
            )
            {
                try
                {
                    var tube = gun.GetCurrentMagazine();
                    var kinds = new HashSet<string>(
                        gun.GetAllItems()
                            .Select(i => i.TryCast<Ammo>())
                            .OfType<Ammo>()
                            .Where(a => !a.IsUsed)
                            .Select(a => (string)a.TemplateId)
                    );
                    var original = Loose(inventory, kinds, blocked)
                        .ToDictionary(a => a.Id, a => a.StackObjectsCount);
                    int before = LooseAndLoaded(inventory, kinds);
                    int start = LiveCount(gun) + (tube?.Count ?? 0);
                    try
                    {
                        string State() =>
                            $"tube={tube?.Count ?? 0}, c0={Live(gun, 0) != null}, c1={Live(gun, 1) != null}";
                        UnityEngine.Debug.Log($"[Hawks DP12] unload start {State()}");
                        if (
                            tube != null
                            && tube.Count > 0
                            && gun.GetCurrentMagazine()?.Pointer == tube.Pointer
                        )
                        {
                            var moved = await inventory.UnloadMagazine(tube, blocked);
                            if (moved.Failed)
                                UnityEngine.Debug.LogWarning($"[Hawks DP12] tube: {moved.Error}");
                        }
                        UnityEngine.Debug.Log($"[Hawks DP12] after tube {State()}");
                        // Snapshot both identities. Native operations may change slot contents.
                        var rounds = new[] { Live(gun, 1)?.Id, Live(gun, 0)?.Id };
                        foreach (string id in rounds)
                        {
                            if (id == null)
                                continue;
                            int i =
                                Live(gun, 1)?.Id == id ? 1
                                : Live(gun, 0)?.Id == id ? 0
                                : -1;
                            if (i < 0)
                                continue;
                            var round = Live(gun, i);
                            var target = Loose(inventory, kinds, blocked)
                                .Where(a =>
                                    a.StringTemplateId == round.StringTemplateId
                                    && a.SpawnedInSession == round.SpawnedInSession
                                    && a.StackObjectsCount < a.StackMaxSize
                                )
                                .OrderByDescending(a =>
                                    a.StackObjectsCount - original.GetValueOrDefault(a.Id)
                                )
                                .ThenByDescending(a => a.StackMaxSize - a.StackObjectsCount)
                                .FirstOrDefault();
                            if (target != null)
                            {
                                var merge = ItemManipulator.Merge(
                                    round,
                                    target,
                                    inventory,
                                    simulate: true
                                );
                                if (merge.Succeeded)
                                {
                                    var result = await inventory.TryRunNetworkTransaction(merge);
                                    UnityEngine.Debug.Log(
                                        $"[Hawks DP12] merge c{i} success={result.Succeed} {State()}"
                                    );
                                }
                                else
                                    UnityEngine.Debug.LogWarning(
                                        $"[Hawks DP12] merge c{i} rejected: {merge.Error}"
                                    );
                            }
                            if (Live(gun, i)?.Id != id)
                                continue;
                            // Empty inventory, different ammo, full stack, or a refused merge.
                            var slots = new Il2CppSystem.Collections.Generic.List<Slot>();
                            slots.Add(gun.Chambers[i]);
                            var moved = await inventory.UnloadSlots(
                                slots.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<Slot>>(),
                                blocked
                            );
                            if (moved.Failed)
                                UnityEngine.Debug.LogWarning(
                                    $"[Hawks DP12] slot {i}: {moved.Error}"
                                );
                            UnityEngine.Debug.Log($"[Hawks DP12] after slot {i} {State()}");
                        }
                        // Re-read both slots after the native pass. Do not rely on a success
                        // result as evidence that the cartridge actually left the weapon.
                        for (int i = 0; i < 2; i++)
                        {
                            var stuck = Live(gun, i);
                            if (stuck == null || !rounds.Contains(stuck.Id))
                                continue;
                            var targets = new Il2CppSystem.Collections.Generic.List<CompoundItem>();
                            if (inventory.Inventory.Stash != null)
                                targets.Add(inventory.Inventory.Stash);
                            if (!blocked)
                                targets.Add(inventory.Inventory.Equipment);
                            var rescue = ItemManipulator.QuickFindAppropriatePlace(
                                stuck,
                                inventory,
                                targets,
                                ItemManipulator.EMoveItemOrder.MoveToAnotherSide
                                    | ItemManipulator.EMoveItemOrder.IgnoreItemParent,
                                simulate: true
                            );
                            if (rescue.Succeeded)
                                await inventory.TryRunNetworkTransaction(rescue);
                            UnityEngine.Debug.Log($"[Hawks DP12] fallback c{i} {State()}");
                        }
                        if (LiveCount(gun) == 0)
                            Pairs.Remove(gun.Id);
                        int remaining = LiveCount(gun) + (tube?.Count ?? 0);
                        if (remaining > 0)
                            EFT.Communications.NotificationManager.DisplayWarningNotification(
                                $"DP-12: {remaining} round(s) still loaded"
                            );
                        if (remaining < start)
                            await Consolidate(
                                inventory,
                                kinds,
                                original,
                                blocked,
                                start - remaining
                            );
                    }
                    finally
                    {
                        int after = LooseAndLoaded(inventory, kinds);
                        int left = LiveCount(gun) + (tube?.Count ?? 0);
                        UnityEngine.Debug.Log(
                            $"[Hawks DP12] unload gun {start}->{left}, equipment+stash {before}->{after}"
                        );
                        if (before != after || left != 0)
                            UnityEngine.Debug.LogWarning(
                                "[Hawks DP12] incomplete unload or inventory count changed"
                            );
                    }
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogError("[DP-12] " + error);
                }
                finally
                {
                    Pending.Remove(gun.Pointer);
                    try
                    {
                        menu.RequestRedrawForItem();
                    }
                    catch (Exception error)
                    {
                        UnityEngine.Debug.LogError("[DP-12] " + error);
                    }
                }
            }

            static IEnumerable<Ammo> Loose(
                InventoryController inventory,
                HashSet<string> kinds,
                bool blocked
            )
            {
                foreach (
                    var root in new CompoundItem[]
                    {
                        blocked ? null : inventory.Inventory.Equipment,
                        inventory.Inventory.Stash,
                    }
                )
                {
                    if (root == null)
                        continue;
                    foreach (var item in root.GetAllItems())
                        if (
                            item.TryCast<Ammo>() is Ammo a
                            && !a.IsUsed
                            && kinds.Contains(a.TemplateId)
                            && a.CurrentAddress?.TryCast<GridItemAddress>() != null
                        )
                            yield return a;
                }
            }

            static async Task Consolidate(
                InventoryController inventory,
                HashSet<string> kinds,
                Dictionary<string, int> original,
                bool blocked,
                int expected
            )
            {
                int Added(Ammo a) =>
                    Math.Max(0, a.StackObjectsCount - original.GetValueOrDefault(a.Id));
                var parts = Loose(inventory, kinds, blocked).Where(a => Added(a) > 0).ToArray();
                if (parts.Sum(Added) != expected)
                {
                    UnityEngine.Debug.LogWarning(
                        "[Hawks DP12] Loose ammo delta mismatch, skipping consolidation"
                    );
                    return;
                }
                foreach (var group in parts.GroupBy(a => (a.StringTemplateId, a.SpawnedInSession)))
                {
                    int count = group.Sum(Added);
                    // Prefer a new stack, or one that can contain every returned round.
                    var target = group
                        .OrderByDescending(a =>
                            a.StackMaxSize - a.StackObjectsCount + Added(a) >= count
                        )
                        .ThenByDescending(Added)
                        .First();
                    foreach (var src in group)
                    {
                        if (
                            src.Id == target.Id
                            || src.CurrentAddress?.TryCast<GridItemAddress>() == null
                            || target.CurrentAddress?.TryCast<GridItemAddress>() == null
                        )
                            continue;
                        int amount = Math.Min(
                            Added(src),
                            target.StackMaxSize - target.StackObjectsCount
                        );
                        if (amount <= 0)
                            continue;
                        var move = ItemManipulator.TransferMax(
                            src,
                            target,
                            amount,
                            inventory,
                            simulate: true
                        );
                        if (move.Succeeded)
                            await inventory.TryRunNetworkTransaction(move);
                        else
                            UnityEngine.Debug.LogWarning(
                                "[Hawks DP12] Inventory refused stack transfer"
                            );
                    }
                }
            }
        }

        // A completely full tube would bypass LoadWeaponWithAmmo in the stash grid.
        sealed class FullTubeDrop : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(GridView), nameof(GridView.AcceptItem));

            [PatchPrefix]
            static bool Prefix(
                GridView __instance,
                DragItemContext itemContext,
                ItemContext targetItemContext,
                ref Il2CppSystem.Threading.Tasks.Task __result
            )
            {
                if (
                    !(itemContext.Item?.TryCast<Ammo>() is Ammo ammo)
                    || !(
                        __instance.GetTargetItem(targetItemContext)?.TryCast<Weapon>() is Weapon gun
                    )
                    || !Match(gun)
                    || gun.FreeChamberSlotsCount == 0
                    || __instance._itemController is Player.PlayerInventoryController
                )
                    return true;
                var tube = gun.GetCurrentMagazine();
                if (tube != null && tube.Count < tube.MaxCount)
                    return true;
                __result = Bridge(LoadPair.Load(__instance._itemController, gun, ammo, 0));
                return false;
            }
        }

        // The in-hand reload override keeps its animation events. This is the inventory path.
        sealed class LoadPair : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(
                    typeof(ItemController),
                    nameof(ItemController.LoadWeaponWithAmmo)
                );

            [PatchPrefix]
            static bool Prefix(
                ItemController __instance,
                Weapon weapon,
                Ammo ammo,
                int ammoCount,
                ref Il2CppSystem.Threading.Tasks.Task<IResult> __result
            )
            {
                if (
                    !Match(weapon)
                    || ammo == null
                    || ammoCount <= 0
                    || weapon.GetCurrentMagazine() == null
                )
                    return true;
                __result = Bridge(Load(__instance, weapon, ammo, ammoCount));
                return false;
            }

            internal static async Task<IResult> Load(
                ItemController inventory,
                Weapon gun,
                Ammo ammo,
                int tubeLimit
            )
            {
                var tube = gun.GetCurrentMagazine();
                int remaining = ammo.StackObjectsCount;
                int start = remaining;
                int prior = gun.ChamberAmmoCount + (tube?.Count ?? 0);
                IResult result = null;
                for (int i = 0; i < gun.Chambers.Length && remaining > 0; ++i)
                {
                    if (gun.Chambers[i].ContainedItem != null)
                        continue;
                    int before = gun.ChamberAmmoCount;
                    if (!gun.Chambers[i].CanAccept(ammo))
                        return result ?? new FailedResult("DP-12: incompatible ammo");
                    var target = gun.Chambers[i].CreateItemAddress();
                    OperationResult move;
                    if (ammo.StackObjectsCount == 1)
                        move = ItemManipulator.Move(ammo, target, inventory, simulate: true);
                    else
                        move = ItemManipulator.SplitMax(
                            ammo,
                            1,
                            target,
                            inventory,
                            inventory,
                            simulate: true
                        );
                    if (!move.Succeeded || move.Value is IMagOperationResult)
                        return result ?? new FailedResult("DP-12: chamber unavailable");
                    result = await inventory.TryRunNetworkTransaction(move);
                    if (!result.Succeed)
                        return result;
                    if (gun.ChamberAmmoCount != before + 1 || gun.Chambers[i].ContainedItem == null)
                        return new FailedResult("DP-12: chamber transfer not confirmed");
                    remaining = Math.Min(remaining - 1, ammo.StackObjectsCount);
                }
                int needed = tube == null ? 0 : Math.Min(remaining, tube.MaxCount - tube.Count);
                if (inventory is Player.PlayerInventoryController)
                    needed = Math.Min(needed, tubeLimit);
                while (needed > 0 && gun.GetCurrentMagazine()?.Pointer == tube.Pointer)
                {
                    int before = tube.Count;
                    if (inventory is Player.PlayerInventoryController)
                        return await inventory.LoadMagazine(
                            ammo,
                            tube,
                            needed,
                            ignoreRestrictions: true
                        );
                    var transfer = tube.ApplyWithoutRestrictions(
                        inventory,
                        ammo,
                        needed,
                        simulate: true
                    );
                    if (!transfer.Succeeded)
                        return transfer.ToResult();
                    result = await inventory.TryRunNetworkTransaction(transfer);
                    if (!result.Succeed)
                        return result;
                    int moved = tube.Count - before;
                    if (moved <= 0 || moved > needed)
                        return new FailedResult("DP-12: tube transfer not confirmed");
                    remaining -= moved;
                    needed -= moved;
                    if (remaining > 0 && ammo.StackObjectsCount != remaining)
                        return new FailedResult("DP-12: ammo stack changed during transfer");
                }
                int now = gun.ChamberAmmoCount + (tube?.Count ?? 0);
                UnityEngine.Debug.Log(
                    $"[Hawks DP12] load stack {start}->{remaining}, gun {prior}->{now}"
                );
                if (now - prior != start - remaining || needed != 0)
                    return new FailedResult("DP-12: incomplete ammo transfer");
                return result ?? new FailedResult("DP-12: no space");
            }
        }
    }
}
