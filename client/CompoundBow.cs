using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using FC = EFT.Player.FirearmController;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

public sealed class BowDriver(IntPtr ptr) : MonoBehaviour(ptr)
{
    void LateUpdate() => CompoundBow.Tick(Pointer);

    void OnDisable() => CompoundBow.StopDrawing(Pointer);
}

internal static partial class CompoundBow
{
    static bool Strung(Weapon gun)
    {
        bool limbs = false,
            cord = false;
        foreach (var slot in gun.Slots)
        {
            var item = slot.ContainedItem;
            if (item == null)
                continue;
            if (slot.ID == "mod_mount_000")
                cord =
                    item.TemplateId.ToString()
                        is "9155b5c584907b1493998882"
                            or "d946989c03b153ccd123b9f1";
            if (slot.ID == "mod_barrel")
                limbs =
                    item.TemplateId.ToString()
                        is "419b00d446ab400c3ee1a6c5"
                            or "3c596ef5f15622271f563270"
                            or "58f90722ae4ff788915094c1";
        }
        return limbs && cord;
    }

    internal static string ArrowKey(string template) =>
        template switch
        {
            "553d91e681e6ea9fee9bb4af" => "arrow",
            "6e4928d8e4406f2a1e081947" => "arrow3",
            "1f21e532c97b7fa736c5c7d3" => "arrow4",
            "13ba8dd6c4b1e4e866713631" => "arrow5",
            "71ef30ecc34ce2fd73c6c573" => "arrowmulti",
            _ => null,
        };

    internal static float Length(string template) =>
        template switch
        {
            "553d91e681e6ea9fee9bb4af" => 0.8572091f,
            "6e4928d8e4406f2a1e081947" => 0.8633157f,
            "1f21e532c97b7fa736c5c7d3" => 0.8603547f,
            "13ba8dd6c4b1e4e866713631" => 0.8595083f,
            "71ef30ecc34ce2fd73c6c573" => 0.8559033f,
            _ => 0f,
        };

    const string Bow = "2e491a563edf99b672525063";
    static readonly Dictionary<IntPtr, State> controllers = new(),
        drivers = new(),
        weapons = new();
    static BepInEx.Logging.ManualLogSource log;

    public static void Load(BepInEx.Logging.ManualLogSource logger)
    {
        log = logger;
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<BowMenuArms>();
        EnableArrowEffects();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<BowDriver>();
        Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<BowPresentation>();
        ModulePatch[] patches =
        [
            new SwapStart(),
            new MenuBow(),
            new MenuPosture(),
            new DrawCue(),
            new NativeObstacles(),
            new BowInteract(),
            new BowLoot(),
            new BowPickup(),
            new BowDepth(),
            new BowReloadMode(),
            new BowAIReport(),
            new BowAIEvent(),
            new BowSpawn(),
            new BowEnd(),
            new BowPress(),
            new BowReload(),
            new BowMultiReload(),
            new BowInspect(),
            new BowInventory(),
            new BowDrop(),
            new BowShot(),
            new ArrowFlight(),
            new BowZoom(),
        ];
        var active = new List<ModulePatch>();
        try
        {
            foreach (var p in patches)
            {
                p.Enable();
                active.Add(p);
            }
            log.LogInfo("Compound bow input, pose and shot hooks enabled");
        }
        catch (Exception e)
        {
            foreach (var p in active)
                p.Disable();
            log.LogError(e);
        }
    }

    sealed partial class State
    {
        public FC Controller;
        public IntPtr Weapon;
        public BowDriver Driver;
        public BowRig Rig;
        public bool RangeOn = true;
        public int ToggleFrame = -1;
        public bool Drawing,
            ResetTrigger,
            Pending,
            Third,
            Prone;
        public float Started,
            Released,
            Power;
        public Transform Parent;
        public int Attempts;
        float drawDurationFactor = 1f,
            nockDurationFactor = 1f;

        void ReadTiming(Weapon weapon)
        {
            drawDurationFactor = nockDurationFactor = 1f;
            foreach (var slot in weapon.Slots)
            {
                var part = slot.ContainedItem;
                if (part == null)
                    continue;
                // Delta PartsFunctionDataTable 700002 and 730002.
                if (part.TemplateId == "d946989c03b153ccd123b9f1")
                    drawDurationFactor = .85f;
                if (part.TemplateId == "7b81d542c7ae93c879e3d742")
                    nockDurationFactor = .8f;
            }
        }

        int modHash;
        IntPtr magazine;
        float nextCheck;

