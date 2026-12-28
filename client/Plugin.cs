using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using EFT.SeasonBP;
using EFT.UI;
using EFT.UI.Seasons;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hawks.HighTableBattlePass;

[BepInPlugin("team.aminus.high-table-battle-pass", "Hawks's Battlepass : The High Table", "0.1.0")]
public sealed class Plugin : BepInEx.Unity.IL2CPP.BasePlugin
{
    const string Extra = "745a2fe79a592c82ed841af6",
        BaseId = "6a27da69f3610ccfe5e71ab5";
    static bool selected;
    static BepInEx.Logging.ManualLogSource logger;
    static Switcher current;
    static Texture2D art;

    public override void Load()
    {
        logger = Log;
        Hawks.DP12.Bootstrap.Instance = this;
        AddComponent<Hawks.DP12.Cycle>();
        new CompoundBow.BowShellSound().Enable();
        ModelView.Load();
        BowSettings.Bind(Config);
        CoinRates.Bind(Config);
        CompoundBow.Load(Log);
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<PageLifetime>();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<GoldGlow>();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<ReceiptLifetime>();
        new Open().Enable();
        new Menu().Enable();
        new Refresh().Enable();
        new CoinPayment.Crates().Enable();
        new CoinPayment.Button().Enable();
        new CoinPayment.Icon().Enable();
        new PassPage.Card().Enable();
        new GoldReceipt().Enable();
        new StilettoInspect().Enable();
    }

    static BattlePass Find(BattlePassController controller, string id)
    {
        var list = controller?._battlePasses;
        if (list != null)
            for (int i = 0; i < list.Count; i++)
                if (list[i].Id.ToString() == id)
                    return list[i];
        return null;
    }

    sealed class Open : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(BattlePassPanel)
                .GetMethods()
                .Single(x => x.Name == "Show" && x.GetParameters().Length == 3);

        [PatchPrefix]
        static void Prefix(ref BattlePass __0, BattlePassController __1)
        {
            PassPage.Reset();
            CoinPayment.Prepare();
            if (selected && __0?.Id.ToString() == BaseId)
                __0 = Find(__1, Extra) ?? __0;
        }

