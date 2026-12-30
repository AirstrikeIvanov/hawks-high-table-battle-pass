using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

public sealed class BowPresentation(IntPtr ptr) : MonoBehaviour(ptr)
{
    void OnPreCull() => BowRig.BeforeRender(Pointer);

    // Restore the hand pose before the next animation sample.
    void Update() => BowRig.Restore(Pointer);

    void OnDisable()
    {
        BowRig.HideOcular(Pointer);
        BowRig.Restore(Pointer);
    }
}

internal sealed partial class BowRig
{
    internal sealed class Clip
    {
        internal int Frames;
        internal float[] Data;
        internal float Duration => (Frames - 1) / 60f;
    }

    sealed class Model
    {
        public int Count;
        public Mesh Mesh;
        public string[] Names;
        public Dictionary<string, Clip> Clips = new();

        public Model(string view)
        {
            var dir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
            using var input = new BinaryReader(
                File.OpenRead(Path.Combine(dir, "bow" + view + ".bin"))
            );
            int Int() => input.ReadInt32();
            float Float() => input.ReadSingle();
            string Text() => System.Text.Encoding.UTF8.GetString(input.ReadBytes(Int()));
            Vector3 Vec() => new(Float(), Float(), Float());
            Count = Int();
            Names = new string[Int()];
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var faces = new List<int[]>();
            int magStart = -1;
            for (int m = 0; m < Names.Length; m++)
            {
                Names[m] = "delta_" + Text();
                int length = Int(),
                    indices = Int(),
                    start = vertices.Count;
                if (Names[m] == "delta_Spec_RX8Mag_36")
                    magStart = start;
                for (int i = 0; i < length; i++)
                {
                    vertices.Add(Vec());
                    normals.Add(Vec());
                    uv.Add(new Vector2(Float(), Float()));
                    weights.Add(
                        new BoneWeight
                        {
                            weight0 = Float(),
                            weight1 = Float(),
                            weight2 = Float(),
                            weight3 = Float(),
                        }
                    );
                }
                for (int i = 0; i < length; i++)
                {
                    var w = weights[start + i];
                    w.boneIndex0 = input.ReadByte();
                    w.boneIndex1 = input.ReadByte();
                    w.boneIndex2 = input.ReadByte();
                    w.boneIndex3 = input.ReadByte();
                    weights[start + i] = w;
                }
                var tris = new int[indices];
                for (int i = 0; i < indices; i++)
                    tris[i] = start + Int();
                faces.Add(tris);
            }
            int total = Int(); // tracks
            for (int c = 0; c < total; c++)
            {
                var name = Text();
                int frames = Int();
                var data = new float[frames * (3 + Count * 10)];
                var raw = input.ReadBytes(data.Length * 4);
                Buffer.BlockCopy(raw, 0, data, 0, data.Length * 4);
                var prefix = "ht_compound_" + view + "_";
                if (!name.StartsWith(prefix, StringComparison.Ordinal))
                    throw new InvalidDataException(name);
                Clips.Add(name.Substring(prefix.Length), new Clip { Frames = frames, Data = data });
            }
            if (input.BaseStream.Position != input.BaseStream.Length)
                throw new InvalidDataException(view);
            int mag = Array.IndexOf(Names, "delta_Spec_RX8Mag_36");
            if (mag >= 0)
                foreach (int index in faces[mag])
                    weights[index] = new BoneWeight
                    {
                        weight0 = 1,
                        boneIndex0 = Count + RxTracks.Labels[index - magStart],
                    };
            var binds = new Matrix4x4[Count + 4];
            for (int i = 0; i < binds.Length; i++)
                binds[i] = Matrix4x4.identity;
            Mesh = new Mesh
            {
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
                name = "Hawks Bow " + view,
                vertices = vertices.ToArray(),
                normals = normals.ToArray(),
                uv = uv.ToArray(),
                bindposes = binds,
                boneWeights = weights.ToArray(),
                subMeshCount = Names.Length,
            };
            for (int i = 0; i < faces.Count; i++)
                Mesh.SetTriangles(faces[i], i);
            Mesh.RecalculateTangents();
            Mesh.RecalculateBounds();
        }
    }