        public void Bind()
        {
            if (!Parent || Rig != null || Attempts >= 10)
                return;
            Attempts++;
            Transform weapon = null;
            foreach (var t in Parent.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "weapon" || !t.Find("ht_compound_LOD0"))
                    continue;
                bool simple = false;
                for (var up = t.parent; up; up = up.parent)
                    if (up.name.Contains("_simple."))
                    {
                        simple = true;
                        break;
                    }
                if (!weapon)
                    weapon = t;
                if (simple == Third && t.gameObject.activeInHierarchy)
                {
                    weapon = t;
                    break;
                }
            }
            if (!weapon)
            {
                if (Attempts == 10)
                    log.LogWarning("No full bow mesh found");
                return;
            }
            try
            {
                Rig = new BowRig(
                    weapon,
                    !Third,
                    Controller._player,
                    Controller.Weapon,
                    RangeOn && !Controller._isInventoryOpened && !stowing
                );
                ReadTiming(Controller.Weapon);
                modHash = Controller.Weapon.GetModsHashSumWithoutMag();
                magazine = Controller.Weapon.GetCurrentMagazine()?.Pointer ?? IntPtr.Zero;
                if (Action == "GetWeaponInitial")
                    ActionTime = Time.time;
                Rig.Loaded = Loaded;
                log.LogInfo(
                    $"Compound bow rig bound, local player palms={Controller._player.IsYourPlayer}"
                );
            }
            catch (Exception e)
            {
                if (Attempts == 10)
                    log.LogError(e);
            }
        }

        public string Action = "GetWeaponInitial";
        public float ActionTime = Time.time;
        int aimedReleaseFrame = -10;
        bool longRelease;

        public void Play(string name)
        {
            if (
                name == "AimChangeClip"
                && (
                    Action == "AimFullBowFire"
                    || Action == "AimFire60"
                    || (Action == "Idle" && Time.frameCount - aimedReleaseFrame <= 2 && longRelease)
                )
            )
                name = "AimFullChangeClip";
            if (Controller._player.IsYourPlayer)
                SendAction(Controller._player, name, 0);
            aimedReleaseFrame = -10;
            if (Controller._player.IsYourPlayer)
                log.LogInfo("Bow action ht_compound_" + (Third ? "3P_" : "1P_") + name);

            if (name.EndsWith("ChangeClip"))
                nockPlayed = false;
            Action = name;
            ActionTime = Time.time;
        }

        internal bool stowing;
        bool autoNock;
        float nockDeadline;

        void TryAutoNock()
        {
            if (!autoNock)
                return;
            if (BowSettings.DisableAutoReload)
            {
                autoNock = false;
                return;
            }
            var player = Controller._player;
            if (
                stowing
                || !player
                || !player.IsYourPlayer
                || player.HandsController?.Pointer != Controller.Pointer
                || Controller._isInventoryOpened
                || !Application.isFocused
                || Time.time > nockDeadline
                || player.HealthController?.IsAlive == false
                || Controller.IsInReloadOperation()
            )
            {
                autoNock = false;
                return;
            }
            if (Action != "Idle" || Drawing || Pending || ResetTrigger)
                return;
            var gun = Controller.Weapon;
            if (gun == null || gun.Pointer != Weapon || !Strung(gun) || Loaded)
            {
                autoNock = false;
                return;
            }
            // The existing RX8 feeder owns transfers from a non-empty magazine.
            // An expended chamber can still need a native barrel reload.
            var mag = gun.GetCurrentMagazine();
            if (mag != null)
            {
                autoNock = false;
                return;
            }
            if (!Controller.CanStartReload(true))
                return;
            var owner = player.GetComponent<PlayerOwner>();
            var input = owner
                ? owner.HandsInputTranslator?.TryCast<FirearmHandsInputTranslator>()
                : null;
            if (input == null || input._player?.Pointer != player.Pointer)
                return;
            // Consume before dispatch: Reload may synchronously enter StartNock.
            autoNock = false;
            input.Reload();
        }

        string afterRelax;

        public void QueueAction(string next)
        {
            if (stowing)
                return;
            Cancel();
            if (Action == "CancelFullBow")
                afterRelax = next;
            else
                Play(next);
        }

        float stowStart,
            stowDuration,
            relaxDuration,
            relaxFrom;

