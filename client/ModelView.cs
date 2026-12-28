using System;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    internal sealed class BowShellSound : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(EFT.Firearms), "PlayShellSound");

        [PatchPrefix]
        static bool Prefix(EFT.Firearms __instance)
        {
            foreach (var state in controllers.Values)
                if (state.Controller.Firearms?.Pointer == __instance.Pointer)
                    return false;
            return true;
        }
    }
}

static partial class ModelView
{
    const string Black = "6d1212000000000000000001",
        Tan = "6d1212000000000000000003";
    const string Compound = "2e491a563edf99b672525063";

    static bool Dp(string id) => id == Black || id == Tan;

    public static void Load()
    {
        new CompoundBow.SeatLoadedArrow().Enable();
        new CompoundBow.SeatMagazineArrows().Enable();
        new Position().Enable();
        new PreviewMargin().Enable();
        new Icon().Enable();
        new Hash().Enable();
        new BowSlotRelease().Enable();
        new BowSlotScale().Enable();
        new BowSlotIcon().Enable();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<BowCarry>();
        new BowBack().Enable();
        new BowPack().Enable();
    }

    static Transform Body(GameObject model)
    {
        if (!model || !model.GetComponent<WeaponPrefab>())
            return null;
        return model
            .GetComponentsInChildren<Transform>()
            .FirstOrDefault(t =>
                t.name == "Source_1_body"
                && t.parent
                && t.parent.name == "tag_sling"
                && model.name.Contains("hawks_dp12")
            );
    }

    static Quaternion Pose(GameObject model, Transform body) =>
        Quaternion.Euler(-90, 0, 0) * Quaternion.Inverse(body.rotation) * model.transform.rotation;

    const float PreviewFraction = 0.65f;
    const float BuildFraction = 0.90f;

    static bool BuildPreview(EFT.UI.WeaponModding.WeaponPreview preview, Camera camera)
    {
        var ui = EFT.UI.CommonUI.Instance;
        var screen = ui ? ui.EditBuildScreen : null;
        var build = screen ? screen._weaponPreview : null;
        if (!build)
            return false;
        return preview ? preview == build : camera && camera == build._weaponPreviewCamera;
    }

