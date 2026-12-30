using System;
using Comfort.Common;
using Diz.Resources;
using EFT;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

internal sealed partial class BowRig
{
    const string IrKey = "assets/content/items/mods/tactical/tactical_all_insight_anpeq15.bundle";
    internal bool HasSmartRange =>
        optical && !variable && owner && owner.IsYourPlayer && hands != null;
    internal bool RangeEnabled = true;
    bool rangePowered,
        irLoading,
        rangeDisposed;
    float retryIR,
        rangeDepth = 100f;
    GameObject rangeObject;
    LaserBeam irBeam;
    Action releaseIR;
    Material screen;
    Texture screenOn;

    void PrepareScreen(Material[] materials)
    {
        for (int i = 0; i < materials.Length; i++)
        {
            if (!materials[i] || !materials[i].name.StartsWith("delta_M_DigitalDisplay_Inst"))
                continue;
            screen = new Material(materials[i]);
            screenOn = screen.mainTexture;
            materials[i] = screen;
            break;
        }
    }

    void UpdateRangePower()
    {
        bool on = HasSmartRange && RangeEnabled && !lowering && owner.FirstPersonPointOfView;
        if (rangePowered != on || rangeObject.activeSelf != on)
        {
            rangePowered = on;
            rangeObject.SetActive(on);
            if (screen)
                screen.mainTexture = on ? screenOn : Texture2D.blackTexture;
            rangeTime = 0;
        }
        if (on && irBeam)
            SyncInfrared();
        if (irBeam && irBeam.gameObject.activeSelf != on)
            irBeam.gameObject.SetActive(on);
        if (on && !irBeam && !irLoading && Time.unscaledTime >= retryIR)
            LoadInfrared();
    }

    internal void RemoteInfrared()
    {
        if (
            Application.isBatchMode
            || !root
            || !optical
            || variable
            || !CompoundBow.IsReplica(owner)
        )
            return;
        rangePowered = RangeEnabled && !lowering;
        if (irBeam)
        {
            if (rangePowered)
                SyncInfrared();
            if (irBeam && irBeam.gameObject.activeSelf != rangePowered)
                irBeam.gameObject.SetActive(rangePowered);
        }
        else if (rangePowered && !irLoading && Time.unscaledTime >= retryIR)
            LoadInfrared();
    }

    async void LoadInfrared()
    {
        irLoading = true;
        Action release = null;
        GameObject clone = null;
        try
        {
            if (!Singleton<IEasyAssets>.Instantiated)
                return;
            var assets = Singleton<IEasyAssets>.Instance;
            var token = assets.Retain(new Il2CppSystem.Collections.Generic.List<string> { IrKey });
            release = () => token.Release();
            await EasyAssetsExtensions.LoadBundles(token);
            if (rangeDisposed || !root)
                return;
            var device = assets.GetAsset<GameObject>(IrKey);
            foreach (var source in device.GetComponentsInChildren<LaserBeam>(true))
            {
                if (!source.transform.parent || source.transform.parent.name != "IR_000")
                    continue;
                clone = Object.Instantiate(source.gameObject, root.transform, false);
                clone.SetActive(false);
                clone.name = "HT Smart 1x IR";
                var beam = clone.GetComponent<LaserBeam>();
                beam.RayStart = 0;
                beam.SetOwner(owner && owner.IsYourPlayer);
                irBeam = beam;
                releaseIR = release;
                release = null;
                clone = null;
                CompoundBow.ReportSight("Smart 1x native IR_000 ready");
                return;
            }
            throw new InvalidOperationException("AN/PEQ-15 IR_000 unavailable");
        }
        catch (Exception e)
        {
            retryIR = Time.unscaledTime + 10;
            Debug.LogError("[High Table] Smart IR: " + e);
        }
        finally
        {
            if (clone)
                Object.Destroy(clone);
            release?.Invoke();
            irLoading = false;
        }
    }

    void SyncInfrared()
    {
        if (!rangePowered)
            return;
        try
        {
            var tr = root.transform;
            var origin = tr.TransformPoint(new Vector3(-.01875f, -.079f, .1475f));
            var direction = -tr.up;
            if (!thirdView && Aiming && aim > .94f && !owner.IsLooking)
            {
                var cam = ViewCamera;
                var eye = cam ? cam.transform : owner.CameraPosition;
                if (eye && rangeDepth > Vector3.Distance(origin, eye.position))
                {
                    var target = eye.position + eye.forward * rangeDepth;
                    if (cam)
                    {
                        var ray = cam.ViewportPointToRay(new Vector3(.5f, .5f, 0));
                        target = ray.GetPoint(
                            rangeDepth - Vector3.Distance(eye.position, ray.origin)
                        );
                    }
                    direction = (target - origin).normalized;
                }
            }
            irBeam.transform.SetPositionAndRotation(
                origin,
                Quaternion.LookRotation(direction, tr.forward)
            );
            if (irBeam._beamInfo == null)
                return;
            var matrix = irBeam._beamInfo.BeamTransform;
            matrix.m03 = origin.x;
            matrix.m13 = origin.y;
            matrix.m23 = origin.z;
            irBeam._beamInfo.BeamTransform = matrix;
        }
        catch (Exception e)
        {
            Debug.LogError("[High Table] Smart IR pose: " + e);
            DisposeBeam();
            retryIR = Time.unscaledTime + 10;
        }
    }

    void DisposeBeam()
    {
        if (irBeam)
        {
            irBeam.gameObject.SetActive(false);
            Object.Destroy(irBeam.gameObject);
            irBeam = null;
        }
        releaseIR?.Invoke();
        releaseIR = null;
    }

    void DisposeRange()
    {
        rangeDisposed = true;
        DisposeBeam();
        if (screen)
            Object.Destroy(screen);
    }
}