    static Model first,
        third;
    readonly Transform[] bones;
    static readonly Dictionary<IntPtr, BowRig> Visible = new();
    BowPresentation presentation;
    BowHands hands;
    readonly EFT.Player owner;
    Vector3 restOffset,
        sway;
    bool follow,
        hasView;
    Quaternion cameraInHands;
    Vector3 viewOffset;
    int lastPoseFrame = -1;
    readonly Quaternion socketRotation;

    int lastRender = -1,
        lastCull = -2;
    Vector3 modelPosition,
        arrowPosition;
    float handCarry;
    bool lowering;
    Quaternion modelRotation = Quaternion.identity;

    // No world-camera FOV state.
    bool wasNocking,
        returnFromNock;
    Vector3 nockEndPosition;
    Quaternion nockEndRotation;
    bool four;

    internal bool Magnification(EFT.InputSystem.ECommand action)
    {
        if (!variable || rx8Sight || !Aiming)
            return false;
        switch (action)
        {
            case EFT.InputSystem.ECommand.ChangeScopeMagnification:
                four = !four;
                return true;
            case EFT.InputSystem.ECommand.ScopeZoomIn:
                four = true;
                return true;
            case EFT.InputSystem.ECommand.ScopeZoomOut:
                four = false;
                return true;
            default:
                return false;
        }
    }

    internal Vector3 Zero(
        Vector3 from,
        Vector3 axis,
        Vector3 direction,
        EFT.InventoryLogic.Ammo ammo,
        float speed
    )
    {
        if (
            !owner
            || !owner.IsYourPlayer
            || !ViewCamera
            || owner.IsLooking
            || !Aiming
            || aim < .98f
            || axis.sqrMagnitude < .01f
        )
            return direction;
        var eye = ViewCamera.transform;
        if (Vector3.Dot(axis.normalized, eye.forward) < .95f)
            return direction;
        var target = eye.position + eye.forward * 25f;
        return Quaternion.FromToRotation(axis, AimArrow(target - from, ammo, speed)) * direction;
    }

    // Only read the player view for alignment.
    Camera ViewCamera
    {
        get
        {
            var cam = owner._camera;
            if (cam && cam.isActiveAndEnabled)
                return cam;
            return optical && owner.IsYourPlayer ? Camera.main : null;
        }
    }
    static Texture2D digits;
    int distanceMeters;
    float rangeTime;

    void CaptureDistance(Camera cam)
    {
        var tr = root.transform;
        rangeTime = Time.unscaledTime + .1f;
        var eye = cam ? cam.transform : owner.CameraPosition;
        var ray =
            cam ? cam.ViewportPointToRay(new Vector3(.5f, .5f, 0))
            : eye ? new Ray(eye.position, eye.forward)
            : new Ray(tr.TransformPoint(center), -tr.up);
        float nearest = float.PositiveInfinity;
        foreach (
            var hit in Physics.RaycastAll(
                ray,
                Mathf.Infinity,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore
            )
        )
        {
            var t = hit.transform;
            if (!t || t.IsChildOf(owner.transform) || t.IsChildOf(tr))
                continue;
            nearest = Mathf.Min(
                nearest,
                Vector3.Distance(eye ? eye.position : ray.origin, hit.point)
            );
        }
        rangeDepth = nearest < 99999.5f ? nearest : 100f;
        distanceMeters = nearest < 99999.5f ? Mathf.RoundToInt(nearest) : 0;
    }

    bool rx8Sight;
    static Texture2D rx8Mark;

    static Texture2D ReadMark(string key)
    {
        using var file = typeof(BowRig).Assembly.GetManifestResourceStream("ht_bow_" + key);
        using var stream = new MemoryStream();
        file.CopyTo(stream);
        var mark = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        if (!ImageConversion.LoadImage(mark, stream.ToArray(), key != "digits"))
            throw new InvalidDataException(key);
        if (key == "digits")
        {
            var pixels = mark.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(255, 255, 255, pixels[i].r);
            mark.SetPixels32(pixels);
            mark.Apply(true, true);
        }
        mark.wrapMode = TextureWrapMode.Clamp;
        mark.filterMode = FilterMode.Trilinear;
        return mark;
    }

    internal bool CanPose => owner && owner.HealthController?.IsAlive == true;

    internal static void Restore(IntPtr id)
    {
        if (Visible.TryGetValue(id, out var rig) && rig.CanPose && rig.owner._camera)
            rig.hands?.Restore();
    }

