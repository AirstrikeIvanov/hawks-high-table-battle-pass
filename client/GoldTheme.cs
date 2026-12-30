using System;
using System.Collections.Generic;
using EFT.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Hawks.HighTableBattlePass;

internal sealed class GoldTheme
{
    static Texture2D stencil,
        gleam;
    static Material metal;
    static Texture2D seal;
    Material badge;
    readonly Animation motion;
    static AnimationClip sweep;
    readonly SeasonWidget widget;
    readonly List<Action> restore = new();
    static readonly Color Gold = new(1f, .81f, .43f, 1f);

    public GoldTheme(SeasonWidget widget, RectTransform root, Texture2D logo)
    {
        this.widget = widget;
        if (!stencil || !gleam || !sweep || !metal)
            Build(logo);
        var mask = Plugin.Box(root, "Gilding", .5f, 0, 0, 336, 112);
        var matte = mask.gameObject.AddComponent<RawImage>();
        matte.texture = stencil;
        matte.raycastTarget = false;
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        var beam = Plugin.Box(mask, "Glint", .5f, -160, 0, 100, 180);
        beam.localRotation = Quaternion.Euler(0, 0, -21);
        var highlight = beam.gameObject.AddComponent<RawImage>();
        highlight.texture = gleam;
        highlight.raycastTarget = false;
        motion = mask.gameObject.AddComponent<Animation>();
        motion.AddClip(sweep, "Sweep");
        motion.clip = sweep;
        motion.playAutomatically = true;
        motion.cullingType = AnimationCullingType.AlwaysAnimate;
        motion.wrapMode = WrapMode.Loop;
    }

    public void StartSweep()
    {
        if (motion && motion.gameObject.activeInHierarchy)
            motion.Play("Sweep");
    }

    static Texture2D Texture(int width, int height, Func<int, int, Color32> sample)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            pixels[y * width + x] = sample(x, y);
        tex.SetPixels32(pixels);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.Apply(false, true);
        return tex;
    }

    internal static void Build(Texture2D logo)
    {
        var pixels = logo.GetPixels32();
        stencil = Texture(336, 112, (x, y) =>
        {
            var p = pixels[y * 336 + x];
            // Unity texture coordinates start at the bottom. Exclude the live caption.
            bool gold =
                x >= 96
                && (x < 209 || y < 64)
                && p.a > 160
                && p.r > 110
                && p.r - p.b > 36
                && p.g > 70;
            return new Color32(255, 255, 255, (byte)(gold ? 255 : 0));
        });
        gleam = Texture(128, 2, (x, y) =>
        {
            float t = (x - 63.5f) / 64;
            float a =
                .38f * MathF.Exp(-9 * t * t)
                + .38f * MathF.Exp(-140 * t * t)
                + .22f * MathF.Exp(-200 * (t + .48f) * (t + .48f));
            return new Color(1f, .99f, .84f, a);
        });
        sweep = new AnimationClip
        {
            legacy = true,
            wrapMode = WrapMode.Loop,
            name = "HighTableSweep",
        };
        var curve = new AnimationCurve();
        curve.AddKey(0, -160);
        curve.AddKey(1.85f, 240);
        curve.AddKey(4.6f, 240);
        sweep.SetCurve(
            "Glint",
            Il2CppInterop.Runtime.Il2CppType.Of<Transform>(),
            "localPosition.x",
            curve
        );
        var path = System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location),
            "secondpassgold.bundle"
        );
        var bundle = AssetBundle.LoadFromFile(path);
        if (!bundle)
            throw new InvalidOperationException("Cannot load " + path);
        try
        {
            var shader = bundle.LoadAsset("assets/gold.shader").Cast<Shader>();
            if (!shader || !shader.isSupported)
                throw new InvalidOperationException("Unsupported Second Pass UI shader");
            metal = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        finally
        {
            bundle.Unload(false);
        }
    }

    void Tint(Graphic target, Color tone)
    {
        if (!target)
            return;
        var old = target.color;
        restore.Add(() =>
        {
            if (target)
                target.color = old;
        });
        tone.a = old.a;
        target.color = tone;
    }

    void Recolor(Image image)
    {
        var old = image.material;
        restore.Add(() =>
        {
            if (image)
                image.material = old;
        });
        if (
            image.transform
                == widget.transform.Find("ContentContainer/LogoIconContainer/IconContainer/Icon")
            && image.sprite
        )
        {
            image.material = Badge(image, ref badge);
        }
        else
            image.material = metal;
    }

    internal static Material Metal => metal;

    internal static Material Badge(Image image, ref Material badge)
    {
        if (!seal)
        {
            var file = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location),
                "HighTableSeal.png"
            );
            seal = new Texture2D(2, 2, TextureFormat.RGBA32, true, true);
            if (!ImageConversion.LoadImage(seal, System.IO.File.ReadAllBytes(file), true))
                throw new InvalidOperationException("Unreadable seal");
            seal.wrapMode = TextureWrapMode.Clamp;
        }
        if (!badge)
        {
            badge = new Material(metal);
            badge.EnableKeyword("HIGH_TABLE_SEAL");
        }
        var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(image.sprite);
        badge.SetVector("_BadgeUV", new Vector4(uv.x, uv.y, uv.z - uv.x, uv.w - uv.y));
        badge.SetTexture("_Seal", seal);
        return badge;
    }

    void Images(Transform root)
    {
        if (!root)
            return;
        foreach (var image in root.GetComponentsInChildren<Image>(true))
        {
            if (image.name == "Logo")
                continue;
            Recolor(image);
        }
    }

    public void Apply(bool active)
    {
        if (!active)
        {
            foreach (var undo in restore)
                undo();
            restore.Clear();
            return;
        }
        if (restore.Count != 0)
            return;
        // Both menus animate their own copies. Keep each native sprite, slice and alpha track.
        Images(widget.transform.Find("ContentContainer"));
        Images(widget.transform.Find("HoverBlock"));
        foreach (var arrow in new[] { "PassSwitch0", "PassSwitch1" })
        {
            var box = widget.transform.Find(arrow);
            if (box)
                foreach (var line in box.GetComponentsInChildren<Image>(true))
                    if (line.name == "Chevron")
                        Tint(line, Gold);
        }
        Tint(widget._hoverText, Gold);
        Tint(widget._battlePassRewardsLabel, new Color(1, .91f, .69f, 1));
        Tint(widget._availableRewardsLabel, Gold);
        foreach (var text in widget.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true))
            if (text.name == "TitleText")
                Tint(text, new Color(.81f, .72f, .55f, 1));
    }
}
