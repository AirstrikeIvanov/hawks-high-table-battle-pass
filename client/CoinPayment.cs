using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.SeasonBP;
using EFT.UI.Seasons;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal static class CoinPayment
{
    const string High = "745a2fe79a592c82ed841af6";
    static readonly List<System.Action> undo = new();

    internal static void Prepare()
    {
        foreach (var restore in undo)
            restore();
        undo.Clear();
    }

    static void Hide(Component widget)
    {
        if (!widget)
            return;
        var obj = widget.gameObject;
        bool old = obj.activeSelf;
        undo.Add(() =>
        {
            if (obj)
                obj.SetActive(old);
        });
        obj.SetActive(false);
    }

    internal static void Show(BattlePassPanel panel)
    {
        if (panel._battlePass?.Id.ToString() != High)
            return;

        Hide(panel._buyButton);
        var inventory = panel._inventoryItems;
        if (!inventory)
            return;
        Hide(inventory._universalDocView);
        Hide(inventory._limitField);
        var hint = inventory._hintRaycastTarget;
        if (hint)
        {
            var enabled = hint.enabled;
            undo.Add(() =>
            {
                if (hint)
                    hint.enabled = enabled;
            });
            hint.enabled = false;
        }
        foreach (var label in panel.GetComponentsInChildren<TMPro.TMP_Text>(true))
        {
            var old = label.text;
            if (string.IsNullOrWhiteSpace(old))
                continue;
            if (old.Trim() == "UI/BattlePass/DocsLimit".Localized().Trim())
            {
                Hide(label);
                continue;
            }
            string key =
                old == "UI/BattlePass/UniqueDocs".Localized() ? "Balance"
                : old == "UI/BattlePass/DocRequirement".Localized() ? "Requirement"
                : old == "UI/BattlePass/ClaimRewardHint".Localized() ? "Claim"
                : old == "UI/BattlePass/ExchangeDocs".Localized() ? "Exchange"
                : null;
            if (key == null)
                continue;
            undo.Add(() =>
            {
                if (label)
                    label.text = old;
            });
            label.text = ("HighTable/Coin/" + key).Localized();
        }
    }

    internal sealed class Icon : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(BattlePassBaseItemView), "ShowInternal");

        [PatchPostfix]
        static void Postfix(BattlePassBaseItemView __instance, BattlePassDocumentScheme __0)
        {
            if (__0?.DescriptionLocaleKey != "4291737a765c5152c6247b28 name")
                return;
            Resize(__instance._activeIcon);
            if (__instance._inactiveIcon != __instance._activeIcon)
                Resize(__instance._inactiveIcon);
        }

        static readonly HashSet<int> original = new();

        static void Resize(UnityEngine.UI.Image image)
        {
            if (!image)
                return;
            int id = image.GetInstanceID();
            if (!original.Add(id))
                return;
            var scale = image.transform.localScale;
            var rect = image.rectTransform;
            var position = rect.anchoredPosition;
            rect.anchoredPosition =
                position + new Vector2(-.07f * rect.rect.width, .07f * rect.rect.height);
            undo.Add(() =>
            {
                if (image)
                {
                    rect.localScale = scale;
                    rect.anchoredPosition = position;
                }
                original.Remove(id);
            });
            image.transform.localScale = new Vector3(scale.x * .64f, scale.y * .64f, scale.z);
        }
    }

    internal sealed class Crates : ModulePatch
    {
        static GameObject tab;
        static bool active;

        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(BattlePassExchangeWindow),
                "Show",
                new[] { typeof(BattlePass), typeof(BattlePassController), typeof(EFT.IImageLoader) }
            );

        [PatchPrefix]
        static void Prefix()
        {
            if (tab)
                tab.SetActive(active);
            tab = null;
        }

        [PatchPostfix]
        static void Postfix(BattlePassExchangeWindow __instance)
        {
            if (__instance._battlePass?.Id.ToString() != High)
                return;
            __instance.SetExchangeBoxes();
            tab = __instance._setExchangeToDocuments.gameObject;
            active = tab.activeSelf;
            tab.SetActive(false);
        }
    }

    internal sealed class Button : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(BattlePassPanel), "SetHandoverButtonActive");

        [PatchPrefix]
        static void Prefix(BattlePassPanel __instance, ref bool __0)
        {
            var reward = __instance._currentReward;
            if (!__0 || reward?.BattlePass?.Id.ToString() != High)
                return;
            var coin = reward.BattlePass.Documents[0];
            __0 =
                reward.Cost.TryGetValue(coin, out var price)
                && __instance._controller.GetDocumentCount(coin) >= price.StackObjectsCount;
        }
    }
}