    internal static void BeforeRender(IntPtr id)
    {
        if (!Visible.TryGetValue(id, out var rig))
            return;
        if (!rig.CanPose || !rig.owner.FirstPersonPointOfView)
        {
            rig.ClearOcular();
            return;
        }
        // Only the local player camera drives the arms.
        if (rig.owner && rig.owner._camera && rig.owner._camera.isActiveAndEnabled)
        {
            rig.lastCull = Time.frameCount;
            if (rig.lastRender == Time.frameCount)
            {
                rig.UpdateOcular();
                return;
            }
            rig.lastRender = Time.frameCount;
            rig.Present();
        }
        rig.UpdateOcular();
    }

    internal void FinishFrame()
    {
        if (!CanPose)
            return;
        if (thirdView)
        {
            PresentThird();
            RemoteInfrared();
            return;
        }
        if (hands != null && optical && !variable)
            RefreshSmartDisplay();
        if (hands == null || lastCull >= Time.frameCount - 1 || lastRender == Time.frameCount)
            return;
        lastRender = Time.frameCount;
        Present();
        UpdateOcular();
    }

    bool drawingShaft;
    float hipWeight;
    Quaternion hipTurn = Quaternion.identity;

    void Present()
    {
        if (thirdView || hands == null || !root || !owner || !owner.FirstPersonPointOfView)
            return;
        var tr = root.transform;
        var camera = owner._camera;
        var eye = camera ? camera.transform : owner.CameraPosition;
        if (!eye)
            return;
        // During free look the view pivots independently of the hands.
        // Carry the last neutral eye origin and orientation with the player.
        var body = owner.HandsRotation;
        var headOnly =
            owner.IsLooking
            || owner.IsResettingLook
            || owner.MouseLookControl
            || owner.HeadRotation.sqrMagnitude > .0001f;
        if (!hasView || !headOnly)
        {
            cameraInHands = Quaternion.Inverse(body) * eye.rotation;
            viewOffset = Quaternion.Inverse(body) * (eye.position - owner.Position);
            hasView = true;
        }
        var facing = body * cameraInHands;
        var anchor = owner.Position + body * viewOffset;
        // Retain the native small procedural movements without replaying the donor reload.
        var spring = owner.ProceduralWeaponAnimation?.HandsContainer;
        if (spring != null && spring.WeaponRoot && lastPoseFrame != Time.frameCount)
        {
            lastPoseFrame = Time.frameCount;
            var sample =
                Quaternion.Inverse(facing) * (BeforeCollision(spring.WeaponRoot.position) - anchor);
            if (!follow || headOnly)
                restOffset = sample;
            restOffset = Vector3.Lerp(restOffset, sample, 1 - Mathf.Exp(-Time.deltaTime * 4));
            var offset = follow ? Vector3.ClampMagnitude(sample - restOffset, .035f) : Vector3.zero;
            sway = Vector3.Lerp(sway, offset, 1 - Mathf.Exp(-Time.deltaTime * 18));
        }
        // During re-aim blend straight from the final nock pose. Passing through
        // idle first would move the bow about 32 cm in just 85 ms.
        var start = returnFromNock ? nockEndPosition : modelPosition;
        ReadMovement();
        ReadEnvironment();
        var position = anchor + facing * (start + (sway + springShift) * Gameplay.SwayScale);
        aim = Mathf.MoveTowards(
            aim,
            Aiming && follow && !sprintLoop && !wall && freeHand < .01f ? 1f : 0f,
            Time.deltaTime / Gameplay.AimTime
        );
        TraceAim();
        var blend = Mathf.SmoothStep(0, 1, aim);
        var aligned = Quaternion.AngleAxis(-90f, Vector3.right);
        var baseRotation = returnFromNock ? nockEndRotation : modelRotation;
        var unscoped = Quaternion.Euler(springTurn * Gameplay.SwayScale) * baseRotation;
        // Match the visible shaft to BowShot's pre-spread axis. Carry applies
        // collision once, and the palms solve against this same frame below.
        bool drawing =
            drawingShaft && Loaded && !Aiming && !sprintLoop && freeHand <= 0 && !lowering;
        if (drawing)
        {
            var fc = owner.HandsController?.TryCast<EFT.Player.FirearmController>();
            var axis = fc != null ? fc.WeaponDirection : Vector3.zero;
            drawing = axis.sqrMagnitude > .01f;
            if (drawing)
            {
                if (collisionFrame == Time.frameCount)
                    axis = Quaternion.Inverse(wallDelta) * axis;
                var shaft = unscoped * (arrowModel.localRotation * Vector3.back);
                hipTurn = Quaternion.FromToRotation(shaft, Quaternion.Inverse(facing) * axis);
            }
        }
        // Ease out the last correction on release without tracking recoil.
        hipWeight = Mathf.MoveTowards(hipWeight, drawing ? 1f : 0f, Time.deltaTime / .085f);
        if (hipWeight > 0f)
            unscoped =
                Quaternion.Slerp(Quaternion.identity, hipTurn, Mathf.SmoothStep(0, 1, hipWeight))
                * unscoped;
        var turn = Quaternion.Slerp(unscoped, aligned, blend);
        // The idle grip is at 0.637 m. Maintain its capped eye relief through release and re-nocking.
        const float distance = .625f;
        if (aim >= 1f)
            returnFromNock = false;
        var aimed = anchor + facing * (Vector3.forward * distance - aligned * center);
        if (blend > 0f && !headOnly && camera)
            aimed =
                camera.ViewportToWorldPoint(new Vector3(.5f, .5f, distance))
                - facing * (aligned * center);
        Carry(tr, Vector3.Lerp(position, aimed, blend), facing, turn);
        if (variable && rx8Sight)
            ShowMarks(Aiming && aim > .9f && !owner.IsLooking);
        if (dotObject)
        {
            bool show = DotVisible();
            if (dotObject.activeSelf != show)
                dotObject.SetActive(show);
        }
        bool constrainRelease = !aimRelease && (lowering || follow || seated);
        hands.Apply(
            constrainRelease,
            releaseAttached && constrainRelease ? bones[49] : null,
            facing * Vector3.forward,
            blend,
            freeHand,
            seated ? seatWeight : 1
        );
        var nock = tr.TransformPoint(arrowPosition);
        if (handCarry > 0 && hands.NockPoint(out var grip))
            nock = Vector3.Lerp(nock, grip, handCarry);
        arrowModel.position = nock;
        if (socket)
            socket.SetPositionAndRotation(nock, arrowModel.rotation);
        if (irBeam)
            SyncInfrared();
    }

