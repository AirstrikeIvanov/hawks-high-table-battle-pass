using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    // Only align the loaded chamber object. Keep shafts in magazines and loose items untouched.
    internal static void SeatArrow(Transform socket)
    {
        if (!socket || socket.name != "patron_in_weapon_000")
            return;
        var body = socket.parent;
        if (!body || !body.Find("ht_compound_LOD0"))
            return;
        var limb = body.Find("mod_barrel");
        if (!limb)
            return;
        foreach (var mesh in socket.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mesh.sharedMesh || !mesh.sharedMesh.name.StartsWith("hawks_delta_arrow_"))
                continue;
            var holder = mesh.transform;
            while (holder.parent && holder.parent != socket)
                holder = holder.parent;
            if (holder.parent != socket)
                continue;
            AlignNock(body, limb, holder, mesh.transform);
            break;
        }
    }

    internal static void AlignNock(
        Transform body,
        Transform limb,
        Transform holder,
        Transform shaft
    )
    {
        // Same nock and -Z mesh axis as frame zero of FullBowOn.
        var rotation = body.rotation * Quaternion.AngleAxis(-90f, Vector3.right);
        if (Quaternion.Angle(shaft.rotation, rotation) > .01f)
            holder.rotation = rotation * Quaternion.Inverse(shaft.rotation) * holder.rotation;
        var delta =
            body.TransformPoint(
                limb.localPosition + new Vector3(-.000000218f, .16701587f, -.000000734f)
            ) - shaft.position;
        if (delta.sqrMagnitude > 1e-10f)
            holder.position += delta;
    }

    internal static void SeatMagazineArrow(Transform body, MeshFilter mesh, bool menu = false)
    {
        if (!mesh || !mesh.sharedMesh || !mesh.sharedMesh.name.StartsWith("hawks_delta_arrow_"))
            return;
        var holder = mesh.transform;
        while (holder.parent && holder.parent != body && holder.parent.parent != body)
            holder = holder.parent;
        var socket = holder.parent;
        if (!socket || socket.parent != body || !socket.name.StartsWith("patron_00"))
            return;
        // RX8 channels run along local -Y. The source arrow mesh points down -Z.
        // Use the body basis even when the menu poser rotates a cartridge socket.
        var rotation = (menu ? body : socket).rotation * Quaternion.AngleAxis(-90f, Vector3.right);
        if (Quaternion.Angle(mesh.transform.rotation, rotation) > .01f)
            holder.rotation =
                rotation * Quaternion.Inverse(mesh.transform.rotation) * holder.rotation;
        var delta = socket.position - mesh.transform.position;
        if (delta.sqrMagnitude > 1e-10f)
            holder.position += delta;
    }

    static void SeatMagazine(Transform body)
    {
        if (!body || (!body.Find("ht_bow_mag6_LOD0") && !body.Find("ht_bow_mag6_LOD1")))
            return;
        foreach (var mesh in body.GetComponentsInChildren<MeshFilter>(true))
            SeatMagazineArrow(body, mesh);
    }

    internal sealed class SeatMagazineArrows : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(SpringMagazineVisual), "RefreshVisualParts");

        [PatchPostfix]
        static void Postfix(SpringMagazineVisual __instance)
        {
            if (
                __instance._magazine?.TemplateId == "53e1102880c1ff94caf4d74e"
                && __instance._gameObject
            )
                SeatMagazine(__instance._gameObject.transform);
        }
    }

    internal static void SeatPreview(GameObject model)
    {
        if (!model)
            return;
        BowGlass.Preview(model);
        if (model.name.StartsWith("ht_bow_mag6"))
        {
            SeatMagazine(model.transform);
            return;
        }
        if (!model.name.StartsWith("ht_compound_"))
            return;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (t.name == "patron_in_weapon_000")
                SeatArrow(t);
            else if (t.name == "ht_bow_mag6_LOD0")
                SeatMagazine(t.parent);
    }

    internal sealed class SeatLoadedArrow : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Firearms), "SetRoundIntoWeapon");

        [PatchPostfix]
        static void Postfix(Firearms __instance, Ammo __0, int __1)
        {
            if (__0 == null || ArrowKey(__0.TemplateId) == null)
                return;
            var sockets = __instance._patronInWeaponTransforms;
            if (sockets != null && __1 >= 0 && __1 < sockets.Length)
                SeatArrow(sockets[__1]);
        }
    }
}
