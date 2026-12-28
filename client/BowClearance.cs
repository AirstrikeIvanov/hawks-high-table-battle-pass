using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using FC = EFT.Player.FirearmController;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    // Read the stock line depth immediately before EFT consumes it.
    internal sealed class BowDepth : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(FC), nameof(FC.WeaponOverlapView), Type.EmptyTypes);

        [PatchPrefix]
        static void Prefix(FC __instance)
        {
            var s = localBow;
            if (
                s?.Rig == null
                || !s.Rig.CanPose
                || s.Third
                || s.stowing
                || s.Controller?.Pointer != __instance.Pointer
                || __instance._isInventoryOpened
                || !__instance._player.FirstPersonPointOfView
            )
                return;
            float depth = __instance.OverlapValue;
            float fitted = depth;
            s.Rig.MeasureBow(__instance, ref fitted);
            if (fitted > depth)
                __instance.SetWeaponOverlapValue(fitted);
        }
    }
}

internal sealed partial class BowRig
{
    float interactionUntil;

    internal void Interaction(bool on)
    {
        interactionUntil = on ? Time.time + .75f : 0f;
    }

    // Select extremal vertices on the equipped submeshes, in narrow strips
    // along the limbs. Bind poses on this rig are identity.
    readonly List<(Transform joint, Vector3 point)> outline = new();

    void BuildOutline()
    {
        var vertices = equipped.vertices;
        var weights = equipped.boneWeights;
        var bands = new Dictionary<int, (int front, int left, int right, int top, int bottom)>();
        for (int i = 0; i < equipped.subMeshCount; i++)
        {
            if (equipped.GetIndexCount(i) == 0)
                continue;
            foreach (int j in equipped.GetTriangles(i))
            {
                var p = vertices[j];
                int key = Mathf.RoundToInt(p.z * 10f);
                if (!bands.TryGetValue(key, out var b))
                    b = (j, j, j, j, j);
                if (p.y < vertices[b.front].y)
                    b.front = j;
                if (p.x < vertices[b.left].x)
                    b.left = j;
                if (p.x > vertices[b.right].x)
                    b.right = j;
                if (p.z > vertices[b.top].z)
                    b.top = j;
                if (p.z < vertices[b.bottom].z)
                    b.bottom = j;
                bands[key] = b;
            }
        }
        var seen = new HashSet<int>();
        void Add(int i)
        {
            if (!seen.Add(i))
                return;
            int j = weights[i].boneIndex0;
            var joint =
                j < bones.Length ? bones[j]
                : j == bones.Length ? rxBone
                : j == bones.Length + 1 ? rxRelease
                : j == bones.Length + 2 ? rxTrigger
                : rxPull;
            outline.Add((joint, vertices[i]));
        }
        int top = -1,
            bottom = -1;
        foreach (var b in bands.Values)
        {
            Add(b.front);
            Add(b.left);
            Add(b.right);
            if (top < 0 || vertices[b.top].z > vertices[top].z)
                top = b.top;
            if (bottom < 0 || vertices[b.bottom].z < vertices[bottom].z)
                bottom = b.bottom;
        }
        if (top >= 0)
        {
            Add(top);
            Add(bottom);
        }
    }

    Vector3 requestedOrigin;
    Quaternion requestedRotation;
    int requestFrame = -100;
    bool depthFault,
        depthLogged,
        extended;

    void RememberBow(Vector3 position, Quaternion rotation)
    {
        // Save the unoccluded pose, so retracting does not cancel the next test.
        requestedOrigin = Quaternion.Inverse(owner.HandsRotation) * (position - owner.Position);
        requestedRotation = Quaternion.Inverse(owner.HandsRotation) * rotation;
        requestFrame = Time.frameCount;
    }

    internal void MeasureBow(FC fc, ref float nativeDepth)
    {
        if (
            depthFault
            || thirdView
            || !root
            || !owner
            || !follow
            || freeHand > .01f
            || Time.frameCount - requestFrame > 2
        )
            return;
        try
        {
            var eye = owner._camera ? owner._camera.transform : owner.CameraPosition;
            if (!eye || FC._raycastHits == null || fc._isOverlapHitIgnoredTest == null)
                return;
            if (outline.Count == 0)
                BuildOutline();
            var origin = eye.position;
            var basePosition = owner.Position + owner.HandsRotation * requestedOrigin;
            var rotation = owner.HandsRotation * requestedRotation;
            var mask = EFTHardSettings.Instance.WEAPON_OCCLUSION_LAYERS;
            var hits = FC._raycastHits;
            var ignored = fc._isOverlapHitIgnoredTest;
            float max = nativeDepth;
            var direction = owner.LookDirection;
            void Check(Vector3 local)
            {
                var offset = basePosition + rotation * local - origin;
                float length = offset.magnitude;
                if (length < .05f || Vector3.Dot(offset, direction) <= 0)
                    return;
                // Use the same layer mask and rejection delegate as FC.OverlapLn.
                var end = origin + offset * (1f + .015f / length);
                if (
                    PhysicsExtensions.Linecast(origin, end, out var hit, mask, false, hits, ignored)
                    && hit.distance > .001f
                )
                    max = Mathf.Max(max, length + .015f - hit.distance);
            }
            var inverse = root.transform.worldToLocalMatrix;
            foreach (var p in outline)
                Check(inverse.MultiplyPoint3x4(p.joint.TransformPoint(p.point)));
            if (arrowRenderer.enabled && shaftFilter.sharedMesh)
            {
                var b = shaftFilter.sharedMesh.bounds;
                Check(
                    arrowPosition
                        + arrowModel.localRotation * new Vector3(b.center.x, b.center.y, b.min.z)
                );
            }
            bool supplement = max > nativeDepth + .001f;
            if (!depthLogged || extended != supplement)
            {
                CompoundBow.ReportSight(
                    $"Bow overlap: nativeLength={fc.WeaponLn:F3} nativeDepth={nativeDepth:F3} fittedDepth={max:F3} rays={outline.Count} arrow={arrowRenderer.enabled}"
                );
                depthLogged = true;
                extended = supplement;
            }
            nativeDepth = max;
        }
        catch (Exception e)
        {
            depthFault = true;
            CompoundBow.ReportSight("Bow outline check failed, retaining native depth: " + e);
        }
    }
}
