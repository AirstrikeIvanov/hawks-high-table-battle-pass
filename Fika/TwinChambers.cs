using System;
using System.Reflection;
using EFT.InventoryLogic;
using Fika.Core.Main.ObservedClasses.HandsControllers;
using Fika.Core.Networking.Packets.FirearmController.SubPackets;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Hawks.HighTableBattlePass.Sync;

// Fika 3 consumes chamber zero and attempts a single-shell feed.
// Route that removal to the actual chamber and let the DP-12 feed both on return.
internal sealed class TwinChambers : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(
            typeof(ObservedFirearmController),
            "HandleObservedShot",
            new[] { typeof(ShotInfoPacket).MakeByRefType(), typeof(InventoryController) }
        ) ?? throw new MissingMethodException("Fika HandleObservedShot");

    sealed class Scope
    {
        internal Weapon Gun;
        internal Slot Left,
            Right;
        internal StackSlot Previous;
        internal bool Restored;

        internal void Restore()
        {
            if (Restored)
                return;
            Hawks.DP12.Cycle.DeferredFeed = Previous;
            if (Left != null)
            {
                Gun.Chambers[0] = Left;
                Gun.Chambers[1] = Right;
            }
            Restored = true;
        }
    }

    [PatchPrefix]
    static void Before(
        ObservedFirearmController __instance,
        in ShotInfoPacket __0,
        out Scope __state
    )
    {
        __state = null;
        var w = __instance.Weapon;
        if (
            w == null
            || __0.UnderbarrelShot
            || __0.ChamberIndex is < 0 or > 1
            || w.TemplateId.ToString()
                is not ("6d1212000000000000000001" or "6d1212000000000000000003")
            || w.Chambers.Length != 2
        )
            return;
        var scope = __state = new Scope { Gun = w, Previous = Hawks.DP12.Cycle.DeferredFeed };
        Hawks.DP12.Cycle.DeferredFeed = w.GetCurrentMagazine()?.Cartridges;
        if (__0.ChamberIndex == 1)
        {
            scope.Left = w.Chambers[0];
            scope.Right = w.Chambers[1];
            w.Chambers[0] = scope.Right;
            w.Chambers[1] = scope.Left;
        }
    }

    [PatchFinalizer]
    static void Restore(Scope __state) => __state?.Restore();

    [PatchPostfix]
    static void After(ObservedFirearmController __instance, Scope __state)
    {
        if (__state == null)
            return;
        __state.Restore();
        var w = __state.Gun;
        if (w.ChamberAmmoCount != 0)
            return;
        for (int i = 0; i < 2; i++)
        {
            var round = Hawks.DP12.Cycle.Feed(w, __instance._player, i);
            if (round != null)
                __instance.WeaponManager?.SetRoundIntoWeapon(round, i);
        }
        __instance.FirearmsAnimator.SetAmmoInChamber(w.ChamberAmmoCount);
        __instance.FirearmsAnimator.SetAmmoOnMag(w.GetCurrentMagazineCount());
    }
}
