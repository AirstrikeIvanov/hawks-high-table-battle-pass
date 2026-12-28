using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT.SeasonBP;
using EFT.UI.Seasons;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hawks.HighTableBattlePass;

// The environment canvas is shared by screens. Keep the native additive blend
// until the last visible High Table surface leaves, including overlapping fades.
public sealed class GoldGlow(IntPtr ptr) : MonoBehaviour(ptr)
{
    static readonly HashSet<int> visible = new();
    static readonly List<Action> restore = new();
    static Material glow;

    void OnEnable()
    {
        if (!GoldTheme.Metal || !visible.Add(GetInstanceID()) || restore.Count != 0)
            return;
        var canvas = GameObject.Find("Environment UI/Common/Glow Canvas")
            ?? GameObject.Find("Common/Glow Canvas");
        if (!canvas)
            return;
        if (!glow)
        {
            glow = new Material(GoldTheme.Metal);
            glow.SetFloat("_GoldDst", 1f);
            glow.SetFloat("_SolidGold", 1f);
        }
        foreach (var name in new[] { "TopGlowPve", "TopGlowPvPSeason", "TopGlowRegular" })
        {
            var node = canvas.transform.Find(name);
            if (!node)
                continue;
            var image = node.GetComponent<Image>();
            if (!image)
                continue;
            var original = image.material;
            restore.Add(() =>
            {
                if (image && image.material == glow)
                    image.material = original;
            });
            image.material = glow;
        }
    }

    void OnDisable()
    {
        if (!visible.Remove(GetInstanceID()) || visible.Count != 0)
            return;
        foreach (var reset in restore)
            reset();
        restore.Clear();
    }

    internal static void Set(GameObject root, bool active)
    {
        var hook = root.GetComponent<GoldGlow>();
        if (!hook && active)
            hook = root.AddComponent<GoldGlow>();
        if (hook)
            hook.enabled = active;
    }
}

public sealed class ReceiptLifetime(IntPtr ptr) : MonoBehaviour(ptr)
{
    void OnDisable() => GoldReceipt.Clear(gameObject);
}

internal sealed class GoldReceipt : ModulePatch
{
    static readonly List<Action> restore = new();
    static GameObject owner;
    static Material gold;

    internal static void Clear(GameObject root)
    {
        if (!owner || root == owner)
        {
            if (owner)
                GoldGlow.Set(owner, false);
            owner = null;
            foreach (var reset in restore)
                reset();
            restore.Clear();
        }
    }

    protected override MethodBase GetTargetMethod() =>
        typeof(BattlePassRewardReceivedPanel)
            .GetMethods()
            .Single(m =>
                m.Name == "Show"
                && m.GetParameters().Length == 3
                && m.GetParameters()[0].ParameterType == typeof(BattlePassReward)
            );

    [PatchPrefix]
    static void Prefix() => Clear(owner);

    [PatchPostfix]
    static void Postfix(BattlePassRewardReceivedPanel __instance, BattlePassReward __0)
    {
        if (__0?.BattlePass?.Id.ToString() != PassPage.High || !GoldTheme.Metal)
            return;
        owner = __instance.gameObject;
        if (!owner.GetComponent<ReceiptLifetime>())
            owner.AddComponent<ReceiptLifetime>();
        GoldGlow.Set(owner, true);
        if (!gold)
        {
            gold = new Material(GoldTheme.Metal);
            gold.SetFloat("_SolidGold", 1f);
        }
        foreach (var image in owner.GetComponentsInChildren<Image>(true))
        {
            if (image == __instance._image)
                continue;
            var original = image.material;
            restore.Add(() =>
            {
                if (image)
                    image.material = original;
            });
            image.material = gold;
        }
        foreach (var label in owner.GetComponentsInChildren<TMP_Text>(true))
        {
            var original = label.color;
            var gradient = label.enableVertexGradient;
            restore.Add(() =>
            {
                if (label)
                {
                    label.color = original;
                    label.enableVertexGradient = gradient;
                }
            });
            label.enableVertexGradient = false;
            label.color = new Color(1f, .81f, .43f, original.a);
        }
    }
}
