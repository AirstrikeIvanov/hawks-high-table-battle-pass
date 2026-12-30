using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.AssetsManager;
using EFT.Ballistics;
using EFT.CameraControl;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

public sealed class ArrowScene(IntPtr ptr) : MonoBehaviour(ptr)
{
    void LateUpdate() => CompoundBow.StepArrows(this);

    void OnDestroy() => CompoundBow.EndArrows(Pointer);
}

internal static partial class CompoundBow
{
    static ArrowScene scene;
    static GameWorld world;
    static Material white,
        green;
    static Mesh nockMesh;

    // A loot prefab can return to the object pool without being destroyed.
    static readonly List<(LootItem loot, string id, GameObject marker)> nocks = new();

    static void EnsureArrowScene(GameWorld game)
    {
        if (!scene || game != world)
        {
            if (scene != null)
                EndArrows(scene.Pointer);
            world = game;
            scene = game.gameObject.AddComponent<ArrowScene>();
        }
        scene.enabled = true;
    }

    static void LightNock(Transform shaft, Vector3 forward, LootItem loot = null)
    {
        if (!shaft || !world || !world.MainPlayer)
            return;
        if (!green)
        {
            var shader = Shader.Find("Sprites/Default");
            if (!shader)
                return;
            green = new Material(shader) { color = new Color(.15f, 3.5f, .28f, 1f) };
        }
        if (!nockMesh)
        {
            // Closed luminous collar with a translucent outer glow. No light or collider.
            const int sides = 12;
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var indices = new List<int>();
            foreach (var (radius, alpha) in new[] { (.00375f, 1f), (.006f, .11f), (.0085f, .035f) })
            {
                int start = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * (2 * Mathf.PI / sides);
                    float x = radius * Mathf.Cos(angle),
                        y = radius * Mathf.Sin(angle);
                    vertices.Add(new Vector3(x, y, -.011f));
                    vertices.Add(new Vector3(x, y, .002f));
                    colors.Add(new Color(1, 1, 1, alpha));
                    colors.Add(new Color(1, 1, 1, alpha));
                    int a = start + i * 2,
                        b = start + ((i + 1) % sides) * 2;
                    indices.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 });
                    if (i > 0 && i < sides - 1)
                        indices.AddRange(new[] { start, b, a, start + 1, a + 1, b + 1 });
                }
            }
            nockMesh = new Mesh
            {
                name = "HT green nock",
                vertices = vertices.ToArray(),
                colors = colors.ToArray(),
                triangles = indices.ToArray(),
            };
            nockMesh.RecalculateBounds();
        }
        var marker = new GameObject("HT green nock");
        marker.transform.SetPositionAndRotation(
            shaft.position,
            Quaternion.FromToRotation(Vector3.forward, forward)
        );
        marker.transform.SetParent(shaft, true);
        marker.AddComponent<MeshFilter>().sharedMesh = nockMesh;
        var renderer = marker.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = green;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (loot)
            nocks.Add((loot, loot.ItemId, marker));
    }

    static readonly Dictionary<IntPtr, Flight> flying = new();
    static readonly List<Flight> effects = new();
    const float Fade = .22f;

    static void EnableArrowEffects()
    {
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<ArrowScene>();
        new HitArrow().Enable();
        new RestoreArrowGravity().Enable();
    }

    // Register only shots created by this bow. A volley has separate trails but no pickups.
    static void TrackArrow(Shot shot, BowRig rig, string template, Player shooter)
    {
        try
        {
            var game = Singleton<GameWorld>.Instance;
            if (!game || !shooter || shot.Parent != null)
                return;
            EnsureArrowScene(game);
            var key = ArrowKey(template);
            var asset = rig?.ArrowAsset(key) ?? default;
            var f = new Flight
            {
                Shot = shot,
                Id = shot.Pointer,
                AmmoPtr = shot.Ammo.Pointer,
                FireIndex = shot.FireIndex,
                Source = shot.Weapon.Pointer,
                Template = template,
                Length = Length(template),
                Recover = ArrowRegistry.Recoverable(key),
                Practice =
                    (!NetworkRequired && game.MainPlayer == null)
                    || game.MainPlayer?.TryCast<HideoutPlayer>() != null,
                Mesh = asset.mesh,
                Surface = asset.material,
                Direction = shot.StartVelocity.normalized,
                Start = Time.time,
            };
            if (flying.TryGetValue(f.Id, out var old))
                old.Done = true;
            flying[f.Id] = f;
            effects.Add(f);
            f.Sample(shot.StartPosition);
        }
        catch (Exception e)
        {
            log.LogError("Arrow flight: " + e);
        }
    }

    sealed class HitArrow : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Shot), nameof(Shot.HandleCollision));

        [PatchPostfix]
        static void Postfix(Shot __instance, Vector3 __2)
        {
            if (!flying.TryGetValue(__instance.Pointer, out var f))
                return;
            try
            {
                if (f.Matches(__instance) && __instance.BulletState == Shot.EBulletState.StopHit)
                    f.Stop(__instance, __2);
            }
            catch (Exception e)
            {
                f.Done = true;
                log.LogError("Arrow collision: " + e);
            }
        }
    }

    internal static void EndArrows(IntPtr id)
    {
        if (scene == null || scene.Pointer != id)
            return;
        foreach (var f in effects)
            f.Dispose();
        effects.Clear();
        flying.Clear();
        foreach (var n in nocks)
            if (n.marker)
                Object.Destroy(n.marker);
        nocks.Clear();
        if (green)
            Object.Destroy(green);
        if (nockMesh)
            Object.Destroy(nockMesh);
        green = null;
        nockMesh = null;
        if (white)
            Object.Destroy(white);
        white = null;
        world = null;
        scene = null;
    }

    internal static void StepArrows(ArrowScene driver)
    {
        if (!scene || driver.Pointer != scene.Pointer || !world)
            return;
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            var f = effects[i];
            try
            {
                if (f.Step())
                    continue;
            }
            catch (Exception e)
            {
                log.LogError("Arrow impact: " + e);
            }
            if (flying.TryGetValue(f.Id, out var current) && current == f)
                flying.Remove(f.Id);
            f.Dispose();
            effects.RemoveAt(i);
        }
        for (int i = nocks.Count - 1; i >= 0; i--)
        {
            var n = nocks[i];
            if (n.marker && n.loot && n.loot.gameObject.activeInHierarchy && n.loot.ItemId == n.id)
                continue;
            if (n.marker)
                Object.Destroy(n.marker);
            nocks.RemoveAt(i);
        }
        driver.enabled = effects.Count != 0 || nocks.Count != 0;
    }

    sealed class Flight
    {
        internal Shot Shot;
        internal IntPtr Id,
            AmmoPtr,
            Source;
        internal int FireIndex;

        internal bool Matches(Shot shot) =>
            !Done
            && shot.FireIndex == FireIndex
            && shot.Ammo?.Pointer == AmmoPtr
            && shot.Weapon?.Pointer == Source;

        internal string Template;
        internal bool Recover,
            Practice,
            Done;
        internal float Length,
            Start;
        internal Vector3 Direction;
        internal Mesh Mesh;
        internal Material Surface;
        bool impact,
            placed,
            stationary,
            registered,
            shaftVisible;
        internal Vector3 point;
        Vector3 localPoint,
            localAxis;
        Collider hit;
        Transform anchor;
        IPlayer victim;
        EBodyPartColliderType? bodyPart;
        GameObject visual,
            trail;
        LootItem loot;
        string itemId;
        Mesh ribbon;
        readonly List<(float time, Vector3 pos)> points = new();

        internal void Stop(Shot shot, Vector3 incoming)
        {
            if (Done)
                return;
            Done = true;
            hit = shot.HitCollider;
            point = shot.HitPoint;
            if (incoming.sqrMagnitude > .001f)
                Direction = incoming.normalized;
            impact = hit && Direction.sqrMagnitude > .9f;
            if (!impact || !Recover)
                return;
            // Record the hit in the collider's own pose before its next animation update.
            anchor = hit.transform;
            localPoint = anchor.InverseTransformPoint(point);
            localAxis = anchor.InverseTransformDirection(Direction);
        }

        internal void Sample(Vector3 p)
        {
            if (points.Count == 0 || (points[^1].pos - p).sqrMagnitude > .000001f)
                points.Add((Time.time, p));
        }

        internal bool Step()
        {
            if (!Done)
            {
                if (Time.time - Start > 30 || !Matches(Shot))
                    Done = true;
                else if (Shot.BulletState == Shot.EBulletState.StopHit)
                    Stop(Shot, Direction);
                else
                {
                    if (Shot.CurrentVelocity.sqrMagnitude > .001f)
                        Direction = Shot.CurrentVelocity.normalized;
                    Sample(Shot.CurrentPosition);
                    if (Shot.IsShotFinished)
                    {
                        if (Shot.HitCollider)
                            Stop(Shot, Direction);
                        else
                            Done = true;
                    }
                }
            }
            if (Done && !placed)
            {
                placed = true;
                Shot = null;
                if (flying.TryGetValue(Id, out var current) && current == this)
                    flying.Remove(Id);
                if (impact)
                {
                    Sample(point);
                    if (Recover && hit && anchor)
                        Embed();
                }
            }
            Draw();
            if (anchor && !stationary)
            {
                point = anchor.TransformPoint(localPoint);
                Direction = anchor.TransformDirection(localAxis).normalized;
                if (visual)
                    Pose(visual.transform, true);
                // Dedicated hosts can own a hit even without a rendered shaft.
                if (
                    !Practice
                    && !registered
                    && victim != null
                    && victim.HealthController?.IsAlive == false
                )
                {
                    FollowCorpse();
                    victim = null;
                    bool hide = (NetworkRequired && !HostRaid) || (Pickup() && shaftVisible);
                    if (hide && visual)
                    {
                        Object.Destroy(visual);
                        visual = null;
                    }
                }
                if (loot && loot.gameObject.activeInHierarchy && loot.ItemId == itemId)
                    Pose(loot.transform, false);
                else
                {
                    if (itemId != null && registered && visual)
                    {
                        Object.Destroy(visual);
                        visual = null;
                    }
                    loot = null;
                }
            }
            else if (!anchor && visual)
            {
                Object.Destroy(visual);
                visual = null;
            }
            return !Done
                || points.Count > 0
                || (
                    !stationary
                    && anchor
                    && (visual || loot || (HostRaid && victim != null && !registered))
                );
        }

        void Pose(Transform t, bool raw)
        {
            t.SetPositionAndRotation(
                point - Direction * (Length - .05f),
                Quaternion.FromToRotation(raw ? Vector3.back : Vector3.down, Direction)
            );
        }

        void ShowShaft()
        {
            if (visual || !Mesh || !Surface)
                return;
            visual = new GameObject("HT embedded arrow");
            visual.AddComponent<MeshFilter>().sharedMesh = Mesh;
            visual.AddComponent<MeshRenderer>().sharedMaterial = Surface;
            Pose(visual.transform, true);
            if (!registered)
                LightNock(visual.transform, Direction);
        }

        void Embed()
        {
            var body = hit.GetComponentInParent<BodyPartCollider>();
            if (body)
            {
                victim = body.Player;
                bodyPart = body.BodyPartColliderType;
            }
            if (
                victim == null
                && world.PlayersColliders != null
                && world.PlayersColliders.TryGetValue(hit, out var player)
            )
                victim = player;
            if (victim != null && victim.HealthController?.IsAlive == false)
                FollowCorpse();
            if (
                !Practice
                && NetworkRequired
                && !HostRaid
                && (victim == null || victim.HealthController?.IsAlive == false)
            )
            {
                anchor = null;
                return;
            }
            if (
                !Practice
                && (victim == null || victim.HealthController?.IsAlive == false)
                && Pickup()
            )
            {
                stationary =
                    !visual && victim == null && hit.gameObject.isStatic && !hit.attachedRigidbody;
                return;
            }
            ShowShaft();
        }

        void FollowCorpse()
        {
            var player = victim?.TryCast<Player>();
            if (!player || !player.Corpse || !player.Corpse.PlayerBody || !bodyPart.HasValue)
                return;
            var bones = player.Corpse.PlayerBody.PlayerBones;
            if (!bones || bones.BodyPartColliders == null)
                return;
            foreach (var part in bones.BodyPartColliders)
            {
                if (!part || part.BodyPartColliderType != bodyPart.Value)
                    continue;
                anchor = part.transform;
                point = anchor.TransformPoint(localPoint);
                Direction = anchor.TransformDirection(localAxis).normalized;
                return;
            }
        }

        internal bool Pickup(string sharedId = null)
        {
            GameObject go = null;
            try
            {
                if (NetworkRequired && sharedId == null && !HostRaid)
                    return false;
                itemId = sharedId ?? MongoID.Generate().ToString();
                var arrow = Singleton<ItemFactory>
                    .Instance.CreateItem(itemId, Template, null)
                    .Cast<Ammo>();
                arrow.StackObjectsCount = 1;
                arrow.IsUsed = false;
                arrow.SpawnedInSession = false;
                string key = Template + " ShortName";
                string label = key.Localized();
                if (string.IsNullOrWhiteSpace(label) || label.Contains(Template))
                    label = ArrowKey(Template) switch
                    {
                        "arrow" => "Field arrow",
                        "arrow3" => "AP-3 arrow",
                        "arrow4" => "AP-4 arrow",
                        "arrow5" => "AP-5 arrow",
                        _ => "Arrow",
                    };
                var source = new ItemController(arrow, itemId, label, false, EOwnerType.Profile);
                if (arrow.CurrentAddress == null)
                    arrow.CurrentAddress = source.CreateItemAddress();
                if (source.RootItem?.Pointer != arrow.Pointer || arrow.CurrentAddress == null)
                    throw new InvalidOperationException("Arrow missing root address");
                go = Singleton<ObjectsFactory>.Instance.CreateLootPrefab(
                    arrow,
                    ECameraType.Default,
                    null
                );
                if (!go)
                    return false;
                Pose(go.transform, false);
                loot = world.CreateStaticLoot(go, arrow, label, false, null, null, Vector3.zero);
                GC.KeepAlive(source);
                if (!loot || loot.ItemId != itemId || loot.ItemOwner?.RootItem?.Id != itemId)
                {
                    loot = null;
                    AssetPoolObject.ReturnToPool(go, true);
                    log.LogError("Arrow loot did not register " + itemId);
                    return false;
                }
                registered = true;
                if (HostRaid && sharedId == null)
                {
                    try
                    {
                        ShareArrow?.Invoke(itemId, Template, point, Direction);
                    }
                    catch (Exception ex)
                    {
                        log.LogError("Arrow broadcast failed: " + ex);
                    }
                }
                go.SetActive(true);
                bool visible = false;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh || !mf.sharedMesh.name.StartsWith("hawks_delta_arrow_"))
                        continue;
                    var renderer = mf.GetComponent<MeshRenderer>();
                    if (!renderer)
                        continue;
                    mf.gameObject.SetActive(true);
                    renderer.enabled = true;
                    renderer.forceRenderingOff = false;
                    visible |= renderer.gameObject.activeInHierarchy && renderer.sharedMaterial;
                }
                shaftVisible = visible;
                if (!visible)
                    ShowShaft();
                Pose(loot.transform, false);
                var box = loot.BoundCollider;
                if (box)
                {
                    var origin = loot.transform.position;
                    var end = origin + Direction * (Length - .055f);
                    var a = box.transform.InverseTransformPoint(origin);
                    var b = box.transform.InverseTransformPoint(end);
                    var span = b - a;
                    box.center = (a + b) * .5f;
                    box.size =
                        new Vector3(Mathf.Abs(span.x), Mathf.Abs(span.y), Mathf.Abs(span.z))
                        + Vector3.one * .045f;
                }
                // Transfer the marker when a living target becomes loot, even if the
                // fallback shaft remains visible on the corpse.
                var prior = visual ? visual.transform.Find("HT green nock") : null;
                if (prior)
                    Object.Destroy(prior.gameObject);
                if (ArrowRegistry.Recoverable(ArrowKey(Template)))
                    LightNock(loot.transform, Direction, loot);
                return true;
            }
            catch (Exception e)
            {
                log.LogError("Arrow pickup: " + e);
                if (go && !loot)
                    AssetPoolObject.ReturnToPool(go, true);
                return loot && loot.ItemId == itemId && loot.ItemOwner?.RootItem?.Id == itemId;
            }
        }

        // Alpha is computed per sample from age, independent of velocity and frame rate.
        void Draw()
        {
            if (points.Count == 0)
                return;
            float now = Time.time;
            while (points.Count > 1 && now - points[1].time >= Fade)
                points.RemoveAt(0);
            if (now - points[^1].time >= Fade)
            {
                points.Clear();
                ClearTrail();
                return;
            }
            int count = points.Count;
            var cam = world.MainPlayer ? world.MainPlayer._camera : null;
            if (count < 2 || !cam)
                return;
            if (!white)
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader)
                    return;
                white = new Material(shader) { color = Color.white };
            }
            if (!trail)
            {
                trail = new GameObject("HT arrow trail");
                trail.transform.position = points[0].pos;
                ribbon = new Mesh();
                ribbon.MarkDynamic();
                trail.AddComponent<MeshFilter>().sharedMesh = ribbon;
                var renderer = trail.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = white;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            var vertices = new Vector3[count * 2];
            var colors = new Color[count * 2];
            var indices = new int[(count - 1) * 6];
            var eye = cam.transform.position;
            for (int i = 0; i < count; i++)
            {
                var (birth, p) = points[i];
                var tangent =
                    points[Math.Min(i + 1, count - 1)].pos - points[Math.Max(0, i - 1)].pos;
                var side = Vector3.Cross(tangent, p - eye);
                if (side.sqrMagnitude < 1e-10f)
                    side = cam.transform.right;
                var extent =
                    side.normalized * Mathf.Clamp((p - eye).magnitude * .00042f, .005f, .035f);
                int j = i * 2;
                vertices[j] = p - trail.transform.position - extent;
                vertices[j + 1] = p - trail.transform.position + extent;
                colors[j] = colors[j + 1] = new Color(
                    1,
                    1,
                    1,
                    .85f * Mathf.Clamp01(1 - (now - birth) / Fade)
                );
                if (i == 0)
                    continue;
                int k = (i - 1) * 6;
                indices[k] = j - 2;
                indices[k + 1] = j - 1;
                indices[k + 2] = j;
                indices[k + 3] = j;
                indices[k + 4] = j - 1;
                indices[k + 5] = j + 1;
            }
            ribbon.Clear();
            ribbon.vertices = vertices;
            ribbon.colors = colors;
            ribbon.triangles = indices;
            ribbon.RecalculateBounds();
        }

        void ClearTrail()
        {
            if (trail)
                Object.Destroy(trail);
            if (ribbon)
                Object.Destroy(ribbon);
            trail = null;
            ribbon = null;
        }

        internal void Dispose()
        {
            ClearTrail();
            if (visual)
                Object.Destroy(visual);
        }
    }
}
