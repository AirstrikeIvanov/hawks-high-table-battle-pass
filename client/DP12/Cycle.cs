using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using FC = EFT.Player.FirearmController;
using Phase = Hawks.DP12.PairCycle.Stroke;
using Shot = EFT.Player.FirearmController.FireOperationBase.SingleShotData;

namespace Hawks.DP12
{
    internal static class Bootstrap
    {
        internal static Hawks.HighTableBattlePass.Plugin Instance;
    }

    public sealed partial class Cycle : UnityEngine.MonoBehaviour
    {
        public Cycle(System.IntPtr pointer)
            : base(pointer) { }

        internal BepInEx.Configuration.ConfigFile Config => Bootstrap.Instance.Config;
        private BepInEx.Logging.ManualLogSource Logger => Bootstrap.Instance.Log;
        const string Id = "6d1212000000000000000001";

        static bool Match(Weapon w) =>
            w != null
            && (w.TemplateId == Id || w.TemplateId == "6d1212000000000000000003")
            && w.Chambers.Length == 2;

        // WeaponTemplate.ShotgunDispersion is int. Use the float shot cache only
        // for this trigger event and preserve the native attachment multiplier.
        const float Pattern = 0.554f;

        static float PelletCone(float accuracyDelta) =>
            Math.Max(0.01f, Pattern * (1f + accuracyDelta));

        static bool loggedPattern;
        static readonly Dictionary<string, PairCycle> Pairs = new();

        static Ammo Live(Weapon w, int i)
        {
            var round = w.Chambers[i].ContainedItem?.TryCast<Ammo>();
            return round != null && !round.IsUsed ? round : null;
        }

        static Phase Plan(Weapon w)
        {
            if (!Pairs.TryGetValue(w.Id, out var pair))
                Pairs[w.Id] = pair = new PairCycle();
            return pair.Plan(Live(w, 0)?.Id, Live(w, 1)?.Id, w.GetCurrentMagazineCount() > 0);
        }

        void OnDestroy()
        {
            Active.Clear();
            Shots.Clear();
            Reloads.Clear();
            Pairs.Clear();
        }

        static readonly Dictionary<IntPtr, Phase> Shots = new();

        void Awake()
        {
            var hooks = new ModulePatch[]
            {
                new TubeAcceptance(),
                new ChamberOnly(),
                new UnloadPair(),
                new FullTubeDrop(),
                new LoadPair(),
                new Draw(),
                new DelayTransfer(),
                new ChargeDraw(),
                new StartTube(),
                new StopTube(),
                new InsertShell(),
                new ChargeTube(),
                new SelectAmmo(),
                new Inventory(),
                new Animate(),
                new Fire(),
                new Retain(),
                new Eject(),
                new PumpFeed(),
                new Trigger(),
                new EndShot(),
                new ResetShot(),
            };
            try
            {
                foreach (var hook in hooks)
                    hook.Enable();
                Logger.LogInfo("DP-12 twin chamber cycle ready (confirmed pair)");
            }
            catch
            {
                foreach (var hook in hooks)
                    hook.Disable();
                throw;
            }
        }

        internal static StackSlot DeferredFeed
        {
            get => Draw.Deferred;
            set => Draw.Deferred = value;
        }

        internal static Ammo Feed(Weapon w, Player p, int index)
        {
            var mag = w.GetCurrentMagazine();
            var slot = w.Chambers[index];
            if (
                slot.ContainedItem != null
                || mag == null
                || mag.Count == 0
                || !mag.IsAmmoCompatible(w.Chambers)
            )
                return null;
            var move = mag.Cartridges.PopTo(p.InventoryController, slot.CreateItemAddress());
            return move.Succeeded ? move.Value.ResultItem?.TryCast<Ammo>() : null;
        }

        // Leave the donor draw parameters intact. Only skip its final eager
        // magazine transfer for healthy twin chambers.
        sealed class Draw : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(
                    typeof(FC.SpawnOperation),
                    "Start",
                    new Type[] { typeof(Il2CppSystem.Action) }
                );

            // EFT skips SetFireMode on single-mode weapons. The donor SPAWN
            // state needs a valid mode before it can select a charging clip.
            [ThreadStatic]
            internal static StackSlot Deferred;