        float RelaxTime(float power)
        {
            if (Rig == null)
                return 0;
            var clip = Rig.Find("CancelFullBow");
            int stride = clip.Data.Length / clip.Frames;
            float y = Mathf.Lerp(.167f, .5365f, power);
            for (int i = 1; i < clip.Frames; i++)
            {
                float a = clip.Data[(i - 1) * stride + 1],
                    b = clip.Data[i * stride + 1];
                if (a >= y && b <= y)
                    return (i - 1 + Mathf.InverseLerp(a, b, y)) / 60f;
            }
            return clip.Duration;
        }

        public void Stow(ref float speed)
        {
            if (stowing)
                return;
            Cancel();
            if (Rig == null)
                return;
            afterRelax = null;
            stowing = true;
            stowStart = Time.time;
            // Match the native IDLE TO OUT event at the current equipment speed.
            const float clipSeconds = 25f / 30f,
                weapOut = .956636667f;
            float baseTime = clipSeconds * weapOut;
            stowDuration = baseTime / Mathf.Max(.01f, speed);
            if (Action == "CancelFullBow")
            {
                relaxFrom = Mathf.Clamp(Time.time - ActionTime, 0, Rig.Find(Action).Duration);
                relaxDuration = Rig.Find(Action).Duration - relaxFrom;
            }
            speed = baseTime / (stowDuration + relaxDuration);
            stowDuration += relaxDuration;
            log.LogInfo($"Bow lower hands {stowDuration:F3}s including relax {relaxDuration:F3}s");
        }

        public void Cancel()
        {
            autoNock = false;
            StopChargeAudio();
            if (Drawing)
            {
                var current = PoseCharge();
                Play("CancelFullBow");
                ActionTime -= RelaxTime(current);
            }
            else if (Pending)
            {
                Play("CancelFullBow");
                ActionTime -= RelaxTime(Power);
            }
            bool cancelled = Drawing || Pending;
            Drawing = false;
            Pending = false;
            Power = 0;
            if (cancelled && Controller && Controller._player && Controller._player.IsYourPlayer)
            {
                if (Rig != null)
                    Rig.Aiming = false;
                if (Controller.IsAiming)
                    Controller.SetAim(false);
            }
        }

        public bool Loaded =>
            Controller.Weapon?.Chambers[0].ContainedItem?.TryCast<Ammo>() is Ammo a
            && ArrowKey(a.TemplateId) != null
            && !a.IsUsed;
        float nextRxDraw;
        bool Releasing => magazine != IntPtr.Zero && Action.Contains("Fire");
        float FullTime => .56f * drawDurationFactor;

        public float Charge() => Math.Clamp((Time.time - Started) / FullTime, 0f, 1f);

        float PoseCharge()
        {
            float elapsed = Math.Max(0, Time.time - Started) * (34f / 60f) / FullTime;
            if (Rig == null)
                return Math.Clamp(elapsed / (34f / 60), 0, 1);
            var clip = Rig.Find("FullBowOn");
            var f = Math.Min(elapsed * 60, Math.Min(34, clip.Frames - 1));
            int i = (int)f,
                stride = clip.Data.Length / clip.Frames;
            float y = Mathf.Lerp(
                clip.Data[i * stride + 1],
                clip.Data[Math.Min(i + 1, clip.Frames - 1) * stride + 1],
                f - i
            );
            return Math.Clamp(
                (y - clip.Data[1]) / (clip.Data[34 * stride + 1] - clip.Data[1]),
                0,
                1
            );
        }

        bool waitForRelease;

        internal void CancelWithShoulder()
        {
            if (!Drawing)
                return;
            waitForRelease = true;
            Cancel();
        }

        public bool Press(ref bool pressed)
        {
            if (waitForRelease)
            {
                if (!pressed)
                    waitForRelease = false;
                return !pressed;
            }
            if (
                pressed
                && magazine != IntPtr.Zero
                && (Releasing || Time.time < nextRxDraw || Pending || Action == "GetWeaponInitial")
            )
                return false;
            if (ResetTrigger && !pressed)
            {
                ResetTrigger = false;
                return true;
            }
            if (Swapping || (rxDraw != IntPtr.Zero && Controller.IsInSpawnOperation()))
                return !pressed;
            if (stowing || (pressed && (afterRelax != null || Action.EndsWith("ChangeClip"))))
                return !pressed;
            if (Controller._isInventoryOpened || !Loaded)
            {
                if (Drawing || Pending || Controller._isInventoryOpened)
                    Cancel();
                return !pressed;
            }
            if (pressed)
            {
                if (!Drawing && !Pending)
                {
                    Drawing = true;
                    Play("FullBowOn");
                    Started = ActionTime;
                    StartChargeAudio();
                }
                return false;
            }
            if (!Drawing)
                return true;
            StopChargeAudio();
            Power = Charge();
            Drawing = false;
            float now = Time.time;
            if (Power < .01f)
            {
                SendAction(Controller._player, "CancelFullBow", 0);
                Rig?.Pose(Rig.Find("FullBowOn"), 0, false);
                Play("Idle");
                return false;
            }
            Pending = true;
            Released = now;
            ResetTrigger = true;
            pressed = true;
            return true;
        }

