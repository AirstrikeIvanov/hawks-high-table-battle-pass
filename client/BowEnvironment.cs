using System.Reflection;
using EFT;
using EFT.Animations;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    internal sealed class BowInteract : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(
                typeof(Player.FirearmController),
                "Interact",
                new[] { typeof(bool), typeof(int) }
            );

        [PatchPostfix]
        static void Postfix(Player.FirearmController __instance, bool __0)
        {
            if (controllers.TryGetValue(__instance.Pointer, out var s) && !s.Third)
                s.Rig?.Interaction(__0);
        }
    }

    internal sealed class BowLoot : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(
                typeof(Player.FirearmController),
                "Loot",
                new[] { typeof(bool) }
            );

        [PatchPostfix]
        static void Postfix(Player.FirearmController __instance, bool __0)
        {
            if (controllers.TryGetValue(__instance.Pointer, out var s) && !s.Third)
                s.Rig?.Interaction(__0);
        }
    }

    internal sealed class BowPickup : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(
                typeof(Player.FirearmController),
                "Pickup",
                new[] { typeof(bool) }
            );

        [PatchPostfix]
        static void Postfix(Player.FirearmController __instance, bool __0)
        {
            if (controllers.TryGetValue(__instance.Pointer, out var s) && !s.Third)
                s.Rig?.Interaction(__0);
        }
    }

    internal sealed class NativeObstacles : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(
                typeof(ProceduralWeaponAnimation),
                nameof(ProceduralWeaponAnimation.AvoidObstacles),
                System.Type.EmptyTypes
            );

        [PatchPrefix]
        static void Prefix(ProceduralWeaponAnimation __instance)
        {
            var s = localBow;
            if (
                s?.Rig == null
                || !s.Rig.CanPose
                || s.Third
                || s.Controller._player.ProceduralWeaponAnimation?.Pointer != __instance.Pointer
            )
                return;
            s.Rig.BeforeWall(__instance);
        }

        [PatchPostfix]
        static void Postfix(ProceduralWeaponAnimation __instance)
        {
            var s = localBow;
            if (
                s?.Rig == null
                || !s.Rig.CanPose
                || s.Third
                || s.Controller._player.ProceduralWeaponAnimation?.Pointer != __instance.Pointer
            )
                return;
            s.Rig.AfterWall();
        }
    }
}

internal sealed partial class BowRig
{
    float freeHand;
    bool wall;
    int lastEnvironment = -1,
        collisionFrame = -1;
    Transform nativeWeapon;
    Vector3 preWall,
        postWall;
    Quaternion preRotation,
        wallDelta = Quaternion.identity;

    internal void BeforeWall(ProceduralWeaponAnimation pwa)
    {
        var h = pwa.HandsContainer;
        nativeWeapon = h?.Weapon;
        if (!nativeWeapon)
            nativeWeapon = h?.WeaponRootAnim;
        if (!nativeWeapon)
            nativeWeapon = h?.WeaponRoot;
        if (!nativeWeapon)
            return;
        preWall = nativeWeapon.position;
        preRotation = nativeWeapon.rotation;
    }

    internal void AfterWall()
    {
        if (!nativeWeapon)
            return;
        collisionFrame = Time.frameCount;
        postWall = nativeWeapon.position;
        wallDelta = nativeWeapon.rotation * Quaternion.Inverse(preRotation);
        nativeWeapon = null;
    }

    Vector3 BeforeCollision(Vector3 point) =>
        collisionFrame == Time.frameCount
            ? preWall + Quaternion.Inverse(wallDelta) * (point - postWall)
            : point;

    Quaternion BeforeCollision(Quaternion rotation) =>
        collisionFrame == Time.frameCount ? Quaternion.Inverse(wallDelta) * rotation : rotation;

    int aimState;

    void TraceAim()
    {
        var fc = owner.HandsController?.TryCast<Player.FirearmController>();
        int state =
            (fc != null && fc.IsAiming ? 1 : 0)
            | (Aiming ? 2 : 0)
            | (wall ? 4 : 0)
            | (freeHand >= .01f ? 8 : 0)
            | (follow ? 16 : 0)
            | (sprintLoop ? 32 : 0)
            | (aim >= .99f ? 64 : 0);
        if (state == aimState)
            return;
        int prior = aimState;
        aimState = state;
        if (((prior | state) & 7) == 0)
            return;
        CompoundBow.ReportSight(
            $"Bow ADS native={fc?.IsAiming} sight={SightInstalled} aiming={Aiming} overlap={wall} follow={follow} interaction={freeHand:F2} sprint={sprintLoop} blend={aim:F2}"
        );
    }

    void ReadEnvironment()
    {
        if (lastEnvironment == Time.frameCount)
            return;
        lastEnvironment = Time.frameCount;
        var fc = owner.HandsController?.TryCast<Player.FirearmController>();
        bool interacting =
            Time.time < interactionUntil
            || owner._isUsingLeftHand
            || (fc != null && fc.IsInInteraction());
        // Use only EFT's interruption flag. Carry applies the native transform once.
        wall = fc != null && fc.AimingInterruptedByOverlap;
        if (Aiming && !wall)
        {
            interactionUntil = 0;
            interacting = false;
        }
        freeHand = Mathf.MoveTowards(freeHand, interacting ? 1 : 0, Time.deltaTime * 10);
    }

    void Carry(Transform tr, Vector3 pos, Quaternion facing, Quaternion turn)
    {
        float h = Mathf.SmoothStep(0, 1, freeHand);
        pos += facing * (new Vector3(.16f, -.14f, -.055f) * h);
        var rot = facing * Quaternion.AngleAxis(-14 * h, Vector3.forward) * turn;
        RememberBow(pos, rot);
        if (collisionFrame == Time.frameCount)
        {
            pos = postWall + wallDelta * (pos - preWall);
            rot = wallDelta * rot;
        }
        tr.SetPositionAndRotation(pos, rot);
    }
}
