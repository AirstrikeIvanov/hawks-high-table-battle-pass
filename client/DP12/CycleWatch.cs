using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using FC = EFT.Player.FirearmController;
using Phase = Hawks.DP12.PairCycle.Stroke;

namespace Hawks.DP12
{
    public sealed partial class Cycle
    {
        // Only track operations started by the DP-12 patches. EFT pools operations,
        // so starting the same object again must replace its previous watch.
        static readonly List<Watch> Active = new();

        sealed class Watch
        {
            public FC.FirearmOperation Operation;
            public Phase Stroke;
            public bool Replayed;
            public float Stalled;
            public int Loaded = -1;
            public bool SawReload,
                SawFire;
        }

        static void Track(FC.FirearmOperation op)
        {
            Active.RemoveAll(w => w.Operation.Pointer == op.Pointer);
            Shots.TryGetValue(op.Pointer, out var phase);
            Active.Add(new Watch { Operation = op, Stroke = phase });
        }

        void LateUpdate()
        {
            if (Active.Count == 0 || UnityEngine.Time.deltaTime <= 0)
                return;
            for (int i = Active.Count - 1; i >= 0 && i < Active.Count; --i)
            {
                var watch = Active[i];
                var op = watch.Operation;
                try
                {
                    if (
                        op.Controller != null
                        && op.Controller.CurrentOperation?.Pointer == op.Pointer
                        && Match(op.Weapon)
                        && op.Weapon.MalfState.State == Weapon.EMalfunctionState.None
                    )
                    {
                        watch.Stalled += UnityEngine.Time.deltaTime;
                        if (
                            op.TryCast<FC.FireOperation>() is FC.FireOperation fire
                            && Shots.TryGetValue(fire.Pointer, out var phase)
                        )
                        {
                            if (CheckShot(fire, phase, watch))
                                continue;
                        }
                        else if (
                            op.TryCast<FC.ReloadInternalMagOperation>()
                                is FC.ReloadInternalMagOperation reload
                            && CheckReload(reload, watch)
                        )
                            continue;
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError(ex);
                }
                Active.Remove(watch);
            }
        }

        static void RestoreReservation(FC.FireOperation op, Phase phase)
        {
            var slot = op.Weapon.Chambers[phase.Barrel];
            var shell = op._singleShotData?.AmmoToFire;
            if (slot.ContainedItem != null || shell == null || shell.CurrentAddress != null)
                return;
            shell.IsUsed = false;
            if (!slot.Add(shell, false, true).Succeeded)
                UnityEngine.Debug.LogError("[Hawks DP12] Failed to restore reserved shell");
        }

        static bool AtStroke(FC.FireOperation op, Phase phase, float progress)
        {
            var animator = op.FirearmsAnimator.Animator;
            var state = animator.GetCurrentAnimatorStateInfo(1);
            return state.fullPathHash == animator.StringToHash(ShotState(phase))
                && state.normalizedTime >= progress;
        }

        static bool CheckShot(FC.FireOperation op, Phase phase, Watch watch)
        {
            if (phase.Ended)
                return false;
            var a = op.FirearmsAnimator;
            var animator = a.Animator;
            var state = animator.GetCurrentAnimatorStateInfo(1);
            bool firing = state.fullPathHash == animator.StringToHash(ShotState(phase));
            // The clip starts with FiringBullet at frame zero. Animator.Play can
            // skip that frame. Only recover it on entry into this shot's clip.
            if (firing && !watch.SawFire)
            {
                watch.SawFire = true;
                if (!phase.Fired)
                    op.OnFireEvent();
            }
            if (phase.Fired)
            {
                if (phase.Pump && !phase.Fed)
                {
                    // Frames 8 and 13 of the 20-frame pump clip.
                    if (firing && state.normalizedTime >= .40f)
                        EjectPair(op, phase);
                    if (firing && state.normalizedTime >= .65f)
                        ReturnPump(op, phase);
                    if (!firing && !watch.Replayed && watch.Stalled >= .08f)
                    {
                        watch.Replayed = true;
                        PlayStroke(op, phase);
                    }
                    if (!phase.Fed && watch.Stalled < 2f)
                        return true;
                    if (!phase.Fed)
                        UnityEngine.Debug.LogWarning("[Hawks DP12] pump animation timed out");
                }
                bool idle =
                    watch.SawFire
                    && state.fullPathHash == animator.StringToHash(a.FullIdleStateName);
                if (
                    (phase.CanQueue && op._secondShotPlanned)
                    || idle
                    || (firing && state.normalizedTime >= 1f)
                    || watch.Stalled >= 2f
                )
                {
                    FinishShot(op, phase);
                    return false;
                }
                return true;
            }
            if (watch.Stalled < 2f)
                return true;
            RestoreReservation(op, phase);
            Shots.Remove(op.Pointer);
            UnityEngine.Debug.LogWarning(
                "[Hawks DP12] Cancelled unconfirmed shot, returning to idle"
            );
            op._secondShotPlanned = false;
            op.Controller.IsTriggerPressed = false;
            a.SetFire(false);
            animator.Play(a.FullIdleStateName, 1, 0f);
            op.ExitOperation();
            return false;
        }

        static bool CheckReload(FC.ReloadInternalMagOperation op, Watch watch)
        {
            var a = op.FirearmsAnimator;
            var animator = a.Animator;
            var state = animator.GetCurrentAnimatorStateInfo(1);
            int loaded = op._magazine.Count + op.AmmoToLoadIntoMag;
            if (loaded != watch.Loaded)
            {
                watch.Loaded = loaded;
                watch.Stalled = 0;
            }
            bool pump =
                state.fullPathHash == animator.StringToHash("Hands.SA AMMO IN FIRST NO CATCH");
            watch.SawReload |=
                pump
                || state.fullPathHash == animator.StringToHash("Hands.RELOAD START")
                || state.fullPathHash == animator.StringToHash("Hands.RELOAD IN")
                || state.fullPathHash == animator.StringToHash("Hands.RELOAD END");
            if (
                pump
                && state.normalizedTime >= .55223882f
                && !op._addedAmmoToChamber
                && Reloads.TryGetValue(op.Pointer, out var phase)
                && phase.WaitingForPump
            )
            {
                op.OnAddAmmoInChamber();
                return op.Controller.CurrentOperation?.Pointer == op.Pointer;
            }
            bool returned =
                watch.SawReload
                && !animator.IsInTransition(1)
                && state.fullPathHash == animator.StringToHash(a.FullIdleStateName);
            if (!returned && watch.Stalled < 5f)
                return true;

            // Commit only completed insertions and let EFT unlock the ammo pack.
            UnityEngine.Debug.LogWarning("[Hawks DP12] Interrupted reload, releasing ammo pack");
            Reloads.Remove(op.Pointer);
            op.ReloadAborted = true;
            a.ResetReload();
            a.SetAmmoInChamber(op.Weapon.ChamberAmmoCount);
            if (!returned)
                animator.Play(a.FullIdleStateName, 1, 0f);
            op.SwitchToIdle();
            return false;
        }
    }
}