        [PatchPostfix]
        static void Postfix(BattlePassPanel __instance)
        {
            CoinPayment.Show(__instance);
            PassPage.Show(__instance);
        }
    }

    sealed class Menu : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(MenuScreen)
                .GetMethods()
                .Single(x => x.Name == "Show" && x.GetParameters().Length == 5);

        [PatchPostfix]
        static void Postfix(MenuScreen __instance, EFT.Profile __3) =>
            Bind(__instance._seasonWidget, __3);
    }

    sealed class Refresh : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(MenuScreen), "RefreshSeasonWidget");

        [PatchPostfix]
        static void Postfix(MenuScreen __instance, EFT.Profile __0) =>
            Bind(__instance._seasonWidget, __0);
    }

    static void Bind(SeasonWidget widget, EFT.Profile profile)
    {
        if (!widget)
            return;
        try
        {
            var controller = profile?.BattlePass;
            var original = Find(controller, BaseId);
            var extra = Find(controller, Extra);
            if (original == null || extra == null)
            {
                selected = false;
                if (current?.Widget == widget)
                    current.Hide();
                return;
            }
            if (!art)
            {
                var file = Path.Combine(
                    Path.GetDirectoryName(typeof(Plugin).Assembly.Location),
                    "HighTable_336x112.png"
                );
                art = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(art, File.ReadAllBytes(file), false))
                    throw new IOException(file);
                art.wrapMode = TextureWrapMode.Clamp;
            }
            if (current?.Widget != widget)
                current = new Switcher(widget);
            current.Show(original, extra);
        }
        catch (Exception ex)
        {
            selected = false;
            logger.LogError(ex);
        }
    }

    internal static RectTransform Box(
        Transform parent,
        string name,
        float anchor,
        float x,
        float y,
        float w,
        float h
    )
    {
        var go = new GameObject(name, new Il2CppSystem.Type[] { Il2CppType.Of<RectTransform>() });
        var r = go.GetComponent<RectTransform>();
        r.SetParent(parent, false);
        go.AddComponent<LayoutElement>().ignoreLayout = true;
        r.anchorMin = r.anchorMax = new Vector2(anchor, .5f);
        r.sizeDelta = new Vector2(w, h);
        r.anchoredPosition = new Vector2(x, y);
        return r;
    }

    sealed class Switcher
    {
        public readonly SeasonWidget Widget;
        readonly GameObject left,
            right,
            logo;
        BattlePass normal,
            high;
        readonly CanvasGroup nativeLogo;
        readonly GoldTheme theme;
        bool hidden;
        float originalAlpha;

        public Switcher(SeasonWidget widget)
        {
            Widget = widget;
            var container = widget.transform.Find(
                "ContentContainer/LogoIconContainer/LogoContainer"
            );
            if (!container)
                throw new InvalidOperationException("Missing SeasonWidget logo group");
            nativeLogo = container.GetComponent<CanvasGroup>();
            if (!nativeLogo)
                nativeLogo = container.gameObject.AddComponent<CanvasGroup>();
            var root = Box(widget.transform, "HighTable", 0, 238, 0, 336, 112);
            logo = root.gameObject;
            // Leave the upper-right quadrant for live text at the menu's UI scale.
            Slice(root, 0, 0, 209, 112);
            Slice(root, 209, 0, 127, 64);
            var label = Text(Box(root, "Pass", .5f, 95, 21, 108, 18), "BATTLE PASS", 13);
            label.characterSpacing = 4;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = 13;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            theme = new GoldTheme(widget, root, art);
            logo.SetActive(false);
            GoldGlow.Set(logo, true);
            left = Arrow(0, -21);
            right = Arrow(1, 21);
        }

        static void Slice(RectTransform parent, float x, float y, float w, float h)
        {
            var img = Box(parent, "Art", 0, x + w / 2, y + h / 2 - 56, w, h)
                .gameObject.AddComponent<RawImage>();
            img.texture = art;
            img.uvRect = new Rect(x / 336, y / 112, w / 336, h / 112);
            img.raycastTarget = false;
        }

        TextMeshProUGUI Text(RectTransform rect, string value, float size)
        {
            var t = rect.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = Widget._battlePassRewardsLabel.font;
            t.text = value;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(1, .82f, .4f, 1);
            t.raycastTarget = false;
            return t;
        }

        GameObject Arrow(float anchor, float offset)
        {
            var box = Box(Widget.transform, "PassSwitch" + anchor, anchor, offset, 0, 38, 64);
            var hit = box.gameObject.AddComponent<Image>();
            hit.color = new Color(.32f, .34f, .32f, .8f);
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            var colors = button.colors;
            colors.normalColor = new Color(.25f, .3f, .27f, .34f);
            colors.highlightedColor = new Color(.9f, .72f, .36f, .7f);
            colors.pressedColor = new Color(.95f, .82f, .53f, .9f);
            button.colors = colors;
            for (int i = -1; i <= 1; i += 2)
            {
                var arm = Box(box, "Chevron", .5f, 0, i * 4, 12, 2);
                arm.localRotation = Quaternion.Euler(0, 0, (anchor == 0 ? 45 : -45) * i);
                var line = arm.gameObject.AddComponent<Image>();
                line.raycastTarget = false;
                line.color = new Color(.78f, .81f, .76f, 1);
            }
            button.onClick.AddListener((UnityEngine.Events.UnityAction)(Action)Toggle);
            return box.gameObject;
        }

        void Toggle()
        {
            selected = !selected;
            Render();
        }

        public void Show(BattlePass a, BattlePass b)
        {
            normal = a;
            high = b;
            left.SetActive(true);
            right.SetActive(true);
            Render();
        }

        public void Hide()
        {
            left.SetActive(false);
            right.SetActive(false);
            SetLogo(false);
            normal = high = null;
        }

        void SetLogo(bool active)
        {
            theme.Apply(active);
            logo.SetActive(active);
            if (active == hidden)
                return;
            if (active)
                theme.StartSweep();
            if (active)
                originalAlpha = nativeLogo.alpha;
            nativeLogo.alpha = active ? 0 : originalAlpha;
            hidden = active;
        }

        void Render()
        {
            var pages = (selected ? high : normal)._pages;
            int count = 0,
                done = 0;
            for (int i = 0; i < pages.Count; i++)
            {
                count += pages[i].RewardCount;
                done += pages[i].RewardsClaimed;
            }
            Widget._data = new SeasonWidgetData(done, count, Widget._data.AvailableSeasonalRewards);
            Widget.UpdateBattlePassRewards();
            SetLogo(selected);
        }
    }
}