    readonly GameObject root;
    readonly Transform arrowModel;
    readonly MeshRenderer arrowRenderer;
    public bool Loaded;

    // Keep the native chamber for inventory and projectile accounting only.
    static readonly string[] ArrowKeys = { "arrow", "arrow3", "arrow4", "arrow5", "arrowmulti" };
    static Mesh[] shafts;

    static Mesh[] ReadShafts()
    {
        using var r = new BinaryReader(
            typeof(BowRig).Assembly.GetManifestResourceStream("ht_compound_shafts")
        );
        var result = new Mesh[ArrowKeys.Length];
        for (int n = 0; n < result.Length; n++)
        {
            int count = r.ReadInt32(),
                length = r.ReadInt32();
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var tangents = new Vector4[count];
            var uv = new Vector2[count];
            var indices = new int[length];
            float F() => r.ReadSingle();
            for (int i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(F(), F(), F());
                normals[i] = new Vector3(F(), F(), F());
                tangents[i] = new Vector4(F(), F(), F(), F());
                uv[i] = new Vector2(F(), F());
            }
            for (int i = 0; i < length; i++)
                indices[i] = r.ReadUInt16();
            result[n] = new Mesh
            {
                name = "ht_nocked_" + ArrowKeys[n],
                vertices = vertices,
                normals = normals,
                tangents = tangents,
                uv = uv,
                triangles = indices,
            };
        }
        return result;
    }

    internal bool SightInstalled { get; private set; }