        public void Frame()
        {
            if (ResetTrigger)
            {
                Controller.SetTriggerPressed(false);
                ResetTrigger = false;
            }
            if (
                Drawing
                && !IsReplica(Controller._player)
                && (!Loaded || Controller._isInventoryOpened || !Application.isFocused)
            )
                Cancel();
            if (Pending && Time.time - Released > 1f)
                Cancel();
            bool useThird =
                !Controller._player.IsYourPlayer || !Controller._player.FirstPersonPointOfView;
            if (Third != useThird)
            {
                Rig?.Dispose();
                Rig = null;
                Attempts = 0;
                Third = useThird;
            }
            DrawAudio();
            if (FinishDraw())
                return;
            if (AdvanceRemoval())
                return;
            if (AdvanceInsertion())
                return;
            FinishRX8Shot();
            if (!stowing && !Swapping && Rig != null && Time.time >= nextCheck)
            {
                nextCheck = Time.time + .125f;
                var gunNow = Controller.Weapon;
                if (
                    modHash != gunNow.GetModsHashSumWithoutMag()
                    || magazine != (gunNow.GetCurrentMagazine()?.Pointer ?? IntPtr.Zero)
                )
                {
                    Rig.Dispose();
                    Rig = null;
                    Attempts = 0;
                    if (!Strung(gunNow))
                        Cancel();
                }
            }
            if (Rig == null)
                Bind();
            if (AdvanceSwap() || Rig == null)
                return;
            if (
                rxDraw == IntPtr.Zero
                && Controller._player.IsYourPlayer
                && !Controller.IsInSpawnOperation()
                && !Controller.IsInReloadOperation()
                && !Swapping
                && !stowing
                && !Loaded
                && !Pending
                && Action == "Idle"
                && !Controller._isInventoryOpened
                && magazine != IntPtr.Zero
                && Strung(Controller.Weapon)
            )
            {
                var gun = Controller.Weapon;
                var mag = gun.GetCurrentMagazine();
                var slot = gun.Chambers[0];
                if (
                    mag != null
                    && mag.TemplateId == "53e1102880c1ff94caf4d74e"
                    && mag.Count > 0
                    && slot.ContainedItem == null
                    && mag.IsAmmoCompatible(gun.Chambers)
                )
                {
                    var moved = mag.Cartridges.PopTo(
                        Controller._player.InventoryController,
                        slot.CreateItemAddress()
                    );
                    if (moved.Succeeded)
                        Rig.Loaded = Loaded;
                }
            }
            if (autoNock)
            {
                try
                {
                    TryAutoNock();
                }
                catch (Exception ex)
                {
                    autoNock = false;
                    log.LogWarning("Bow automatic reload: " + ex);
                }
            }
            Rig.Loaded = Loaded || (Drawing && IsReplica(Controller._player));
            if (Loaded)
                Rig.SelectArrow(ArrowKey(Controller.Weapon.Chambers[0].ContainedItem.TemplateId));
            Rig.RangeEnabled = RangeOn && !Controller._isInventoryOpened && !stowing;
            Rig.Aiming =
                Rig.SightInstalled
                && Controller.IsAiming
                && !stowing
                && !Controller._isInventoryOpened;
            if (stowing)
            {
                float phase = Time.time - stowStart;
                if (phase < relaxDuration)
                {
                    var cancel = Rig.Find("CancelFullBow");
                    Rig.Pose(
                        cancel,
                        Mathf.Lerp(relaxFrom, cancel.Duration, phase / relaxDuration),
                        true,
                        "CancelFullBow"
                    );
                }
                else
                {
                    float t = Mathf.InverseLerp(relaxDuration, stowDuration, phase);
                    // Preserve both grips and the undrawn string throughout the descent.
                    Rig.Pose(Rig.Find("FullBowOn"), 0, false, "LowerHands", t * (25f / 30f));
                }
                return;
            }
            if (replicaDuration > 0 && Time.time - replicaAt < replicaDuration)
            {
                Rig.Pose(
                    Rig.Find("FullBowOn"),
                    0,
                    false,
                    "RX8Swap",
                    Time.time - replicaAt + replicaOffset
                );
                return;
            }
            if (Action == "Idle")
            {
                Rig.Pose(Rig.Find("FullBowOn"), 0, false);
                return;
            }
            float elapsed = (Pending ? Released : Time.time) - ActionTime;
            if (Action == "FullBowOn")
                elapsed = Math.Min(elapsed * (34f / 60f) / FullTime, 34f / 60f);
            if (Action.EndsWith("ChangeClip"))
                elapsed /= nockDurationFactor;
            var clip = Rig.Find(Action);
            float rxDuration = Releasing ? BowRig.RxTracks.Length(Action) : 0f;
            bool nocking = Action.EndsWith("ChangeClip");
            // One source clock. Native chamber events may arrive between frames.
            if (
                nocking
                && elapsed > .12f
                && !Loaded
                && !IsReplica(Controller._player)
                && Controller.CurrentOperation?.TryCast<FC.ReloadSingleBarrelOperation>() == null
                && Controller.CurrentOperation?.TryCast<FC.ReloadMultiBarrelOperation>() == null
            )
            {
                Play("Idle");
                Rig.Pose(Rig.Find("FullBowOn"), 0, false);
                return;
            }
            if (nocking && !nockPlayed && localBow == this && elapsed >= clip.Duration * .39f)
                nockPlayed = PlayCue("Replace_Nock");
            if (nocking && Action == "ChangeClip")
            {
                // Keep the bow, arrow and right arm on the same take.
                var side = Rig.Find("AimChangeClip");
                Rig.Pose(side, elapsed * side.Duration / clip.Duration, false, Action, elapsed);
            }
            else
            {
                bool move =
                    Drawing || Pending || Action == "CancelFullBow" || Action.Contains("Fire");
                if (rxDuration > 0)
                    Rig.Pose(clip, elapsed * clip.Duration / rxDuration, move, Action, elapsed);
                else
                    Rig.Pose(clip, elapsed, move, Action);
            }
            if (Drawing || Pending || elapsed < (rxDuration > 0 ? rxDuration : clip.Duration))
                return;

            if (afterRelax != null && Action == "CancelFullBow")
            {
                Play(afterRelax);
                afterRelax = null;
                return;
            }
            { // Both bodies use the same source timeline.
                // Keep the final release sample until the next frame dispatches the
                // native reload or RX8 feeder. Do not insert a one-frame ADS pose.
                if ((Action == "AimFullBowFire" || Action == "AimFire30" || Action == "AimFire60"))
                {
                    aimedReleaseFrame = Time.frameCount;
                    longRelease = Action != "AimFire30";
                }
                else if (!nocking)
                    Rig.Pose(Rig.Find("FullBowOn"), 0, false);
                Action = "Idle";
            }
        }