    sealed class Position : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(EFT.UI.WeaponModding.WeaponPreview), "PositionGameObject");

        [PatchPrefix]
        static void Prefix(
            GameObject itemGameObject,
            ref Il2CppSystem.Nullable<Vector3> initialRotation
        )
        {
            CompoundBow.SeatPreview(itemGameObject);
            var body = Body(itemGameObject);
            if (!body)
                return;
            var pivot = itemGameObject.GetComponent<PreviewPivot>();
            if (!pivot)
                return;
            // Assembled center in Source_1_body space, shared by Black and FDE.
            // Follow the posed hierarchy; only the UI pivot is scaled below.
            var center = body.TransformPoint(new Vector3(-.1126646f, .0032794f, -.0551042f));
            pivot.pivotPosition = itemGameObject.transform.InverseTransformPoint(center);
            initialRotation = Pose(itemGameObject, body).eulerAngles;
        }

        [PatchPostfix]
        static void Postfix(
            EFT.UI.WeaponModding.WeaponPreview __instance,
            GameObject itemGameObject
        )
        {
            if (!itemGameObject)
                return;
            if (itemGameObject.name.StartsWith("ht_compound_", StringComparison.Ordinal))
            {
                if (
                    (
                        BuildPreview(__instance, null)
                        || __instance.GetComponentInParent<EFT.UI.EditBuildScreen>()
                    ) && __instance._previewPivot
                )
                {
                    var pivot = itemGameObject.GetComponent<PreviewPivot>();
                    if (pivot)
                        __instance._previewPivot.localScale = pivot.scale * .70f;
                }
                return;
            }
            if (!itemGameObject.name.Contains("hawks_dp12"))
                return;
            var settings = itemGameObject.GetComponent<PreviewPivot>();
            var preview = __instance._previewPivot;
            if (!settings || !preview)
                return;
            // Absolute scale from the prefab avoids cumulative shrink on rebuild.
            var inBuild =
                BuildPreview(__instance, null)
                || __instance.GetComponentInParent<EFT.UI.EditBuildScreen>();
            preview.localScale = settings.scale * (inBuild ? BuildFraction : PreviewFraction);
        }
    }

    sealed class PreviewMargin : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(RendererExtensions), "PlaceInClosestPosition");

        [PatchPrefix]
        static void Prefix(Camera camera, ref Bounds bounds, string itemTemplateId)
        {
            if (itemTemplateId == Compound && BuildPreview(null, camera))
            {
                bounds = new Bounds(bounds.center, bounds.size / .70f);
                return;
            }
            if (!Dp(itemTemplateId))
                return;
            // Preserve the pre-shrink envelope for automatic framing only.
            // Native camera positioning, distance limits and manual zoom stay in control.
            var fraction = BuildPreview(null, camera) ? BuildFraction : PreviewFraction;
            bounds = new Bounds(bounds.center, bounds.size / fraction);
        }
    }

    sealed class Icon : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(ItemIconCreator), "PoseModelByPivot");

        [PatchPostfix]
        static void Postfix(GameObject model, Camera camera, float cameraAspect)
        {
            CompoundBow.SeatPreview(model);
            var body = Body(model);
            if (!body || !camera)
                return;
            var mesh = body.GetComponent<MeshRenderer>();
            if (!mesh)
                return;
            model.transform.rotation = camera.transform.rotation * Pose(model, body);
            var center = camera.transform.InverseTransformPoint(mesh.bounds.center);
            float size =
                Mathf.Max(.125f, .404f / Mathf.Max(.1f, cameraAspect))
                * Mathf.Abs(body.lossyScale.x / camera.transform.lossyScale.x);
            if (camera.orthographic)
            {
                camera.orthographicSize = size;
                center.z = 0;
            }
            else
                center.z -= size / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f) + .055f;
            model.transform.position -= camera.transform.TransformVector(center);
        }
    }

    sealed class Hash : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(IconsHash), "GetItemHash", new Type[] { typeof(Item) });

        [PatchPostfix]
        static void Postfix(Item __0, ref int __result)
        {
            if (__0?.TemplateId == Compound)
                __result ^= 0x2b2549;
            else if (__0?.TemplateId == "7683c2d9aac854024e1f0b1f")
                __result ^= 0x2b2546;
            else if (__0?.TemplateId == "53e1102880c1ff94caf4d74e")
                __result ^= 0x2b2544;
            else if (
                __0?.TemplateId.ToString()
                is "553d91e681e6ea9fee9bb4af"
                    or "6e4928d8e4406f2a1e081947"
                    or "1f21e532c97b7fa736c5c7d3"
                    or "13ba8dd6c4b1e4e866713631"
                    or "71ef30ecc34ce2fd73c6c573"
                    or "419b00d446ab400c3ee1a6c5"
                    or "3c596ef5f15622271f563270"
                    or "58f90722ae4ff788915094c1"
                    or "9155b5c584907b1493998882"
                    or "d946989c03b153ccd123b9f1"
                    or "7211d7ec3fb4428987eeaccb"
                    or "7b81d542c7ae93c879e3d742"
                    or "24a4c09f6631c6c03530a220"
                    or "e940b43e179d548052c449e2"
                    or "37fed1666c7f15f60f06ee01"
            )
                __result ^= 0x2b2517;
            else if (Dp(__0?.TemplateId))
                __result ^= 0x12B541;
            else if (
                __0?.TemplateId.ToString()
                is "77190ad86c46cd57cb940226"
                    or "f191ba9a6e0de582796758a7"
                    or "c56f8d34db264c88b1fd4f43"
                    or "6fac8950a46b75bd260305e5"
                    or "6a6c2150d46e60bc37f3feb0"
                    or "996277f8ccfdc72e047c9e6f"
                    or "ebf53c4808d9a85fbc296923"
                    or "75e80de34dc93c6eedd119aa"
                    or "b607c5c1b0f111796d83c182"
                    or "bed39877ae2f068c55e16f8b"
                    or "b2b33c71bf2036f9769facc9"
                    or "dff8859187f49f71173a6110"
            )
                __result ^= 0x12B545;
        }
    }
}
