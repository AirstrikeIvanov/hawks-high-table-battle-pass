using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    internal static void ReportSight(string message) => log?.LogInfo(message);
}

internal sealed partial class BowRig
{
    // Model 069. The screen faces local +Y, with +Z at the top.
    Mesh smartDot,
        smartText;
    Material dotInk,
        textInk;
    GameObject dotObject;
    int printed = -1;
    float retryDot;
    bool displayFailed,
        displayReported;

    Mesh AddDisplay(string name, Material ink, out GameObject panel)
    {
        panel = new GameObject(name);
        panel.layer = root.layer;
        panel.transform.SetParent(root.transform, false);
        var mesh = new Mesh { name = name };
        panel.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = panel.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = ink;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return mesh;
    }

    // Use the interpolated pose so one-frame transitions cannot blank an aligned sight.
    bool DotVisible() =>
        dotObject
        && !lowering
        && !wall
        && !sprintLoop
        && freeHand < .01f
        && !owner.IsLooking
        && owner.FirstPersonPointOfView
        && (dotObject.activeSelf ? aim > .76f : Aiming && aim > .90f);

    void DisposeDot()
    {
        if (dotObject)
        {
            dotObject.SetActive(false);
            Object.Destroy(dotObject);
        }
        if (smartDot)
            Object.Destroy(smartDot);
        if (dotInk)
            Object.Destroy(dotInk);
        dotObject = null;
        smartDot = null;
        dotInk = null;
    }

    void CreateDot()
    {
        var shader = Shader.Find("Sprites/Default");
        if (!shader)
            shader = Shader.Find("Unlit/Transparent");
        if (!shader)
            throw new InvalidOperationException("No transparent display shader");
        dotInk = new Material(shader) { renderQueue = 3995 };
        // The opaque centre is local geometry, independent of streamed scope textures.
        dotInk.mainTexture = Texture2D.whiteTexture;
        dotInk.color = new Color(1, .045f, .012f, 1);
        smartDot = AddDisplay("HT Smart 1x dot", dotInk, out dotObject);
        const int steps = 32;
        var vertices = new Vector3[steps + 1];
        var uv = new Vector2[steps + 1];
        var indices = new int[steps * 3];
        uv[0] = new Vector2(.5f, .5f);
        for (int i = 0; i < steps; i++)
        {
            float a = 2 * Mathf.PI * i / steps;
            float x = Mathf.Cos(a),
                y = Mathf.Sin(a);
            vertices[i + 1] = new Vector3(x, 0, y) * .00117f;
            uv[i + 1] = uv[0] + new Vector2(x, y) * .055f;
            indices[i * 3 + 1] = (i + 1) % steps + 1;
            indices[i * 3 + 2] = i + 1;
        }
        smartDot.vertices = vertices;
        smartDot.uv = uv;
        smartDot.triangles = indices;
        dotObject.transform.localPosition = new Vector3(center.x, -.0466f, center.z);
        dotObject.SetActive(false);
        CompoundBow.ReportSight("Smart 1x local dot ready");
    }

    void CreateDisplay()
    {
        textInk = new Material(dotInk.shader) { renderQueue = 3994 };
        if (!digits)
            digits = ReadMark("digits");
        textInk.mainTexture = digits;
        textInk.color = new Color(1f, .34f, .095f, 1);
        smartText = AddDisplay("HT Smart range", textInk, out rangeObject);
    }

    // Keep the rangefinder camera independent of the hand rig and its update phase.
    void RefreshSmartDisplay()
    {
        if (!dotObject || !smartDot || !dotInk)
        {
            if (Time.unscaledTime < retryDot)
                return;
            try
            {
                DisposeDot();
                CreateDot();
            }
            catch (Exception ex)
            {
                DisposeDot();
                retryDot = Time.unscaledTime + 1;
                Debug.LogError("[High Table] Smart dot: " + ex);
                return;
            }
        }
        if (displayFailed)
            return;
        try
        {
            UpdateDisplay(ViewCamera);
        }
        catch (Exception ex)
        {
            displayFailed = true;
            Debug.LogError("[High Table] Smart display refresh: " + ex);
        }
    }

    void UpdateDisplay(Camera cam)
    {
        if (!optical || variable || displayFailed)
            return;
        if (!rangeObject)
            CreateDisplay();
        bool show = DotVisible();
        UpdateRangePower();
        if (!rangePowered || Time.unscaledTime < rangeTime)
            return;
        CaptureDistance(cam);
        int value = Mathf.Clamp(distanceMeters, 0, 999);
        if (show && !displayReported)
        {
            CompoundBow.ReportSight(
                $"Smart 1x ADS camera={(cam ? cam.name : "eye")} dot={dotObject.activeInHierarchy} distance={value}m"
            );
            displayReported = true;
        }
        if (printed == value)
            return;
        printed = value;
        int count =
            value > 99 ? 3
            : value > 9 ? 2
            : 1;
        var vertices = new Vector3[4 * count];
        var uv = new Vector2[4 * count];
        var indices = new int[6 * count];
        for (int i = 0; i < count; i++, value /= 10)
        {
            float x = -.01045f - i * .0073f;
            const float y = -.04505f,
                z = .14785f,
                h = .0086f;
            int j = 4 * i,
                k = 6 * i;
            vertices[j] = new Vector3(x - .0072f, y, z);
            vertices[j + 1] = new Vector3(x - .0072f, y, z + h);
            vertices[j + 2] = new Vector3(x, y, z + h);
            vertices[j + 3] = new Vector3(x, y, z);
            float v = 1 - (value % 10) * .1f;
            // DigitalDisplayFontTex stores mirrored glyphs. Flip U per digit only.
            uv[j] = new Vector2(1, v - .1f);
            uv[j + 1] = new Vector2(1, v);
            uv[j + 2] = new Vector2(0, v);
            uv[j + 3] = new Vector2(0, v - .1f);
            indices[k] = j;
            indices[k + 1] = j + 1;
            indices[k + 2] = j + 2;
            indices[k + 3] = j;
            indices[k + 4] = j + 2;
            indices[k + 5] = j + 3;
        }
        smartText.Clear();
        smartText.vertices = vertices;
        smartText.uv = uv;
        smartText.triangles = indices;
    }

    void DisposeDisplay()
    {
        DisposeRange();
        DisposeDot();
        if (smartText)
            Object.Destroy(smartText);
        if (textInk)
            Object.Destroy(textInk);
    }
}
