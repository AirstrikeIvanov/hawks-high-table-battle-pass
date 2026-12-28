using System;
using EFT.CameraControl;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

internal sealed partial class BowRig
{
    OpticSight twoPower,
        fourPower,
        selectedOptic;

    // The bow's visible rig is animated separately from its inventory hierarchy.
    // Instantiate only the two native modes, never the inventory shell or a camera.
    void AttachOcular(Transform weapon)
    {
        Transform template = null;
        foreach (var node in weapon.GetComponentsInChildren<Transform>(true))
            if (node.name == "HT_Smart_Optics")
            {
                template = node;
                break;
            }
        if (!template)
        {
            CompoundBow.ReportSight("Smart 2-4x: native assembly absent on the attachment");
            return;
        }
        int slot = Array.IndexOf(motion.Names, "delta_Sco_2X-4X_BowSmartRedDot_71_glass");
        if (slot < 0)
            return;
        var vertices = equipped.vertices;
        var front = new System.Collections.Generic.List<int>();
        var rear = new System.Collections.Generic.HashSet<int>();
        foreach (int i in equipped.GetTriangles(slot))
        {
            if (vertices[i].y > -.049f)
                rear.Add(i);
            else
                front.Add(i);
        }
        if (rear.Count != 64 || front.Count != 90)
        {
            CompoundBow.ReportSight("Smart 2-4x: cannot identify the rear pane");
            return;
        }
        var pivot = Vector3.zero;
        foreach (int i in rear)
            pivot += vertices[i];
        pivot /= rear.Count;
        var assembly = Object.Instantiate(template.gameObject, bones[0], false);
        assembly.transform.localPosition = pivot;
        foreach (var node in assembly.GetComponentsInChildren<Transform>(true))
            node.gameObject.layer = root.layer;
        fourPower = assembly.transform.Find("mode_000").GetComponent<OpticSight>();
        twoPower = assembly.transform.Find("mode_001").GetComponent<OpticSight>();
        if (!twoPower || !fourPower)
        {
            Object.Destroy(assembly);
            CompoundBow.ReportSight("Smart 2-4x: missing native modes");
            return;
        }
        // Keep the front pane. EFT owns the actual eyepiece and its idle glass.
        equipped.SetTriangles(front.ToArray(), slot, false);
        center = pivot;
        assembly.SetActive(true);
        CompoundBow.ReportSight("Smart 2-4x: native OpticSight pair attached");
    }

    internal static void HideOcular(IntPtr id)
    {
        if (Visible.TryGetValue(id, out var rig))
            rig.ClearOcular();
    }

    static IOpticCameraManager Optics =>
        CameraManager.Exist ? CameraManager.Instance?.OpticCameraManager : null;
    bool warned;

    void ClearOcular()
    {
        var old = selectedOptic;
        selectedOptic = null;
        if (!old)
            return;
        var manager = Optics;
        if (manager?.CurrentOpticSight == old)
        {
            var rs = manager.TryCast<OpticCameraManagerRs>();
            if (rs != null)
                rs.DisableCurrentOpticSight();
            else
                manager.TryCast<OpticCameraManager>()?.DisableCurrentOpticSight();
        }
        old.enabled = false;
        old.gameObject.SetActive(false);
    }

    void UpdateOcular()
    {
        if (!twoPower || !fourPower)
            return;
        if (
            !CanPose
            || !owner.IsYourPlayer
            || !owner.FirstPersonPointOfView
            || !ViewCamera
            || !Aiming
            || aim <= .9f
            || !follow
            || owner.IsLooking
            || wall
            || freeHand > .01f
        )
        {
            ClearOcular();
            return;
        }
        var target = four ? fourPower : twoPower;
        var manager = Optics;
        var rs = manager?.TryCast<OpticCameraManagerRs>();
        var legacy = rs == null ? manager?.TryCast<OpticCameraManager>() : null;
        if (rs == null && legacy == null)
        {
            if (!warned)
                CompoundBow.ReportSight("Smart 2-4x: waiting for native optic manager");
            warned = true;
            return;
        }
        var current = manager.CurrentOpticSight;
        if (current && current != target && current != selectedOptic && current.isActiveAndEnabled)
            return;
        bool rendering =
            rs != null ? rs.IsAnyOpticCameraRendering : legacy.IsAnyOpticCameraRendering;
        if (
            selectedOptic == target
            && current == target
            && rendering
            && target.isActiveAndEnabled
            && target._hasCameraFeed
        )
            return;
        bool changed = selectedOptic != target;
        if (changed)
            ClearOcular();
        selectedOptic = target;
        if (!target.gameObject.activeSelf)
            target.gameObject.SetActive(true);
        if (!target.enabled)
            target.enabled = true;
        if (rs != null)
        {
            if (rs.CurrentOpticSight != target || rs._isScreenMode)
                rs.SetOpticSight(target, false);
            if (rs.CurrentOpticSight == target && !rs.IsAnyOpticCameraRendering)
                rs.EnableCurrentOpticSight(target, false);
            rendering = rs.IsAnyOpticCameraRendering;
        }
        else
        {
            if (legacy.CurrentOpticSight != target)
                legacy.SetOpticSight(target);
            if (legacy.CurrentOpticSight == target && !legacy.IsAnyOpticCameraRendering)
                legacy.EnableCurrentOpticSight(target);
            rendering = legacy.IsAnyOpticCameraRendering;
        }
        bool bound = manager.CurrentOpticSight == target && rendering;
        if (bound && !target._hasCameraFeed)
            target.SetCameraFeed(true);
        if (changed || warned != !bound)
            CompoundBow.ReportSight(
                $"Smart {(four ? 4 : 2)}x RS={rs != null} rendering={bound} feed={target._hasCameraFeed} lens={ViewCamera.WorldToViewportPoint(target.LensRenderer.transform.position)}"
            );
        warned = !bound;
    }
}
