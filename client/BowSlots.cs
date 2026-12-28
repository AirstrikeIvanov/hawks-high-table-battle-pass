using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using BodySlot = EFT.PlayerBody.SlotView;
using ItemView = EFT.UI.DragAndDrop.ItemView;
using SlotView = EFT.UI.DragAndDrop.SlotView;

namespace Hawks.HighTableBattlePass;

static partial class ModelView
{
    // Local to the weapon node, halfway between the outer limb tips.
    static readonly Vector3 BowCenter = new(.0036f, -.557732f, .034045f);

    // Only a slot owns this cropped sprite. Never change the shared inventory icon.
    static readonly System.Collections.Generic.Dictionary<
        IntPtr,
        (Sprite source, Sprite crop)
    > crops = new();

    static void ReleaseCrop(ItemView view)
    {
        if (!crops.Remove(view.Pointer, out var pair))
            return;
        if (view.MainImage && view.MainImage.overrideSprite == pair.crop)
            view.MainImage.overrideSprite = null;
        if (pair.crop)
            UnityEngine.Object.Destroy(pair.crop);
    }

    static Sprite SlotArt(ItemView view, Sprite source)
    {
        if (crops.TryGetValue(view.Pointer, out var previous))
        {
            if (previous.source == source && previous.crop)
                return previous.crop;
            ReleaseCrop(view);
        }
        var tex = source.texture;
        var rect = source.rect;
        if (!tex || rect.width < 16 || rect.height < 32 || rect.width >= rect.height)
            return source;
        // Measure the opaque body once per equipped sprite. Ignore thin arrow tips.
        const int w = 64,
            h = 128;
        var old = RenderTexture.active;
        var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
        Texture2D probe = null;
        try
        {
            Graphics.Blit(
                tex,
                tmp,
                new Vector2(rect.width / tex.width, rect.height / tex.height),
                new Vector2(rect.x / tex.width, rect.y / tex.height)
            );
            RenderTexture.active = tmp;
            probe = new Texture2D(w, h, TextureFormat.RGBA32, false);
            probe.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            var pixels = probe.GetPixels32();
            int lo = h,
                hi = -1;
            var cols = new int[w];
            for (int y = 0; y < h; y++)
            {
                int count = 0;
                for (int x = 0; x < w; x++)
                    if (pixels[y * w + x].a > 42)
                    {
                        count++;
                        cols[x]++;
                    }
                if (count >= 2)
                {
                    lo = Math.Min(lo, y);
                    hi = y;
                }
            }
            if (hi - lo < 20)
                return source;
            int left = 0,
                right = w - 1;
            while (left < right && cols[left] < 5)
                left++;
            while (right > left && cols[right] < 5)
                right--;
            float length = Mathf.Min(rect.height, (hi - lo + 5) * rect.height / h);
            float width = Mathf.Min(rect.width, length * .40f);
            var crop = new Rect(
                rect.x
                    + Mathf.Clamp(
                        (left + right + 1) * rect.width / (2 * w) - width / 2,
                        0,
                        rect.width - width
                    ),
                rect.y
                    + Mathf.Clamp(
                        (hi + lo + 1) * rect.height / (2 * h) - length / 2,
                        0,
                        rect.height - length
                    ),
                width,
                length
            );
            var sprite = Sprite.Create(
                tex,
                crop,
                new Vector2(.5f, .5f),
                source.pixelsPerUnit,
                0,
                SpriteMeshType.FullRect
            );
            if (!sprite)
                return source;
            crops[view.Pointer] = (source, sprite);
            return sprite;
        }
        catch (Exception)
        {
            return source;
        }
        finally
        {
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(tmp);
            if (probe)
                UnityEngine.Object.Destroy(probe);
        }
    }

    // The UI can recycle a slot image. Save its original layout once per view.
    static readonly System.Collections.Generic.Dictionary<
        IntPtr,
        (RectTransform rt, Quaternion rotation, Vector3 scale, Vector2 size, Vector3 anchored)
    > layouts = new();