    static string ItemFor(string material) =>
        material switch
        {
            "delta_Spec_BowLimb_013" => "419b00d446ab400c3ee1a6c5",
            "delta_Spec_DexBowLimb_023" => "3c596ef5f15622271f563270",
            "delta_Spec_EnhanceBowLimb_024" => "58f90722ae4ff788915094c1",
            "delta_Spec_BowGripStd_017" => "b502a79c7363e52a278ea097",
            "delta_Spec_BowStableGrip_025" => "3513f3ef9246e3bd8e59d888",
            "delta_Spec_BowSpeedGrip_026" => "01149d7d1f6a5b9da8e7855f",
            "delta_Spec_BowCam-String_014" => "9155b5c584907b1493998882",
            "delta_Spec_BowCam-String_014_B" => "9155b5c584907b1493998882",
            "delta_Spec_EnhanceBowString_028" => "d946989c03b153ccd123b9f1",
            "delta_SSpec_EnhanceBowString_028_B" => "d946989c03b153ccd123b9f1",
            "delta_Spec_ArrowRest_016" => "7211d7ec3fb4428987eeaccb",
            "delta_Spec_LockupArrowRest_021" => "7b81d542c7ae93c879e3d742",
            "delta_Spec_Rx8Riser_46" => "55d000d740977c79b7858f7c",
            "delta_Spec_BowRelease_015" => "a35c79a5a0da17299ac2b53a",
            "delta_Spec_CompetitionBowRelease_022" => "3333ab7f6e37ea3c44b783f6",
            "delta_Spec_Stabilizer_018" => "24a4c09f6631c6c03530a220",
            "delta_Spec_StabilizerHeavy_019" => "e940b43e179d548052c449e2",
            "delta_Spec_StabilizerSideHeavy_020" => "37fed1666c7f15f60f06ee01",
            "delta_Sco_1X_BowSmartRedDot_069" => "95879bac483f82b37d35c80b",
            "delta_Sco_2X-4X_BowSmartRedDot_71" => "da2665e24fe14ba0034338c0",
            "delta_Sco_2X-4X_rx8_078" => "7683c2d9aac854024e1f0b1f",
            "delta_Spec_RX8Mag_36" => "53e1102880c1ff94caf4d74e",
            "delta_FroS_CompositeBow_040" => "3fe4ff943ddfac94ea5a2448",
            "delta_Rec_Bow_CompositeBow_064" => "2e491a563edf99b672525063",
            "delta_Rec_Bow_CompositeBow_064_B" => "2e491a563edf99b672525063",
            "delta_Sco_1X_BowSmartRedDot_069_glass" => "95879bac483f82b37d35c80b",
            "delta_Sco_1X_BowSmartRedDot_069_glass_Stained" => "95879bac483f82b37d35c80b",
            "delta_M_DigitalDisplay_Inst" => "95879bac483f82b37d35c80b",
            "delta_Sco_2X-4X_BowSmartRedDot_71_glass" => "da2665e24fe14ba0034338c0",
            "delta_Sco_Re_Reddot_035_glass" => "7683c2d9aac854024e1f0b1f",
            "delta_Sco_2X-4X_rx8_078_Glass_Stained" => "7683c2d9aac854024e1f0b1f",
            _ => null,
        };

    readonly Dictionary<string, (Mesh mesh, Material material)> arrows = new();

    internal (Mesh mesh, Material material) ArrowAsset(string key) =>
        arrows.TryGetValue(key, out var asset) ? asset : default;

    MeshFilter shaftFilter;
    Mesh equipped;
    string selected;
    internal readonly BowGameplay Gameplay;
    public bool Aiming;
    float aim;
    bool releaseAttached,
        optical,
        variable;
    Vector3 center = new Vector3(-.018752273f, -.05095f, .11562f);

    public void SelectArrow(string key)
    {
        if (key == null || selected == key || !arrows.TryGetValue(key, out var choice))
            return;
        selected = key;
        shaftFilter.sharedMesh = choice.mesh;
        arrowRenderer.sharedMaterial = choice.material;
    }

    readonly Dictionary<int, MeshRenderer> chamberCopies = new();
    readonly List<int> released = new();
    readonly Transform weaponRoot;

    int lastScan = -1;
    int lastChildCount = -1;

    void HideChamberArrow()
    {
        // Pooled chamber objects may be reparented outside patron_in_weapon_000.
        released.Clear();
        foreach (var pair in chamberCopies)
        {
            var r = pair.Value;
            if (r && r.transform.IsChildOf(weaponRoot))
                r.forceRenderingOff = true;
            else
            {
                if (r)
                    r.forceRenderingOff = false;
                released.Add(pair.Key);
            }
        }
        foreach (var id in released)
            chamberCopies.Remove(id);
        int count = socket ? socket.childCount : 0;
        if (count == lastChildCount && Time.frameCount - lastScan < 6)
            return;
        lastChildCount = count;
        lastScan = Time.frameCount;
        foreach (var mf in weaponRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (
                !mf
                || mf.transform == arrowModel
                || !mf.sharedMesh
                || !mf.sharedMesh.name.StartsWith("hawks_delta_arrow_", StringComparison.Ordinal)
            )
                continue;
            var r = mf.GetComponent<MeshRenderer>();
            if (!r || r == arrowRenderer || r.forceRenderingOff)
                continue;
            chamberCopies[r.GetInstanceID()] = r;
            r.forceRenderingOff = true;
        }
    }

