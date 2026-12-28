using System;
using System.Collections.Concurrent;
using System.Reflection;
using EFT.Ballistics;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    static readonly ConcurrentDictionary<IntPtr, Vector3> arrowGravity = new();

    static void ApplyArrowVelocity(Shot shot, float speed)
    {
        var initial = shot.StartVelocity;
        if (initial.sqrMagnitude < .000001f)
            return;
        var velocity = initial.normalized * speed;
        shot.Speed = speed;
        shot.InitialSpeed = speed;
        shot.StartVelocity = velocity;
        shot._velocity = velocity;

        // The shot already has a cached trajectory at its template speed.
        var path = shot.TrajectoryInfo;
        if (path == null)
            return;
        path.Initialize(
            shot.StartPosition,
            velocity,
            shot.BulletMassGram,
            shot.BulletDiameterMilimeters,
            shot.BallisticCoefficient,
            path._isBot
        );
        arrowGravity.TryAdd(path.Pointer, path.gravity);
        path.gravity = Physics.gravity * BowGameplay.GravityScale;
    }

    // Restore this arrow's calculator before the game can reuse it for another round.
    sealed class RestoreArrowGravity : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Shot), "PrepareToPool");

        [PatchPrefix]
        static void Prefix(Shot __instance)
        {
            if (arrowGravity.IsEmpty)
                return;
            if (
                flying.TryGetValue(__instance.Pointer, out var flight)
                && flight.Matches(__instance)
                && __instance.HitCollider
                && __instance.BulletState == Shot.EBulletState.StopHit
            )
                flight.Stop(__instance, flight.Direction);
            var path = __instance.TrajectoryInfo;
            if (path != null && arrowGravity.TryRemove(path.Pointer, out var gravity))
                path.gravity = gravity;
        }
    }
}