        public void Fired()
        {
            Drawing = false;
            Pending = false;
            bool fed = magazine != IntPtr.Zero;
            autoNock =
                !BowSettings.DisableAutoReload
                && !fed
                && !stowing
                && Controller._player.IsYourPlayer;
            shotOperation = fed
                ? (Controller.CurrentOperation?.Pointer ?? IntPtr.Zero)
                : IntPtr.Zero;
            shotEnd = 0;
            nockDeadline = Time.time + 3f;
            var aim = Controller.IsAiming ? "Aim" : "";
            Play(
                aim
                    + (
                        Power < .45f ? "Fire30"
                        : Power < .95f ? "Fire60"
                        : "FullBowFire"
                    )
            );
            if (fed)
                nextRxDraw = shotEnd = Time.time + BowRig.RxTracks.Length(Action);
        }
    }

    internal static void Tick(IntPtr id)
    {
        if (!drivers.TryGetValue(id, out var s))
            return;
        try
        {
            if (
                !s.Controller
                || !s.Controller._player
                || s.Controller._player.HealthController?.IsAlive == false
            )
            {
                Clear(s.Controller);
                return;
            }
            s.Frame();
            if (drivers.TryGetValue(id, out var active) && active == s)
                s.Rig?.FinishFrame();
        }
        catch (Exception e)
        {
            log.LogError(e);
            Clear(s.Controller);
        }
    }

    internal static void StopDrawing(IntPtr id)
    {
        if (!drivers.TryGetValue(id, out var s))
            return;
        if (
            !s.Controller
            || !s.Controller._player
            || s.Controller._player.HealthController?.IsAlive == false
        )
        {
            Clear(s.Controller);
            return;
        }
        s.Cancel();
        s.Rig?.Dispose();
        s.Rig = null;
        s.Attempts = 0;
        if (s.stowing)
            Clear(s.Controller);
    }

    static void Clear(FC c)
    {
        if (!controllers.Remove(c.Pointer, out var s))
            return;
        if (localBow == s)
            localBow = null;
        drivers.Remove(s.Driver.Pointer);
        if (weapons.TryGetValue(s.Weapon, out var bound) && bound == s)
            weapons.Remove(s.Weapon);
        s.ClearAudio();
        s.Rig?.Dispose();
        if (s.Driver)
            Object.Destroy(s.Driver);
    }

    sealed class BowSpawn : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(FC.SpawnOperation),
                "Start",
                new[] { typeof(Il2CppSystem.Action) }
            );

        [PatchPostfix]
        static void Postfix(FC.SpawnOperation __instance)
        {
            var gun = __instance.Weapon;
            if (gun == null || gun.TemplateId != Bow)
                return;
            var c = __instance.Controller;
            BindController(c, __instance);
        }
    }

    static void BindController(FC c, FC.SpawnOperation op)
    {
        var gun = c.Weapon;
        if (c._player.IsYourPlayer && localBow != null)
            Clear(localBow.Controller);
        Clear(c);
        var parent = c._weaponPrefab ? c._weaponPrefab.transform : c.WeaponRoot;
        if (!parent)
            return;
        var state = new State
        {
            Parent = parent,
            Controller = c,
            Weapon = gun.Pointer,
            Third = !c._player.IsYourPlayer || !c._player.FirstPersonPointOfView,
        };
        state.Driver = parent.gameObject.AddComponent<BowDriver>();
        controllers[c.Pointer] = drivers[state.Driver.Pointer] = weapons[gun.Pointer] = state;
        if (c._player.IsYourPlayer)
            localBow = state;
        if (op != null)
            state.WatchDraw(op);
        else
            state.Action = "Idle";
        state.Bind();
    }

    sealed class BowEnd : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(FC), nameof(FC.OnDestroy));

        [PatchPrefix]
        static void Prefix(FC __instance) => Clear(__instance);
    }

    sealed class BowZoom : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(FirearmHandsInputTranslator), "TranslateCommand");

        [PatchPrefix]
        static bool Prefix(
            FirearmHandsInputTranslator __instance,
            EFT.InputSystem.ECommand __0,
            ref EFT.InputSystem.InputNode.ETranslateResult __result
        )
        {
            if (
                __instance._controller == null
                || !controllers.TryGetValue(__instance._controller.Pointer, out var state)
                || state.Controller.Weapon?.TemplateId != Bow
            )
                return true;
            // OnlyBarrel treats a second reload as an ejection, even for a live arrow.
            // Keep explicit inventory changes, empty chambers and RX8 swaps native.
            if (
                (
                    __0
                    is EFT.InputSystem.ECommand.ReloadWeapon
                        or EFT.InputSystem.ECommand.QuickReloadWeapon
                )
                && state.Loaded
                && state.Controller.Weapon.GetCurrentMagazine() == null
            )
            {
                __result = EFT.InputSystem.InputNode.ETranslateResult.Block;
                return false;
            }
            if (
                __0
                is EFT.InputSystem.ECommand.LeftStanceToggle
                    or EFT.InputSystem.ECommand.SetLeftStance
            )
            {
                state.CancelWithShoulder();
                __result = EFT.InputSystem.InputNode.ETranslateResult.Block;
                return false;
            }
            if (state.Rig == null)
                return true;
            if (
                __0 == EFT.InputSystem.ECommand.ToggleTacticalDevice
                && state.Rig.HasSmartRange
                && !state.Controller._isInventoryOpened
                && state.ToggleFrame != Time.frameCount
            )
            {
                state.ToggleFrame = Time.frameCount;
                state.RangeOn = !state.RangeOn;
                SendAction(state.Controller._player, state.RangeOn ? "RangeOn" : "RangeOff", 0);
                state.Rig.RangeEnabled = state.RangeOn;
                return true; // pass through to any other tactical devices
            }
            if (!state.Rig.Magnification(__0))
                return true;
            __result = EFT.InputSystem.InputNode.ETranslateResult.Block;
            return false;
        }
    }

    sealed class BowPress : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(FC), nameof(FC.SetTriggerPressed));

        [PatchPrefix]
        static bool Prefix(FC __instance, ref bool __0)
        {
            if (__0 && __instance.Weapon?.TemplateId == Bow && !Strung(__instance.Weapon))
                return false;
            if (!controllers.TryGetValue(__instance.Pointer, out var s))
                return true;
            if (IsReplica(__instance._player))
                return true;
            if (!__instance._player.IsYourPlayer)
            {
                // Observe remote trigger timing without holding or dispatching their shots.
                if (__0 && !s.Drawing && s.Loaded && s.Action == "Idle")
                {
                    s.Drawing = true;
                    s.Play("FullBowOn");
                    s.Started = s.ActionTime;
                }
                else if (!__0 && s.Drawing)
                    s.Cancel();
                return true;
            }
            return s.Press(ref __0);
        }
    }

    sealed class BowInventory : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(FC), nameof(FC.SetInventoryOpened));

        [PatchPrefix]
        static void Prefix(FC __instance, bool __0)
        {
            if (__0 && controllers.TryGetValue(__instance.Pointer, out var s))
                s.Cancel();
        }
    }

    sealed class BowDrop : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(FC), nameof(FC.Drop));

        [PatchPrefix]
        static void Prefix(FC __instance, ref float __0)
        {
            if (controllers.TryGetValue(__instance.Pointer, out var s))
            {
                var speed = __0;
                s.Stow(ref speed);
                if (__instance._player.IsYourPlayer)
                    __0 = speed;
            }
        }
    }

    sealed class BowInspect : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(FC), nameof(FC.ExamineWeapon));

        [PatchPostfix]
        static void Postfix(FC __instance, bool __result)
        {
            if (__result && controllers.TryGetValue(__instance.Pointer, out var s))
            {
                s.QueueAction("Inspect");
            }
        }
    }

    static void StartNock(FC controller)
    {
        if (controller == null || !controllers.TryGetValue(controller.Pointer, out var s))
            return;
        bool full = s.Drawing && s.Charge() > .98f;
        s.QueueAction(
            controller.IsAiming ? (full ? "AimFullChangeClip" : "AimChangeClip") : "ChangeClip"
        );
    }

    sealed class BowReload : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(FC.ReloadSingleBarrelOperation).GetMethod(
                "Start",
                BindingFlags.Instance
                    | BindingFlags.Public
                    | BindingFlags.NonPublic
                    | BindingFlags.DeclaredOnly,
                null,
                new[] { typeof(FC.ReloadSingleBarrelResult), typeof(Comfort.Common.Callback) },
                null
            ) ?? throw new MissingMethodException("FC.ReloadSingleBarrelOperation.Start");

        [PatchPostfix]
        static void Postfix(FC.ReloadSingleBarrelOperation __instance) =>
            StartNock(__instance.Controller);
    }

    sealed class BowMultiReload : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(FC.ReloadMultiBarrelOperation).GetMethod(
                "Start",
                BindingFlags.Instance
                    | BindingFlags.Public
                    | BindingFlags.NonPublic
                    | BindingFlags.DeclaredOnly,
                null,
                new[] { typeof(FC.ReloadMultiBarrelResult), typeof(Comfort.Common.Callback) },
                null
            ) ?? throw new MissingMethodException("FC.ReloadMultiBarrelOperation.Start");

        [PatchPostfix]
        static void Postfix(FC.ReloadMultiBarrelOperation __instance) =>
            StartNock(__instance.Controller);
    }

    // The five arrow prefabs use a local -Y shaft after its prefab's -90 X rotation.
    sealed class ArrowFlight : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(VisualAmmoInfo), nameof(VisualAmmoInfo.UpdatePosition));

        [PatchPostfix]
        static void Postfix(VisualAmmoInfo __instance)
        {
            var shot = __instance._shot;
            if (shot == null || shot.Ammo == null || ArrowKey(shot.Ammo.TemplateId) == null)
                return;
            var tr = __instance._visualAmmoTransform;
            if (!tr || shot.CurrentVelocity.sqrMagnitude < .0001f)
                return;
            var axis = shot.CurrentVelocity.normalized;
            // Keep the arrow tip at the simulated impact point.
            tr.SetPositionAndRotation(
                shot.CurrentPosition - axis * Length(shot.Ammo.TemplateId),
                Quaternion.FromToRotation(Vector3.down, axis)
            );
        }
    }

    sealed class BowShot : ModulePatch
    {
        // Avoid the prewarmer's synthetic shots. Examine only the live arrows
        // created within this bow's own firing call, before the simulation step.
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(FC), nameof(FC.InitiateShot));

        [PatchPrefix, HarmonyPriority(Priority.First)]
        static bool Prefix(FC __instance, Ammo __1, Vector3 __2, ref Vector3 __3, out int __state)
        {
            __state = -1;
            if (__instance.Weapon?.TemplateId == Bow && !Strung(__instance.Weapon))
                return false;
            if (
                __instance.Weapon?.TemplateId == Bow
                && IsReplica(__instance._player)
                && !controllers.ContainsKey(__instance.Pointer)
            )
                BindController(__instance, null);
            if (__1 == null || ArrowKey(__1.TemplateId) == null)
                return true;
            if (!controllers.TryGetValue(__instance.Pointer, out var s))
            {
                // A dedicated host may have no view model or animation driver.
                if (
                    HostRaid
                    && __instance.Weapon?.TemplateId == Bow
                    && __instance.BallisticsCalculator != null
                )
                    __state = __instance.BallisticsCalculator.ActiveShotsCount;
                return true;
            }
            if (!s.Pending && s.Controller._player.IsYourPlayer)
                return true;
            if (IsReplica(__instance._player))
            {
                s.Power = s.TakePower();
                __state = __instance.BallisticsCalculator.ActiveShotsCount;
                return true;
            }
            if (__instance._player.IsYourPlayer)
                SendAction(__instance._player, "Release", s.Power);
            if (s.Rig != null)
            {
                var axis = __instance.WeaponDirection;
                __3 = s.Rig.Gameplay.Spread(
                    axis,
                    __3,
                    s.Rig.Aiming,
                    ArrowKey(__1.TemplateId) == "arrowmulti"
                );
                float speed =
                    s.Rig.Gameplay.LaunchSpeed
                    * BowGameplay
                        .Rates(s.Pending ? s.Power : 1f, ArrowKey(__1.TemplateId) == "arrowmulti")
                        .speed;
                __3 = s.Rig.Zero(__2, axis, __3, __1, speed);
            }
            __state = __instance.BallisticsCalculator.ActiveShotsCount;
            return true;
        }

        [PatchPostfix]
        static void Postfix(FC __instance, Ammo __1, int __state)
        {
            if (__state < 0)
                return;
            var calculator = __instance.BallisticsCalculator;
            if (!controllers.TryGetValue(__instance.Pointer, out var s))
            {
                if (!HostRaid || __instance.Weapon?.TemplateId != Bow)
                    return;
                var gameplay = new BowGameplay(__instance.Weapon);
                var rates = BowGameplay.Rates(
                    TakePower(__instance.Weapon.Id, 1f),
                    ArrowKey(__1.TemplateId) == "arrowmulti"
                );
                for (int i = __state; i < calculator.ActiveShotsCount; i++)
                {
                    var shot = calculator.GetActiveShot(i);
                    if (
                        shot?.Ammo?.Pointer != __1.Pointer
                        || shot.Weapon?.Pointer != __instance.Weapon.Pointer
                    )
                        continue;
                    ApplyArrowVelocity(shot, gameplay.LaunchSpeed * rates.speed);
                    shot.Damage *= rates.damage * BowSettings.Damage;
                    TrackArrow(shot, null, __1.TemplateId, __instance._player);
                }
                return;
            }
            bool fired = false;
            var (scale, damage) = BowGameplay.Rates(
                (s.Pending || IsReplica(s.Controller._player)) ? s.Power : 1f,
                ArrowKey(__1.TemplateId) == "arrowmulti"
            );
            for (int i = __state; i < calculator.ActiveShotsCount; i++)
            {
                var shot = calculator.GetActiveShot(i);
                if (shot?.Ammo?.Pointer != __1.Pointer || shot.Weapon?.Pointer != s.Weapon)
                    continue;
                if (!s.Pending && !IsReplica(s.Controller._player))
                    s.Power = 1;
                s.Prone = s.Controller._player.IsInPronePose;

                ApplyArrowVelocity(
                    shot,
                    (s.Rig?.Gameplay ?? new BowGameplay(__instance.Weapon)).LaunchSpeed * scale
                );
                shot.Damage *= damage * BowSettings.Damage;
                TrackArrow(shot, s.Rig, __1.TemplateId, s.Controller._player);
                fired = true;
            }
            if (fired)
                s.Fired();
        }
    }
}