            [PatchPrefix]
            static void Prefix(FC.SpawnOperation __instance, out StackSlot __state)
            {
                __state = Deferred;
                Deferred = null;
                var gun = __instance.Weapon;
                if (!Match(gun))
                    return;
                __instance.FirearmsAnimator.SetFireMode(
                    Weapon.EFireMode.semiauto,
                    skipAnimation: true
                );
                if (gun.MalfState.State == Weapon.EMalfunctionState.None)
                    Deferred = gun.GetCurrentMagazine()?.Cartridges;
            }

            [PatchFinalizer]
            static void Finalizer(StackSlot __state) => Deferred = __state;
        }

        sealed class DelayTransfer : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(StackSlot), nameof(StackSlot.PopTo));

            [PatchPrefix]
            static bool Prefix(
                StackSlot __instance,
                ref Diz.LanguageExtensions.OperationResult<IItemOperationResult> __result
            )
            {
                if (Draw.Deferred == null || Draw.Deferred.Pointer != __instance.Pointer)
                    return true;
                __result = new Diz.LanguageExtensions.OperationResult<IItemOperationResult>(
                    new Diz.LanguageExtensions.Error()
                );
                return false;
            }
        }

        sealed class ChargeDraw : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.SpawnOperation), "OnAddAmmoInChamber");

            [PatchPrefix]
            static bool Prefix(FC.SpawnOperation __instance)
            {
                var op = __instance;
                if (
                    !Match(op.Weapon)
                    || op._ammoFromMagToChamber != null
                    || op.Weapon.MalfState.State != Weapon.EMalfunctionState.None
                )
                    return true;
                if (
                    !op._ammoCompatible
                    || op.Controller.AmmoInChamberOnSpawn != 0
                    || op.Weapon.ChamberAmmoCount != 0
                    || op._currentMagazine?.Pointer != op.Weapon.GetCurrentMagazine()?.Pointer
                )
                    return false;
                var left = Feed(op.Weapon, op.Player, 0);
                if (left == null)
                    return false;
                var right = Feed(op.Weapon, op.Player, 1);
                op.Firearms.RemoveAllShells();
                op.Player.UpdatePhones();
                op.Firearms.SetRoundIntoWeapon(left, 0);
                if (right != null)
                    op.Firearms.SetRoundIntoWeapon(right, 1);
                op.FirearmsAnimator.SetAmmoOnMag(op.Weapon.GetCurrentMagazineCount());
                op.FirearmsAnimator.SetAmmoInChamber(op.Weapon.ChamberAmmoCount);
                return false;
            }
        }

        // Normal DP-12 reload: fill the tube first, then charge on pump return.
        // The donor's regular nonempty tube loop remains in charge of topping off.
        sealed class TubePhase
        {
            public bool WaitingForPump;
        }

        static readonly Dictionary<IntPtr, TubePhase> Reloads = new();

        sealed class StartTube : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.ReloadInternalMagOperation), "Prepare");

            [PatchPrefix]
            static bool Prefix(FC.ReloadInternalMagOperation __instance)
            {
                var op = __instance;
                Reloads.Remove(op.Pointer);
                if (!Match(op.Weapon) || op.Weapon.MalfState.State != Weapon.EMalfunctionState.None)
                    return true;
                Track(op);
                if (op.Weapon.ChamberAmmoCount != 0)
                    return true;
                if (Reloads.Count > 128)
                    Reloads.Clear();
                Reloads.Add(op.Pointer, new TubePhase());
                op.FirearmsAnimator.SetAmmoInChamber(0);
                op.FirearmsAnimator.SetAmmoOnMag(op._magazine.Count);
                return false;
            }
        }

        static void CloseLoop(FC.ReloadInternalMagOperation op, TubePhase phase)
        {
            if (op._magazine.Count == 0)
            {
                Reloads.Remove(op.Pointer);
                op.ReloadAborted = true;
                op.SwitchToIdle();
                return;
            }
            phase.WaitingForPump = true;
            op.FirearmsAnimator.SetCanReload(false);
        }

        sealed class StopTube : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.ReloadInternalMagBase), "SetTriggerPressed");

            [PatchPostfix]
            static void Postfix(FC.ReloadInternalMagBase __instance)
            {
                if (
                    __instance.TryCast<FC.ReloadInternalMagOperation>()
                        is FC.ReloadInternalMagOperation op
                    && op.ReloadAborted
                    && Reloads.TryGetValue(op.Pointer, out var phase)
                    && !phase.WaitingForPump
                    && op._magazine.Count > 0
                )
                    CloseLoop(op, phase);
            }
        }

        sealed class InsertShell : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.ReloadInternalMagOperation), "AddAmmoToMag");

            [PatchPrefix]
            static bool Prefix(FC.ReloadInternalMagOperation __instance)
            {
                var op = __instance;
                if (!Match(op.Weapon) || !Reloads.TryGetValue(op.Pointer, out var phase))
                    return true;
                if (phase.WaitingForPump)
                    return false;
                op.CanAbort = true;
                if (op.ReloadAborted || !op.CanReload())
                {
                    CloseLoop(op, phase);
                    return false;
                }
                var inv = op.Player.InventoryController;
                // Commit exactly this insertion. Leave AmmoToLoadIntoMag at zero
                // so the stock final Commit cannot charge the pack a second time.
                var result = op._ammoPack.LoadAmmo(
                    inv,
                    inv,
                    op._magazine.Cartridges.CreateItemAddress()
                );
                if (!result.Succeeded)
                {
                    op.ReloadAborted = true;
                    CloseLoop(op, phase);
                    return false;
                }
                result.Value.RaiseEvents(inv, CommandStatus.Begin);
                result.Value.RaiseEvents(inv, CommandStatus.Succeed);
                op.FirearmsAnimator.SetAmmoOnMag(op._magazine.Count);
                op.Player.ExecuteSkill(() => op.Player.Skills.RaidLoadedAmmoAction.Complete());
                if (op._magazine.Count >= 2 || !op.CanReload() || op.ReloadAborted)
                    CloseLoop(op, phase);
                return false;
            }
        }

        sealed class ChargeTube : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.ReloadInternalMagOperation), "OnAddAmmoInChamber");

            [PatchPrefix]
            static bool Prefix(FC.ReloadInternalMagOperation __instance)
            {
                var op = __instance;
                if (!Match(op.Weapon) || !Reloads.TryGetValue(op.Pointer, out var phase))
                    return true;
                if (!phase.WaitingForPump || op._addedAmmoToChamber)
                    return false;
                Reloads.Remove(op.Pointer);
                op._addedAmmoToChamber = true;
                var w = op.Weapon;
                if (
                    op._magazine?.Pointer != w.GetCurrentMagazine()?.Pointer
                    || w.ChamberAmmoCount != 0
                    || w.MalfState.State != Weapon.EMalfunctionState.None
                )
                {
                    op.ReloadAborted = true;
                    op.SwitchToIdle();
                    return false;
                }
                var first = Feed(w, op.Player, 0);
                if (first != null)
                {
                    var second = Feed(w, op.Player, 1);
                    op.Firearms.RemoveAllShells();
                    op.Firearms.SetRoundIntoWeapon(first, 0);
                    if (second != null)
                        op.Firearms.SetRoundIntoWeapon(second, 1);
                    op.Player.ExecuteSkill(() => op.Player.Skills.WeaponChamberAction.Complete(w));
                }
                else
                    op.ReloadAborted = true;
                op.FirearmsAnimator.SetAmmoOnMag(op._magazine.Count);
                op.FirearmsAnimator.SetAmmoInChamber(w.ChamberAmmoCount);
                if (op.ReloadAborted || !op.CanReload())
                    op.SwitchToIdle();
                else
                    op.FirearmsAnimator.SetCanReload(true);
                return false;
            }
        }

        sealed class SelectAmmo : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperationBase), "GetAmmoForSingleShot");

            [PatchPostfix]
            static void Postfix(
                FC.FireOperationBase __instance,
                ref Ammo ammoToFire,
                ref Ammo ammoToChamber
            )
            {
                var w = __instance.Weapon;
                if (!Match(w))
                    return;
                if (w.MalfState.State != Weapon.EMalfunctionState.None)
                    return;
                var next = Plan(w);
                if (next == null)
                    return;
                ammoToFire = Live(w, next.Barrel);
                ammoToChamber = null;
            }
        }

        sealed class Inventory : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(
                    typeof(FC.FireOperationBase),
                    "ProcessInventoryOperationsForSingleShot"
                );

            [PatchPrefix]
            static bool Prefix(
                FC.FireOperationBase __instance,
                Weapon.EMalfunctionState malfState,
                ref Shot __result
            )
            {
                var w = __instance.Weapon;
                if (!Match(w) || !(__instance.TryCast<FC.FireOperation>() is FC.FireOperation op))
                    return true;
                Shots.Remove(op.Pointer);
                if (malfState != Weapon.EMalfunctionState.None)
                    return true;
                var phase = Plan(w);
                if (phase == null)
                    return true;
                op.Controller.CurrentChamberIndex = phase.Barrel;
                var slot = w.Chambers[phase.Barrel];
                var ammo = slot.ContainedItem?.TryCast<Ammo>();
                var mag = w.GetCurrentMagazine();
                var data = new Shot
                {
                    AmmoCountInChamberBeforeShot = w.ChamberAmmoCount,
                    AmmoCountInMagBeforeShot = w.GetCurrentMagazineCount(),
                    IsAmmoCompatible = mag == null || mag.IsAmmoCompatible(w.Chambers),
                    AmmoToFire = ammo,
                };
                if (ammo == null || ammo.IsUsed || !slot.RemoveItem().Succeeded)
                    return true;
                Shots[op.Pointer] = phase;
                ammo.IsUsed = true;
                data.AmmoCountInChamberAfterShot = w.ChamberAmmoCount;
                data.AmmoCountInMagAfterShot = w.GetCurrentMagazineCount();
                __result = data;
                return false;
            }
        }

        static string ShotState(Phase phase) => phase.Pump ? "Hands.FIRE" : "Hands.SA FIRE";

        static void PlayStroke(FC.FireOperation op, Phase phase)
        {
            var a = op.FirearmsAnimator;
            // M3's PA and SA branches use different FireMode conditions.
            a.SetFireMode(
                phase.Pump ? Weapon.EFireMode.single : Weapon.EFireMode.semiauto,
                skipAnimation: true
            );
            a.Animator.Play(ShotState(phase), 1, 0f);
        }

        sealed class Animate : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperation), "StartFireAnimation");

            [PatchPrefix]
            static bool Prefix(FC.FireOperation __instance)
            {
                if (
                    !Match(__instance.Weapon)
                    || __instance.Weapon.MalfState.State != Weapon.EMalfunctionState.None
                    || !Shots.TryGetValue(__instance.Pointer, out var phase)
                )
                    return true;
                __instance._secondShotPlanned = false;
                __instance._canQueueSecondShot = false;
                __instance._readyToExit = false;
                Track(__instance);
                PlayStroke(__instance, phase);
                return false;
            }
        }

        sealed class Fire : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperation), "OnFireEvent");

            [PatchPrefix]
            static bool Prefix(FC.FireOperation __instance)
            {
                var op = __instance;
                if (!Match(op.Weapon) || !Shots.TryGetValue(op.Pointer, out var phase))
                    return true;
                if (phase.Fired || op._isShotFired)
                    return false;
                op._isShotFired = true;
                var ammo = op._singleShotData.AmmoToFire;
                if (ammo.ProjectileCount > 1)
                {
                    var controller = op.Controller;
                    float previous = controller.ShotgunDispersion;
                    float cone = PelletCone(op.Weapon.CenterOfImpactDelta);
                    try
                    {
                        controller.ShotgunDispersion = cone;
                        op.MakeShot(ammo, phase.Barrel);
                    }
                    finally
                    {
                        controller.ShotgunDispersion = previous;
                    }
                    if (!loggedPattern)
                    {
                        loggedPattern = true;
                        UnityEngine.Debug.Log(
                            $"[Hawks DP12] pellets={ammo.ProjectileCount} previous={previous:F4} requested={cone:F4} actual={ammo.buckshotDispersion:F4}"
                        );
                    }
                }
                else
                    op.MakeShot(ammo, phase.Barrel);
                phase.Commit();
                // Queued shots can bypass StartFireAnimation. Own the new stroke
                // even when the controller reuses the first operation.
                if (!Active.Exists(w => w.Operation.Pointer == op.Pointer && w.Stroke == phase))
                {
                    Track(op);
                    PlayStroke(op, phase);
                }
                op._canQueueSecondShot = phase.CanQueue;
                op.Firearms.MoveAmmoFromChamberToShellPort(true, phase.Barrel);
                op.Controller.IsTriggerPressed = false;
                op.FirearmsAnimator.SetFire(false);
                if (op.Weapon.MalfState.State != Weapon.EMalfunctionState.None)
                {
                    op.Player.InventoryController.ExamineMalfunction(op.Weapon, true);
                    op.SwitchToMalfunction();
                }
                if (op.Controller.CanShowFastWeaponSwitchAbilityNotification())
                    op.Player.InventoryController.ProcessFastWeaponSwitchAvailability();
                return false;
            }
        }

        sealed class Retain : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperation), "RemoveAmmoFromChamber");

            [PatchPrefix]
            static bool Prefix(FC.FireOperation __instance)
            {
                if (
                    !Match(__instance.Weapon)
                    || __instance.Weapon.MalfState.State != Weapon.EMalfunctionState.None
                    || !Shots.TryGetValue(__instance.Pointer, out var phase)
                )
                    return true;
                __instance.FirearmsAnimator.SetAmmoInChamber(__instance.Weapon.ChamberAmmoCount);
                return false;
            }
        }

        sealed class Eject : ModulePatch
        {
            protected override System.Reflection.MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperation), "OnShellEjectEvent");

            [PatchPrefix]
            static bool Prefix(FC.FireOperation __instance)
            {
                if (
                    !Match(__instance.Weapon)
                    || !Shots.TryGetValue(__instance.Pointer, out var phase)
                )
                    return true;
                if (AtStroke(__instance, phase, .40f))
                    EjectPair(__instance, phase);
                return false;
            }
        }

        static void EjectPair(FC.FireOperation op, Phase phase)
        {
            if (phase.Eject())
                op.Firearms.StartSpawnAllShells(op.Player.Velocity * .66f);
        }

        static void ReturnPump(FC.FireOperation op, Phase phase)
        {
            if (
                !phase.Pump
                || !phase.Fired
                || phase.Fed
                || op.Weapon.MalfState.State != Weapon.EMalfunctionState.None
            )
                return;
            EjectPair(op, phase);
            if (!phase.Feed())
                return;
            var w = op.Weapon;
            // Own both transfers. Never fall through to the M3's single-shell feed.
            for (int i = 0; i < 2; i++)
            {
                var round = Feed(w, op.Player, i);
                if (round != null)
                    op.Firearms.SetRoundIntoWeapon(round, i);
            }
            op.UncheckOnShot();
            op._singleShotData.AmmoCountInChamberAfterShot = w.ChamberAmmoCount;
            op._singleShotData.AmmoCountInMagAfterShot = w.GetCurrentMagazineCount();
            op.FirearmsAnimator.SetAmmoInChamber(w.ChamberAmmoCount);
            op.FirearmsAnimator.SetAmmoOnMag(w.GetCurrentMagazineCount());
        }

        sealed class PumpFeed : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperation), "OnAddAmmoInChamber");

            [PatchPrefix]
            static bool Prefix(FC.FireOperation __instance)
            {
                if (
                    !Match(__instance.Weapon)
                    || !Shots.TryGetValue(__instance.Pointer, out var phase)
                )
                    return true;
                if (AtStroke(__instance, phase, .65f))
                    ReturnPump(__instance, phase);
                return false;
            }
        }

        sealed class Trigger : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(
                    typeof(FC.FireOperation),
                    "SetTriggerPressed",
                    new[] { typeof(bool) }
                );

            [PatchPrefix]
            static bool Prefix(FC.FireOperation __instance, bool __0)
            {
                if (
                    !__0
                    || !Match(__instance.Weapon)
                    || !Shots.TryGetValue(__instance.Pointer, out var phase)
                )
                    return true;
                if (!phase.CanQueue)
                    return false;
                // Only a new trigger press after the first successful shot can queue the second.
                __instance._singleFireCooldownTime = 0f;
                return true;
            }
        }

        static void FinishShot(FC.FireOperation op, Phase phase)
        {
            if (!phase.Fired || phase.Ended)
                return;
            ReturnPump(op, phase);
            if (!phase.Finish())
                return;
            if (phase.Pump)
                op.FirearmsAnimator.SetFireMode(Weapon.EFireMode.semiauto, skipAnimation: true);
            op._readyToExit = true;
        }

        sealed class EndShot : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperation), "OnFireEndEvent");

            [PatchPrefix]
            static bool Prefix(FC.FireOperation __instance)
            {
                if (
                    !Match(__instance.Weapon)
                    || !Shots.TryGetValue(__instance.Pointer, out var phase)
                )
                    return true;
                if (!phase.Fired || phase.Ended)
                    return false;
                if (phase.Pump && !phase.Fed && !AtStroke(__instance, phase, .65f))
                    return false;
                FinishShot(__instance, phase);
                return true;
            }
        }

        sealed class ResetShot : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(FC.FireOperation), "Reset");

            [PatchPrefix]
            static void Prefix(FC.FireOperation __instance)
            {
                if (!Shots.Remove(__instance.Pointer, out var phase))
                    return;
                if (!phase.Fired && Match(__instance.Weapon))
                    RestoreReservation(__instance, phase);
            }
        }
    }
}