    sealed class BowSlotRelease : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ItemView), "Kill");

        [PatchPrefix]
        static void Prefix(ItemView __instance)
        {
            ReleaseCrop(__instance);
            if (!layouts.Remove(__instance.Pointer, out var saved) || !saved.rt)
                return;
            saved.rt.localRotation = saved.rotation;
            saved.rt.localScale = saved.scale;
            saved.rt.sizeDelta = saved.size;
            saved.rt.anchoredPosition3D = saved.anchored;
        }
    }

    static void FitBow(SlotView slot)
    {
        if (!slot || slot.Slot?.ID is not ("FirstPrimaryWeapon" or "SecondPrimaryWeapon"))
            return;
        var view = slot.ItemView;
        if (!view || view.Item?.TemplateId != Compound || !view.MainImage || !slot._slotPlace)
            return;
        var image = view.MainImage;
        var sprite = image.sprite;
        if (!sprite || sprite.rect.height <= 0)
            return;
        sprite = SlotArt(view, sprite);
        if (image.overrideSprite != sprite)
            image.overrideSprite = sprite;
        var rt = image.rectTransform;
        var box = slot._slotPlace;
        var area = box.rect;
        float aspect = sprite.rect.width / sprite.rect.height;
        if (aspect <= 0 || area.width <= 0 || area.height <= 0)
            return;
        // Only rotate the artwork. Keep the native slot, drag target and overlays intact.
        float length = Mathf.Min(area.width * .96f, area.height * .96f / aspect);
        var parent = rt.parent;
        var scale = box.lossyScale;
        var ps = parent.lossyScale;
        if (Mathf.Abs(ps.x * ps.y) < 1e-7f)
            return;
        layouts.TryAdd(
            view.Pointer,
            (rt, rt.localRotation, rt.localScale, rt.sizeDelta, rt.anchoredPosition3D)
        );
        rt.localRotation = Quaternion.Euler(0, 0, -90);
        rt.localScale = Vector3.one;
        rt.SetSizeWithCurrentAnchors(
            RectTransform.Axis.Horizontal,
            length * aspect * Mathf.Abs(scale.y / ps.y)
        );
        rt.SetSizeWithCurrentAnchors(
            RectTransform.Axis.Vertical,
            length * Mathf.Abs(scale.x / ps.x)
        );
        rt.position += box.TransformPoint(area.center) - rt.TransformPoint(rt.rect.center);
    }

    sealed class BowSlotScale : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(SlotView), "ScaleItem");

        [PatchPostfix]
        static void Postfix(SlotView __instance) => FitBow(__instance);
    }

    sealed class BowSlotIcon : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ItemView), "IconChangedHandler");

        [PatchPostfix]
        static void Postfix(ItemView __instance)
        {
            if (__instance.Item?.TemplateId == Compound)
                FitBow(__instance.GetComponentInParent<SlotView>());
        }
    }

    static void Stow(BodySlot slot, GameObject model)
    {
        if (
            slot.EquipmentSlot != EFT.InventoryLogic.EquipmentSlot.FirstPrimaryWeapon
            && slot.EquipmentSlot != EFT.InventoryLogic.EquipmentSlot.SecondPrimaryWeapon
        )
            return;
        if (!model)
            return;
        if (
            slot._item != null
                ? slot._item.TemplateId != Compound
                : !model.name.StartsWith("ht_compound_", StringComparison.Ordinal)
        )
            return;
        var driver = model.GetComponent<BowCarry>();
        if (!driver)
            driver = model.AddComponent<BowCarry>();
        driver.Bind(slot, model, BowCenter);
    }

    sealed class BowBack : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(BodySlot), "CreateAndParent");

        [PatchPostfix]
        static void Postfix(BodySlot __instance, GameObject __1) =>
            Stow(__instance, __instance.Model ? __instance.Model : __1);
    }

    sealed class BowPack : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(BodySlot), "ChangePositionAfterBackpackChanged");

        [PatchPostfix]
        static void Postfix(BodySlot __instance) => Stow(__instance, __instance.Model);
    }
}

public sealed class BowCarry(IntPtr ptr) : MonoBehaviour(ptr)
{
    BodySlot slot;
    Transform mount,
        frame;
    Vector3 center;

    internal void Bind(BodySlot owner, GameObject model, Vector3 pivot)
    {
        slot = owner;
        mount = model.transform.parent;
        center = pivot;
        frame = null;
        enabled = true;
    }

    void LateUpdate()
    {
        // Operate only on this equipped bow while it belongs to the same carry mount.
        if (
            slot == null
            || !slot._playerBody
            || slot.Model != gameObject
            || (slot._item != null && slot._item.TemplateId != "2e491a563edf99b672525063")
        )
        {
            enabled = false;
            slot = null;
            frame = null;
            mount = null;
            return;
        }
        if (!transform.parent)
            return;
        if (transform.parent != mount)
        {
            mount = transform.parent;
            frame = null;
        }
        if (!frame || !frame.gameObject.activeInHierarchy)
        {
            frame = null;
            foreach (var node in GetComponentsInChildren<Transform>(false))
                if (node.name == "ht_compound_LOD0" || node.name == "ht_compound_LOD1")
                {
                    frame = node.parent;
                    break;
                }
            if (!frame)
                return;
        }
        var up = slot._playerBody.transform.up;
        if (Vector3.Dot(frame.forward, up) > .99999f)
            return;
        var anchor = frame.TransformPoint(center);
        var tr = transform;
        tr.rotation = Quaternion.FromToRotation(frame.forward, up) * tr.rotation;
        tr.position += anchor - frame.TransformPoint(center);
    }
}
