using System;
using System.Collections.Generic;
using System.Reflection;
using EFT.SeasonBP;
using EFT.UI.Seasons;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hawks.HighTableBattlePass;

public sealed class PageLifetime(IntPtr ptr) : MonoBehaviour(ptr)
{
    void OnDisable() => PassPage.Leave(gameObject);
}

internal static class PassPage
{
    internal const string High = "745a2fe79a592c82ed841af6";
    static Material crest;
    static GameObject owner;
    static readonly List<Action> undo = new();
    static readonly HashSet<int> touched = new();
    static readonly Color brass = new(1f, .805f, .425f, 1);

    internal static void Leave(GameObject panel)
    {
        if (owner == panel)
            Reset();
    }

    internal static void Reset()
    {
        if (owner)
            GoldGlow.Set(owner, false);
        owner = null;
        for (int i = undo.Count - 1; i >= 0; i--)
            undo[i]();
        undo.Clear();
        touched.Clear();
    }

    static void Style(Image image)
    {
        if (!image || !touched.Add(image.GetInstanceID()))
            return;
        var old = image.material;
        undo.Add(() =>
        {
            if (image)
                image.material = old;
        });
        image.material =
            image.name == "SeasonIcon" && image.sprite
                ? GoldTheme.Badge(image, ref crest)
                : GoldTheme.Metal;
    }

    static void Caption(TMP_Text label, bool title)
    {
        var color = label.color;
        if (!title && color.r >= Math.Max(color.g, color.b))
            return;
        var text = label.text;
        undo.Add(() =>
        {
            if (label)
            {
                label.color = color;
                if (title)
                    label.text = text;
            }
        });
        if (title)
            label.text = "HIGH\nTABLE";
        var tint = brass;
        tint.a = color.a;
        label.color = tint;
    }

    static void DecorateCard(BattleBassRewardView card)
    {
        foreach (var img in card.GetComponentsInChildren<Image>(true))
            if (img != card._image)
                Style(img);
    }

    internal static void Show(BattlePassPanel panel)
    {
        if (panel._battlePass?.Id.ToString() != High || !GoldTheme.Metal)
            return;
        owner = panel.gameObject;
        GoldGlow.Set(owner, true);
        if (!owner.GetComponent<PageLifetime>())
            owner.AddComponent<PageLifetime>();
        var parent = panel.transform.parent;
        while (parent && !parent.name.StartsWith("SeasonsHubScreen", StringComparison.Ordinal))
            parent = parent.parent;
        if (parent)
        {
            // There are two separate Background siblings, plus a screen-wide tint.
            for (int i = 0; i < parent.childCount; i++)
            {
                var layer = parent.GetChild(i);
                if (layer.name is "Background" or "Image")
                    foreach (var img in layer.GetComponentsInChildren<Image>(true))
                        Style(img);
            }
        }
        var crestText = panel.transform.Find("LeftSideIconContainer/Text (TMP)");
        foreach (var label in panel.GetComponentsInChildren<TMP_Text>(true))
            Caption(label, label.transform == crestText);
        foreach (var img in panel.GetComponentsInChildren<Image>(true))
        {
            if (img == panel._rewardView._image || img.name is "ItemIcon" or "InactiveItemIcon")
                continue;
            if (img.GetComponentInParent<BattleBassRewardView>(true))
                continue;
            Style(img);
        }
        foreach (var card in panel.GetComponentsInChildren<BattleBassRewardView>(true))
            DecorateCard(card);
    }

    internal sealed class Card : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(BattlePassRewardPageView), "InitRewardView");

        [PatchPostfix]
        static void Postfix(BattlePassReward __0, BattleBassRewardView __1)
        {
            if (
                owner
                && __0?.BattlePass?.Id.ToString() == High
                && __1.transform.IsChildOf(owner.transform)
            )
                DecorateCard(__1);
        }
    }
}