    readonly List<MeshRenderer> hidden = new();
    readonly Transform socket;
    readonly Vector3 socketHome;

    public Clip Find(string name) => motion.Clips[name];

    public BowRig(
        Transform weapon,
        bool local,
        EFT.Player player,
        EFT.InventoryLogic.Weapon gun,
        bool rangeEnabled
    )
    {
        RangeEnabled = rangeEnabled;
        owner = player;
        weaponRoot = weapon;
        first ??= new Model("1P");
        third ??= new Model("3P");
        thirdView = !local;
        var model = motion = local ? first : third;
        Mesh shaft = null;
        Material finish = null;
        var mats = new Dictionary<string, Material>();
        Gameplay = new BowGameplay(gun);
        var installed = new HashSet<string> { gun.TemplateId };
        if (gun.GetCurrentMagazine()?.TemplateId == "53e1102880c1ff94caf4d74e")
            installed.Add("53e1102880c1ff94caf4d74e");
        foreach (var slot in gun.Slots)
            if (slot.ContainedItem != null)
                installed.Add(slot.ContainedItem.TemplateId);
        foreach (var node in weapon.GetComponentsInChildren<Transform>(true))
        {
            if (node.name == "patron_in_weapon_000")
                socket = node;
            if (node.name == "ht_cables_LOD0")
            {
                var surfaces = node.GetComponent<MeshRenderer>().sharedMaterials;
                shafts ??= ReadShafts();
                for (int i = 0; i < ArrowKeys.Length; i++)
                    arrows[ArrowKeys[i]] = (shafts[i], surfaces[i]);
                shaft = shafts[0];
                finish = surfaces[0];
                continue;
            }
            var mf = node.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh)
                continue;
            var name = mf.sharedMesh.name;
            bool rxMesh = node.name.StartsWith("ht_bow_mag6_LOD", StringComparison.Ordinal);
            if (
                !rxMesh
                && !name.StartsWith("hawks_delta_bow_")
                && !name.StartsWith("hawks_delta_limbs_")
            )
                continue;
            var renderer = node.GetComponent<MeshRenderer>();
            if (!renderer)
                continue;
            foreach (var material in renderer.sharedMaterials)
                if (material)
                {
                    var key = material.name.Replace(" (Instance)", "");
                    if (
                        key == "scope_all_walther_mrs_LOD0_glass"
                        && installed.Contains("7683c2d9aac854024e1f0b1f")
                    )
                    {
                        mats["delta_Sco_Re_Reddot_035_glass"] = BowGlass.Layer(material);
                        mats["delta_Sco_2X-4X_rx8_078_Glass_Stained"] = material;
                    }
                    else if (installed.Contains(ItemFor(key)))
                        mats[key] = material;
                }
            if (rxMesh)
                continue;
            if (!renderer.forceRenderingOff)
                hidden.Add(renderer);
        }
        if (socket)
        {
            socketHome = socket.localPosition;
            socketRotation = socket.localRotation;
        }
        if (!shaft || !finish || hidden.Count == 0)
            throw new InvalidDataException("Incomplete bow assets");
        SightInstalled = (
            installed.Contains(ItemFor("delta_FroS_CompositeBow_040"))
            || mats.ContainsKey("delta_FroS_CompositeBow_040")
        );
        center = new Vector3(-0.0187522730f, -0.0509500191f, 0.1156200119f);
        if (
            installed.Contains("95879bac483f82b37d35c80b")
            || mats.ContainsKey("delta_Sco_1X_BowSmartRedDot_069")
        )
        {
            optical = true;
            center = new Vector3(-0.0187522730f, -0.0509500191f, 0.1156200119f);
        }
        if (
            (
                installed.Contains(ItemFor("delta_Sco_2X-4X_BowSmartRedDot_71"))
                || mats.ContainsKey("delta_Sco_2X-4X_BowSmartRedDot_71")
            )
        )
        {
            optical = variable = true;
            center = new Vector3(-0.0101802590f, -0.0049792470f, 0.1156229219f);
        }
        if (
            (
                installed.Contains(ItemFor("delta_Sco_2X-4X_rx8_078"))
                || mats.ContainsKey("delta_Sco_2X-4X_rx8_078")
            )
        )
        {
            rx8Sight = optical = variable = true;
            center = new Vector3(-0.0130705550f, -0.0509500191f, 0.1156200119f);
        }
        SightInstalled |= optical;
        releaseAttached =
            mats.ContainsKey("delta_Spec_BowRelease_015")
            || mats.ContainsKey("delta_Spec_CompetitionBowRelease_022");
        var materials = new Material[model.Names.Length];
        equipped = Object.Instantiate(model.Mesh);
        for (int i = 0; i < materials.Length; i++)
        {
            var name = model.Names[i];
            if (mats.TryGetValue(name, out var material))
                materials[i] = material;
            else
            {
                equipped.SetTriangles(Array.Empty<int>(), i, false);
                materials[i] = finish;
            }
        }
        hasRX = mats.ContainsKey("delta_Spec_RX8Mag_36");
        root = new GameObject("Hawks compound bow rig");
        try
        {
            root.layer = hidden[0].gameObject.layer;
            root.transform.SetParent(weapon, false);
            root.transform.localPosition = new Vector3(.0036f, -.557732f, .0371f);
            hands = new BowHands(player, root.transform, thirdView);
            if (!shaft || !finish)
                throw new InvalidDataException("Compound bow arrow asset missing");
            // The carrier is a resource reference, never a second visible arrow.

            var visible = new GameObject("ht_compound_nocked_arrow");
            visible.layer = root.layer;
            arrowModel = visible.transform;
            arrowModel.SetParent(root.transform, false);
            shaftFilter = visible.AddComponent<MeshFilter>();
            arrowRenderer = visible.AddComponent<MeshRenderer>();
            arrowRenderer.sharedMaterial = finish;
            arrowRenderer.enabled = false;
            bones = new Transform[model.Count];
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = new GameObject("Bow joint " + i).transform;
                bones[i].SetParent(root.transform, false);
            }
            var skin = root.AddComponent<SkinnedMeshRenderer>();
            rxBone = new GameObject("ht_rx8_carrier").transform;
            rxBone.SetParent(root.transform, false);
            rxRelease = new GameObject("ht_rx8_string_release").transform;
            rxTrigger = new GameObject("ht_rx8_trigger").transform;
            rxPull = new GameObject("ht_rx8_pull_handle").transform;
            rxPull.SetParent(root.transform, false);
            rxRelease.SetParent(rxPull, false);
            rxTrigger.SetParent(rxPull, false);
            var skinBones = new Transform[bones.Length + 4];
            skinBones[bones.Length + 3] = rxPull;
            skinBones[bones.Length + 1] = rxRelease;
            skinBones[bones.Length + 2] = rxTrigger;
            Array.Copy(bones, skinBones, bones.Length);
            skinBones[bones.Length] = rxBone;
            skin.bones = skinBones;
            skin.rootBone = root.transform;
            skin.sharedMesh = equipped;
            if (local && variable && rx8Sight)
                CreateMarks();
            if (local && variable && !rx8Sight)
                AttachOcular(weapon);
            if (local && optical && !variable)
                PrepareScreen(materials);
            skin.sharedMaterials = materials;
            skin.updateWhenOffscreen = true;
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one * 3);
            if (local && optical && !variable)
                RefreshSmartDisplay();
            if (hands != null)
                Pose(Find("GetWeaponInitial"), 0, false, "GetWeaponInitial");
            else
                Pose(Find("FullBowOn"), 0, false);
            foreach (var r in hidden)
                r.forceRenderingOff = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        ClearOcular();
        if (root)
            root.SetActive(false);
        ReleaseCopies();
        DisposeMarks();
        DisposeDisplay();

        if (CanPose)
            hands?.Restore();
        if (presentation)
        {
            Visible.Remove(presentation.Pointer);
            Object.Destroy(presentation);
        }
        hands = null;

        if (equipped)
            Object.Destroy(equipped);
        foreach (var r in chamberCopies.Values)
            if (r)
                r.forceRenderingOff = false;
        chamberCopies.Clear();
        foreach (var r in hidden)
            if (r)
                r.forceRenderingOff = false;
        if (socket)
        {
            socket.localPosition = socketHome;
            socket.localRotation = socketRotation;
        }
        if (root)
            Object.Destroy(root);
    }

    public void Pose(Clip clip, float time, bool draw, string action = "Idle", float handTime = -1f)
    {
        int stride = bones.Length * 10 + 3;
        float tick = Math.Clamp(time * 60, 0, clip.Frames - 1);
        int a = (int)tick,
            b = Math.Min(a + 1, clip.Frames - 1);
        float t = tick - a;
        var v = clip.Data;
        a *= stride;
        b *= stride;
        Vector3 V(int n) => new(v[n], v[n + 1], v[n + 2]);
        Quaternion Q(int n) => new(v[n], v[n + 1], v[n + 2], v[n + 3]);
        var arrow = Vector3.Lerp(V(a), V(b), t);
        float pull = Math.Clamp(arrow.y - .167f, 0, .3695f);
        lowering = action == "LowerHands";
        float motionTime = handTime < 0f ? time : handTime;
        string take = hasRX && RxTracks.Poses.ContainsKey("RX8" + action) ? "RX8" + action : action;
        SampleHands(take, motionTime);
        HideNativeMags(action == "RX8Swap");
        PositionMagazine(take, motionTime);
        if (hands != null)
        {
            aimRelease =
                action == "AimFire30" || action == "AimFire60" || action == "AimFullBowFire";
            follow = action == "Idle" || action == "FullBowOn" || (!thirdView && aimRelease);
            if (wasNocking && follow && Aiming)
            {
                nockEndPosition = modelPosition;
                nockEndRotation = modelRotation;
                returnFromNock = true;
            }
            if (!follow || !Aiming)
                returnFromNock = false;
            wasNocking = action.EndsWith("ChangeClip");
            modelPosition = hands.Shift;
            modelRotation = hands.Turn;
        }
        else
        {
            modelPosition = new Vector3(.0036f, -.557732f - (draw ? pull * .65f : 0), .0371f);
            modelRotation = Quaternion.identity;
        }
        drawingShaft = !thirdView && draw && action == "FullBowOn";
        arrowPosition = arrow;
        bool nocking = action.EndsWith("ChangeClip");
        // The imported shaft runs along -Z, while the bow shoots along -Y.
        arrowModel.localPosition = arrow;
        arrowModel.localRotation =
            (hands?.ArrowRotation ?? Quaternion.identity)
            * Quaternion.AngleAxis(-90f, Vector3.right);
        float phase = tick / Mathf.Max(1, clip.Frames - 1);
        handCarry = nocking ? 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.19f, .39f, phase)) : 0;
        bool show =
            Loaded && selected != null && !action.Contains("Fire") && (!nocking || tick >= 3f);
        arrowRenderer.enabled = show;
        if (!Loaded && selected != null)
        {
            shaftFilter.sharedMesh = null;
            selected = null;
        }
        HideChamberArrow();
        if (hands == null)
        {
            root.transform.localPosition = modelPosition;
            root.transform.localRotation = modelRotation;
            if (socket)
                socket.localPosition = modelPosition + modelRotation * arrowPosition;
        }
        if (!thirdView && hands != null)
        {
            var camera = owner._camera;
            if (!camera && variable && !rx8Sight)
                camera = ViewCamera;
            if (camera && camera.isActiveAndEnabled)
            {
                if (!presentation || presentation.gameObject != camera.gameObject)
                {
                    if (presentation)
                    {
                        Visible.Remove(presentation.Pointer);
                        Object.Destroy(presentation);
                    }
                    presentation = camera.gameObject.AddComponent<BowPresentation>();
                    Visible[presentation.Pointer] = this;
                }
            }
        }
        a += 3;
        b += 3;
        for (int i = 0; i < bones.Length; i++, a += 10, b += 10)
        {
            var joint = bones[i];
            joint.localPosition = Vector3.Lerp(V(a), V(b), t);
            joint.localRotation = Quaternion.Slerp(Q(a + 3), Q(b + 3), t);
            joint.localScale = Vector3.Lerp(V(a + 7), V(b + 7), t);
        }
    }
}
